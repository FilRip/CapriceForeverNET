// Records a video of the emulator, image and sound, on every system (Windows, Linux, macOS):
// - .avi: built in, nothing to install. Motion JPEG images (encoded by Skia, quality 90) and PCM 16 bits stereo
//   sound at 48000 Hz, in an OpenDML AVI (AVI 2.0: no size limit, read by VLC, the Windows players, ffmpeg,
//   the video editors);
// - .mp4: H.264 + AAC, much smaller, when ffmpeg is installed (in the PATH or next to the emulator): the images go
//   to ffmpeg through a pipe, the sound to a temporary WAV, both are put together at the end.
// One image per emulated frame (50 per second) whatever the speed of the emulator: a video recorded in turbo or
// with the automatic turbo plays at the real speed of the CPC. The CPC lines are doubled (768 x 544, the shape of
// the screen of the monitor). The encoding is done on a thread of its own.
using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using SkiaSharp;

namespace CapriceForever.Desktop.Emulation;

public sealed unsafe class VideoRecorder : IDisposable
{
    public const int FrameRate = 50;
    public const int AudioRate = 48000;

    readonly int _width, _height;          // of the video (lines doubled)
    readonly WavRecorder.Resampler _resampler;
    readonly BlockingCollection<(byte[] Pixels, short[] Audio, int AudioLength)> _queue = new(64);
    readonly Thread _thread;
    readonly List<short> _pendingAudio = [];
    readonly AviWriter _avi;
    readonly FfmpegWriter _ffmpeg;
    long _frames;
    volatile Exception _error;

    public string Path { get; }
    public bool IsMp4 => _ffmpeg != null;
    /// <summary>Duration recorded (images given to the recorder).</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(Interlocked.Read(ref _frames) / (double)FrameRate);
    /// <summary>The writing failed (disk full, ffmpeg stopped...): the recording is to stop.</summary>
    public Exception Error => _error;

    /// <param name="sourceWidth">width of the CPC image</param>
    /// <param name="sourceHeight">lines of the CPC image (doubled in the video)</param>
    /// <param name="audioRate">frequency of the sound of the emulator</param>
    public VideoRecorder(string path, int sourceWidth, int sourceHeight, int audioRate)
    {
        Path = path;
        _width = sourceWidth;
        _height = sourceHeight * 2;
        _resampler = new WavRecorder.Resampler(audioRate, AudioRate);
        if (string.Equals(System.IO.Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase))
            _ffmpeg = new FfmpegWriter(path, _width, _height);
        else
            _avi = new AviWriter(path, _width, _height);
        _thread = new Thread(WriteLoop) { IsBackground = true, Name = "Video recording" };
        _thread.Start();
    }

    /// <summary>ffmpeg found (in the PATH or next to the emulator), null otherwise: the .mp4 is then not offered.</summary>
    public static string FindFfmpeg()
    {
        string exe = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        List<string> dirs =
        [
            AppContext.BaseDirectory,
            .. (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries),
        ];
        if (!OperatingSystem.IsWindows())
            dirs.AddRange(new[] { "/usr/bin", "/usr/local/bin", "/opt/homebrew/bin" });
        foreach (string d in dirs)
        {
            try
            {
                string p = System.IO.Path.Combine(d.Trim('"'), exe);
                if (File.Exists(p))
                    return p;
            }
            catch (ArgumentException)
            {
            }
        }
        return null;
    }

    /// <summary>Sound of the emulator (stereo 16 bits, at its frequency), kept for the next image.</summary>
    public void AddAudio(ReadOnlySpan<short> samples)
    {
        ReadOnlySpan<short> s = _resampler.Process(samples);
        foreach (short v in s)
            _pendingAudio.Add(v);
    }

