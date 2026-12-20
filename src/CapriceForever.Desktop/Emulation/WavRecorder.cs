// Records the sound of the emulator in a WAV file (PCM 16 bits stereo), exactly what is sent to the sound card.
using System;
using System.IO;

namespace CapriceForever.Desktop.Emulation;

public sealed partial class WavRecorder : IDisposable
{
    readonly FileStream _file;
    readonly int _sampleRate;           // of the file
    readonly Resampler _resampler;      // null: the sound of the emulator is written as it is
    long _dataBytes;
    byte[] _buffer = Array.Empty<byte>();

    public string Path { get; }

    /// <summary>Frequency of the file (Hz).</summary>
    public int SampleRate => _sampleRate;

    /// <summary>Duration recorded.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(_dataBytes / 4.0 / _sampleRate);

    /// <param name="inputRate">frequency of the sound of the emulator</param>
    /// <param name="outputRate">frequency of the file (the same, or 44100 for example)</param>
    public WavRecorder(string path, int inputRate, int outputRate)
    {
        Path = path;
        _sampleRate = outputRate;
        if (outputRate != inputRate)
            _resampler = new Resampler(inputRate, outputRate);
        _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        WriteHeader();        // sizes written again at the end
    }

    void WriteHeader()
    {
        BinaryWriter w = new(_file, System.Text.Encoding.ASCII, leaveOpen: true);
        _file.Position = 0;
        uint data = (uint)Math.Min(_dataBytes, uint.MaxValue - 36);
        w.Write("RIFF"u8);
        w.Write(36 + data);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)2);       // PCM, stereo
        w.Write(_sampleRate);
        w.Write(_sampleRate * 4);
        w.Write((short)4);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(data);
        w.Flush();
    }

    /// <summary>Adds samples (left, right, left, right...).</summary>
    public void Write(ReadOnlySpan<short> samples)
    {
        if (_resampler != null)
            samples = _resampler.Process(samples);
        int bytes = samples.Length * 2;
        if (_buffer.Length < bytes)
            _buffer = new byte[bytes];
        for (int i = 0; i < samples.Length; i++)
        {
            _buffer[i * 2] = (byte)samples[i];
            _buffer[i * 2 + 1] = (byte)(samples[i] >> 8);
        }
        _file.Write(_buffer, 0, bytes);
        _dataBytes += bytes;
    }

    public void Dispose()
    {
        WriteHeader();
        _file.Dispose();
    }
}
