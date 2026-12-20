// Audio output of Android (AudioTrack), in place of OpenALAudioOutput of the PC (same members: the emulation
// keeps 2 to 4 frames of sound in advance, Emulation/EmulatorRunner.cs).
using System;
using System.Collections.Generic;
using Android.Media;

namespace CapriceForever.Desktop.Audio;

public sealed class AndroidAudioOutput : IDisposable
{
    readonly AudioTrack _track;
    readonly object _lock = new();
    long _written;             // frames (left + right) given to the track
    long _headBase;            // frames played before the last Stop
    int _blockFrames = 882;    // frames of the last block (one frame of the CPC: 1/50 s)
    float _volume = 1f;
    bool _disposed;

    public const int BufferCount = 8;

    AndroidAudioOutput(AudioTrack track)
    {
        _track = track;
    }

    public static AndroidAudioOutput TryCreate(int frequency, string deviceName = null)
    {
        try
        {
            int min = AudioTrack.GetMinBufferSize(frequency, ChannelOut.Stereo, Encoding.Pcm16bit);
            // room for the 4 frames of 20 ms that the emulation keeps in advance, not more: a track starts to play
            // only once its buffer is full (with a bigger one, it would wait for ever: no sound, the emulation
            // at 30 %, waiting for the sound card)
            int bytes = Math.Max(min, frequency * 4 / 50 * 4);
            AudioTrack.Builder builder = new AudioTrack.Builder()
                .SetAudioAttributes(new AudioAttributes.Builder()
                    .SetUsage(AudioUsageKind.Game)
                    .SetContentType(AudioContentType.Music)
                    .Build())
                .SetAudioFormat(new AudioFormat.Builder()
                    .SetEncoding(Encoding.Pcm16bit)
                    .SetSampleRate(frequency)
                    .SetChannelMask(ChannelOut.Stereo)
                    .Build())
                .SetBufferSizeInBytes(bytes)
                .SetTransferMode(AudioTrackMode.Stream);
            // (no "low latency" mode: the system can then give a buffer smaller than one frame of the CPC)
            AudioTrack track = builder.Build();
            if (track.State != AudioTrackState.Initialized)
            {
                track.Release();
                return null;
            }
            return new AndroidAudioOutput(track) { DeviceName = "Android" };
        }
        catch (Exception)
        {
            return null;
        }
    }

    public string DeviceName { get; private set; }

    /// <summary>No choice of the output on Android (Son > Mixage): the system chooses.</summary>
    public static (List<string> Devices, string Default) ListDevices() => ([], null);

    long Head => _headBase + (_track.PlaybackHeadPosition & 0xFFFFFFFFL);

    /// <summary>Number of blocks (frames of the CPC) waiting to be played.</summary>
    public int Queued
    {
        get
        {
            lock (_lock)
            {
                if (_disposed)
                    return 0;
                long waiting = _written - Head;
                if (waiting <= 0)
                    return 0;
                return (int)((waiting + _blockFrames - 1) / _blockFrames);
            }
        }
    }

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            _track.SetVolume(_volume);
        }
    }

    public bool IsPlaying => !_disposed && _track.PlayState == PlayState.Playing;

    /// <summary>Queues 16 bits stereo samples.</summary>
    public bool Submit(ReadOnlySpan<short> samples)
    {
        lock (_lock)
        {
            if (_disposed || samples.Length < 2)
                return false;
            short[] data = samples.ToArray();
            if (_track.PlayState != PlayState.Playing)
                Start(data.Length / 2);
            int done = 0;
            while (done < data.Length)
            {
                int n = _track.Write(data, done, data.Length - done, WriteMode.Blocking);
                if (n <= 0)
                    break;
                done += n;
            }
            _blockFrames = Math.Max(1, data.Length / 2);
            _written += done / 2;
            return done > 0;
        }
    }

    /// <summary>
    /// Starts the track: its buffer is filled with silence, but for the place of the first block, so that it
    /// starts as soon as this block is written (a track plays only once its buffer is full).
    /// </summary>
    void Start(int firstBlockFrames)
    {
        int pad = _track.BufferSizeInFrames - firstBlockFrames;
        if (pad > 0)
        {
            short[] silence = new short[pad * 2];
            int n = _track.Write(silence, 0, silence.Length, WriteMode.NonBlocking);
            if (n > 0)
                _written += n / 2;
        }
        _track.Play();
    }

    /// <summary>Stops the sound and forgets what was waiting.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            _track.Pause();
            _track.Flush();
            // after Flush, the position of the track goes back to 0 (if not, Queued says 0: more is sent)
            _headBase = _written;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            _disposed = true;
            try
            {
                _track.Stop();
            }
            catch (Exception)
            {
            }
            _track.Release();
        }
    }
}