    /// <summary>A complete image of the CPC (0x00RRGGBB): queued with the sound produced since the previous one.</summary>
    public void AddFrame(uint* src, int strideInPixels)
    {
        if (_error != null)
            return;
        int lineBytes = _width * 4;
        byte[] pixels = ArrayPool<byte>.Shared.Rent(lineBytes * _height);
        fixed (byte* dst = pixels)
        {
            for (int y = 0; y < _height / 2; y++)
            {
                byte* line = (byte*)(src + y * strideInPixels);
                Buffer.MemoryCopy(line, dst + (2 * y) * lineBytes, lineBytes, lineBytes);
                Buffer.MemoryCopy(line, dst + (2 * y + 1) * lineBytes, lineBytes, lineBytes);
            }
        }
        short[] audio = ArrayPool<short>.Shared.Rent(Math.Max(1, _pendingAudio.Count));
        _pendingAudio.CopyTo(audio);
        int count = _pendingAudio.Count;
        _pendingAudio.Clear();
        try
        {
            _queue.Add((pixels, audio, count));
        }       // waits when the encoding is late (64 images)
        catch (InvalidOperationException)
        {
            return;
        }
        Interlocked.Increment(ref _frames);
    }

    void WriteLoop()
    {
        using SKBitmap bitmap = new(new SKImageInfo(_width, _height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        foreach ((byte[] pixels, short[] audio, int count) in _queue.GetConsumingEnumerable())
        {
            try
            {
                if (_error == null)
                {
                    if (_avi != null)
                    {
                        if (count > 0)
                            _avi.WriteAudio(audio.AsSpan(0, count));
                        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), _width * _height * 4);
                        using SKData data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
                        _avi.WriteVideo(data.AsSpan());
                    }
                    else
                    {
                        if (count > 0)
                            _ffmpeg.WriteAudio(audio.AsSpan(0, count));
                        _ffmpeg.WriteVideo(pixels.AsSpan(0, _width * _height * 4));
                    }
                }
            }
            catch (Exception ex)
            {
                _error = ex;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(pixels);
                ArrayPool<short>.Shared.Return(audio);
            }
        }
    }

    /// <summary>Ends the recording: the images still queued are written, then the file is completed.</summary>
    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join();
        try
        {
            _avi?.Dispose();
            _ffmpeg?.Dispose();
        }
        catch (Exception ex)
        {
            _error ??= ex;
        }
    }

    // ================================================================== AVI (OpenDML)
    /// <summary>
    /// OpenDML AVI writer: RIFF 'AVI ' (headers, movi, idx1) then RIFF 'AVIX' segments of 1 GB at most, with a
    /// standard index (ix00 / ix01) per segment and a super index (indx) per stream in the headers.
    /// </summary>
    sealed class AviWriter : IDisposable
    {
        const int SuperIndexSlots = 256;               // 256 segments of 1 GB
        // 1 GB (CAPRICE_AVI_SEGMENT_MB: other size, to test the OpenDML segments)
        static readonly long SegmentLimit =
            long.TryParse(Environment.GetEnvironmentVariable("CAPRICE_AVI_SEGMENT_MB"), out long mb) && mb > 0 ? mb * 1024 * 1024 : 1000L * 1024 * 1024;

        readonly FileStream _file;
        readonly BinaryWriter _w;
        readonly int _width, _height;
        long _riffPos, _moviPos;                       // 'RIFF' and 'LIST' (movi) of the current segment
        bool _first = true;
        readonly List<(uint Offset, uint Size)> _videoIndex = [], _audioIndex = [];      // segment, from movi
        readonly List<(uint Id, uint Offset, uint Size)> _idx1 = [];                         // first segment
        readonly List<(long Offset, uint Size, uint Duration)> _videoSuper = [], _audioSuper = [];
        long _frames, _firstFrames, _samples, _segmentSamples;
        uint _maxVideo, _maxAudio;
        long _avihPos, _videoStrhPos, _audioStrhPos, _videoIndxPos, _audioIndxPos, _dmlhPos;

        public AviWriter(string path, int width, int height)
        {
            _width = width;
            _height = height;
            _file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 1 << 20);
            _w = new BinaryWriter(_file);
            WriteHeaders();
        }

        void FourCC(string s)
        {
            foreach (char c in s)
                _w.Write((byte)c);
        }
        static uint Id(string s) => (uint)(s[0] | s[1] << 8 | s[2] << 16 | s[3] << 24);

        long Begin(string id, string type = null)
        {
            long pos = _file.Position;
            FourCC(id);
            _w.Write(0u);
            if (type != null)
                FourCC(type);
            return pos;
        }

        void End(long pos)
        {
            long end = _file.Position;
            if ((end & 1) != 0)
            {
                _w.Write((byte)0);
                end++;
            }
            _file.Position = pos + 4;
            _w.Write((uint)(end - pos - 8));
            _file.Position = end;
        }

        void WriteHeaders()
        {
            _riffPos = Begin("RIFF", "AVI ");
            long hdrl = Begin("LIST", "hdrl");
            long avih = Begin("avih");
            _avihPos = _file.Position;
            _w.Write(1000000 / FrameRate);             // µs per frame
            _w.Write(0u);                              // max bytes per second (patched)
            _w.Write(0u);                              // padding granularity
            _w.Write(0x10u | 0x100u);                  // AVIF_HASINDEX | AVIF_ISINTERLEAVED
            _w.Write(0u);                              // total frames of the first RIFF (patched)
            _w.Write(0u);                              // initial frames
            _w.Write(2u);                              // streams
            _w.Write(0u);                              // suggested buffer size (patched)
            _w.Write(_width);
            _w.Write(_height);
            _w.Write(0u);
            _w.Write(0u);
            _w.Write(0u);
            _w.Write(0u);
            End(avih);

            // video stream
            long strl = Begin("LIST", "strl");
            long strh = Begin("strh");
            _videoStrhPos = _file.Position;
            FourCC("vids");
            FourCC("MJPG");
            _w.Write(0u);
            _w.Write((short)0);
            _w.Write((short)0);
            _w.Write(0u);
            _w.Write(1u);
            _w.Write((uint)FrameRate);    // scale, rate
            _w.Write(0u);
            _w.Write(0u);                // start, length (patched)
            _w.Write(0u);                              // suggested buffer size (patched)
            _w.Write(-1);
            _w.Write(0u);                // quality, sample size
            _w.Write((short)0);
            _w.Write((short)0);
            _w.Write((short)_width);
            _w.Write((short)_height);
            End(strh);
            long strf = Begin("strf");
            _w.Write(40);
            _w.Write(_width);
            _w.Write(_height);
            _w.Write((short)1);
            _w.Write((short)24);
            FourCC("MJPG");
            _w.Write(_width * _height * 3);
            _w.Write(0);
            _w.Write(0);
            _w.Write(0);
            _w.Write(0);
            End(strf);
            _videoIndxPos = WriteSuperIndexPlaceholder("00dc");
            End(strl);

            // audio stream
            strl = Begin("LIST", "strl");
            strh = Begin("strh");
            _audioStrhPos = _file.Position;
            FourCC("auds");
            _w.Write(0u);
            _w.Write(0u);
            _w.Write((short)0);
            _w.Write((short)0);
            _w.Write(0u);
            _w.Write(1u);
            _w.Write((uint)AudioRate);    // scale, rate: one tick = one sample
            _w.Write(0u);
            _w.Write(0u);                // start, length (patched)
            _w.Write(0u);                              // suggested buffer size (patched)
            _w.Write(-1);
            _w.Write(4u);                // quality, sample size (block align)
            _w.Write(0L);
            End(strh);
            strf = Begin("strf");
            _w.Write((short)1);
            _w.Write((short)2);
            _w.Write(AudioRate);
            _w.Write(AudioRate * 4);
            _w.Write((short)4);
            _w.Write((short)16);
            _w.Write((short)0);
            End(strf);
            _audioIndxPos = WriteSuperIndexPlaceholder("01wb");
            End(strl);

            long odml = Begin("LIST", "odml");
            long dmlh = Begin("dmlh");
            _dmlhPos = _file.Position;
            _w.Write(new byte[248]);
            End(dmlh);
            End(odml);
            End(hdrl);

            _moviPos = Begin("LIST", "movi");
        }

        long WriteSuperIndexPlaceholder(string chunk)
        {
            long indx = Begin("indx");
            long pos = _file.Position;
            _w.Write((short)4);
            _w.Write((byte)0);
            _w.Write((byte)0);  // longs per entry, sub type, AVI_INDEX_OF_INDEXES
            _w.Write(0u);                                             // entries in use (patched)
            FourCC(chunk);
            _w.Write(0u);
            _w.Write(0u);
            _w.Write(0u);
            _w.Write(new byte[16 * SuperIndexSlots]);
            End(indx);
            return pos;
        }

        void Chunk(string id, ReadOnlySpan<byte> data, List<(uint, uint)> index)
        {
            if (_file.Position - _riffPos > SegmentLimit)
                NewSegment();
            long pos = _file.Position;
            FourCC(id);
            _w.Write((uint)data.Length);
            _w.Write(data);
            if ((data.Length & 1) != 0)
                _w.Write((byte)0);
            index.Add(((uint)(pos + 8 - _moviPos), (uint)data.Length));
            if (_first)
                _idx1.Add((Id(id), (uint)(pos - (_moviPos + 8)), (uint)data.Length));
        }

        public void WriteVideo(ReadOnlySpan<byte> jpeg)
        {
            Chunk("00dc", jpeg, _videoIndex);
            _frames++;
            if (_first)
                _firstFrames++;
            _maxVideo = Math.Max(_maxVideo, (uint)jpeg.Length);
        }

        public void WriteAudio(ReadOnlySpan<short> samples)
        {
            Chunk("01wb", System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples), _audioIndex);
            _samples += samples.Length / 2;
            _segmentSamples += samples.Length / 2;
            _maxAudio = Math.Max(_maxAudio, (uint)(samples.Length * 2));
        }

        /// <summary>Standard index of a stream for the current segment (in its movi), entry of the super index.</summary>
        void WriteStandardIndex(string id, string chunk, List<(uint Offset, uint Size)> index, List<(long, uint, uint)> super, uint duration)
        {
            if (index.Count == 0)
                return;
            if (super.Count >= SuperIndexSlots)
                throw new IOException(Lang.T("VideoRecorder.VideoTooLongAVIIndex"));
            long pos = Begin(id);
            _w.Write((short)2);
            _w.Write((byte)0);
            _w.Write((byte)1);   // AVI_INDEX_OF_CHUNKS
            _w.Write((uint)index.Count);
            FourCC(chunk);
            _w.Write(_moviPos);                                       // base offset
            _w.Write(0u);
            foreach ((uint offset, uint size) in index)
            {
                _w.Write(offset);
                _w.Write(size);
            }
            End(pos);
            super.Add((pos, (uint)(_file.Position - pos), duration));
            index.Clear();
        }

        void CloseSegment()
        {
            WriteStandardIndex("ix00", "00dc", _videoIndex, _videoSuper, (uint)(_videoIndex.Count));
            WriteStandardIndex("ix01", "01wb", _audioIndex, _audioSuper, (uint)_segmentSamples);
            _segmentSamples = 0;
            End(_moviPos);
            if (_first)
            {
                long idx1 = Begin("idx1");
                foreach ((uint id, uint offset, uint size) in _idx1)
                {
                    _w.Write(id);
                    _w.Write(0x10u);
                    _w.Write(offset);
                    _w.Write(size);
                }
                End(idx1);
                _idx1.Clear();
            }
            End(_riffPos);
        }

        void NewSegment()
        {
            CloseSegment();
            _first = false;
            _riffPos = Begin("RIFF", "AVIX");
            _moviPos = Begin("LIST", "movi");
        }

        public void Dispose()
        {
            try
            {
                CloseSegment();
                long end = _file.Position;
                _file.Position = _avihPos + 4;
                _w.Write((uint)Math.Min(uint.MaxValue, (long)(_maxVideo + _maxAudio) * FrameRate));
                _file.Position = _avihPos + 16;
                _w.Write((uint)_firstFrames);
                _file.Position = _avihPos + 28;
                _w.Write(Math.Max(_maxVideo, _maxAudio));
                _file.Position = _videoStrhPos + 32;
                _w.Write((uint)_frames);
                _w.Write(_maxVideo);
                _file.Position = _audioStrhPos + 32;
                _w.Write((uint)_samples);
                _w.Write(_maxAudio);
                _file.Position = _dmlhPos;
                _w.Write((uint)_frames);
                PatchSuper(_videoIndxPos, _videoSuper);
                PatchSuper(_audioIndxPos, _audioSuper);
                _file.Position = end;
            }
            finally
            {
                _w.Flush();
                _file.Dispose();
            }
        }

        void PatchSuper(long pos, List<(long Offset, uint Size, uint Duration)> super)
        {
            _file.Position = pos + 4;
            _w.Write((uint)super.Count);
            _file.Position = pos + 24;
            foreach ((long offset, uint size, uint duration) in super)
            {
                _w.Write(offset);
                _w.Write(size);
                _w.Write(duration);
            }
        }
    }

    // ================================================================== MP4 (ffmpeg)
    private sealed class FfmpegWriter : IDisposable
    {
        readonly string _ffmpeg, _path, _videoTemp, _audioTemp;
        readonly Process _process;
        readonly Stream _stdin;
        readonly FileStream _audio;
        readonly System.Text.StringBuilder _log = new();
        long _audioBytes;

        public FfmpegWriter(string path, int width, int height)
        {
            _ffmpeg = FindFfmpeg() ?? throw new FileNotFoundException(Lang.T("VideoRecorder.FfmpegCannotFoundMP4RecordingNeeds"));
            _path = path;
            string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? ".";
            string stem = System.IO.Path.GetFileNameWithoutExtension(path);
            _videoTemp = System.IO.Path.Combine(dir, $".{stem}.video.tmp.mp4");
            _audioTemp = System.IO.Path.Combine(dir, $".{stem}.audio.tmp.wav");
            _audio = new FileStream(_audioTemp, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            WriteWavHeader();
            _process = Start(
            [
                "-hide_banner", "-loglevel", "error", "-y",
                "-f", "rawvideo", "-pix_fmt", "bgr0", "-s", $"{width}x{height}", "-r", FrameRate.ToString(), "-i", "-",
                "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                _videoTemp,
            ], redirectInput: true);
            _stdin = _process.StandardInput.BaseStream;
        }

        Process Start(string[] args, bool redirectInput)
        {
            ProcessStartInfo info = new(_ffmpeg)
            {
                RedirectStandardInput = redirectInput,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (string a in args)
                info.ArgumentList.Add(a);
            Process p = Process.Start(info) ?? throw new IOException(Lang.T("VideoRecorder.FfmpegDidNotStart"));
            p.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null)
                    lock (_log)
                        _log.AppendLine(e.Data);
            };
            p.OutputDataReceived += (_, _) =>
            {
            };
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            return p;
        }

        void WriteWavHeader()
        {
            BinaryWriter w = new(_audio, System.Text.Encoding.ASCII, leaveOpen: true);
            _audio.Position = 0;
            uint data = (uint)Math.Min(_audioBytes, uint.MaxValue - 36);
            w.Write("RIFF"u8);
            w.Write(36 + data);
            w.Write("WAVE"u8);
            w.Write("fmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)2);
            w.Write(AudioRate);
            w.Write(AudioRate * 4);
            w.Write((short)4);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(data);
            w.Flush();
            _audio.Position = 44 + _audioBytes;
        }

        public void WriteVideo(ReadOnlySpan<byte> bgr0)
        {
            try
            {
                _stdin.Write(bgr0);
            }
            catch (IOException)
            {
                throw new IOException(Lang.T("VideoRecorder.FfmpegStopped") + Log());
            }
        }

        public void WriteAudio(ReadOnlySpan<short> samples)
        {
            ReadOnlySpan<byte> bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples);
            _audio.Write(bytes);
            _audioBytes += bytes.Length;
        }

        string Log()
        {
            lock (_log)
                return _log.ToString().Trim();
        }

        public void Dispose()
        {
            try
            {
                try
                {
                    _stdin.Dispose();
                }
                catch (IOException)
                {
                }
                _process.WaitForExit();
                WriteWavHeader();
                _audio.Dispose();
                if (_process.ExitCode != 0)
                    throw new IOException(Lang.T("VideoRecorder.FfmpegFailed") + Log());
                // image and sound together; the sound is cut at the length of the video
                Process mux = Start(
                [
                    "-hide_banner", "-loglevel", "error", "-y", "-i", _videoTemp, "-i", _audioTemp,
                    "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-shortest",
                    "-movflags", "+faststart", _path,
                ], redirectInput: false);
                mux.WaitForExit();
                if (mux.ExitCode != 0)
                    throw new IOException(Lang.T("VideoRecorder.FfmpegFailed") + Log());
            }
            finally
            {
                _audio.Dispose();
                try
                {
                    File.Delete(_videoTemp);
                }
                catch (IOException)
                {
                }
                try
                {
                    File.Delete(_audioTemp);
                }
                catch (IOException)
                {
                }
            }
        }
    }
}
