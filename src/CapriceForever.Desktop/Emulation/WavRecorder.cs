// Records the sound of the emulator in a WAV file (PCM 16 bits stereo), exactly what is sent to the sound card.
using System;
using System.IO;

namespace CapriceForever.Desktop.Emulation;

public sealed class WavRecorder : IDisposable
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
        if (outputRate != inputRate) _resampler = new Resampler(inputRate, outputRate);
        _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        WriteHeader();        // sizes written again at the end
    }

    void WriteHeader()
    {
        var w = new BinaryWriter(_file, System.Text.Encoding.ASCII, leaveOpen: true);
        _file.Position = 0;
        uint data = (uint)Math.Min(_dataBytes, uint.MaxValue - 36);
        w.Write("RIFF"u8); w.Write(36 + data); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);       // PCM, stereo
        w.Write(_sampleRate); w.Write(_sampleRate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(data);
        w.Flush();
    }

    /// <summary>Adds samples (left, right, left, right...).</summary>
    public void Write(ReadOnlySpan<short> samples)
    {
        if (_resampler != null) samples = _resampler.Process(samples);
        int bytes = samples.Length * 2;
        if (_buffer.Length < bytes) _buffer = new byte[bytes];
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

    /// <summary>
    /// Change of frequency of a stereo stream: windowed sinc interpolation (32 points, Blackman window), with
    /// the cut below half the new frequency so that the high harmonics of the PSG do not fold back as noise.
    /// </summary>
    internal sealed class Resampler
    {
        const int Taps = 32, Phases = 512;
        readonly double _step;               // input samples per output sample
        readonly float[] _kernel;            // [phase * Taps + tap]
        readonly float[] _history = new float[Taps * 2];     // last input frames (L, R)
        float[] _input = Array.Empty<float>();
        short[] _output = Array.Empty<short>();
        double _position;                    // position of the next output, in the input of the call (+ history)

        public Resampler(int inputRate, int outputRate)
        {
            _step = (double)inputRate / outputRate;
            double cutoff = Math.Min(1.0, (double)outputRate / inputRate) * 0.92;       // part of the input Nyquist frequency
            _kernel = new float[Phases * Taps];
            for (int phase = 0; phase < Phases; phase++)
            {
                double frac = (double)phase / Phases, sum = 0;
                for (int t = 0; t < Taps; t++)
                {
                    double x = t - (Taps / 2 - 1) - frac;                 // distance to the sample, in input samples
                    double sinc = x == 0 ? 1 : Math.Sin(Math.PI * cutoff * x) / (Math.PI * cutoff * x);
                    double n = (t - frac + 1) / Taps;                     // window position 0..1
                    double window = 0.42 - 0.5 * Math.Cos(2 * Math.PI * n) + 0.08 * Math.Cos(4 * Math.PI * n);
                    double v = sinc * Math.Max(0, window);
                    _kernel[phase * Taps + t] = (float)v;
                    sum += v;
                }
                for (int t = 0; t < Taps; t++) _kernel[phase * Taps + t] /= (float)sum;   // gain 1
            }
            _position = Taps / 2 - 1;
        }

        public ReadOnlySpan<short> Process(ReadOnlySpan<short> samples)
        {
            int frames = samples.Length / 2, total = Taps + frames;
            if (_input.Length < total * 2) _input = new float[total * 2];
            _history.CopyTo(_input, 0);
            for (int i = 0; i < frames * 2; i++) _input[Taps * 2 + i] = samples[i];

            int maxOut = (int)(frames / _step) + 4;
            if (_output.Length < maxOut * 2) _output = new short[maxOut * 2];
            int count = 0;
            // an output needs the input samples from position - 15 to position + 16
            while (_position + Taps / 2 < total)
            {
                int start = (int)_position - (Taps / 2 - 1);
                double frac = _position - (int)_position;
                int k = (int)(frac * Phases) * Taps;
                double l = 0, r = 0;
                for (int t = 0; t < Taps; t++)
                {
                    float c = _kernel[k + t];
                    l += _input[(start + t) * 2] * c;
                    r += _input[(start + t) * 2 + 1] * c;
                }
                _output[count * 2] = Clip(l);
                _output[count * 2 + 1] = Clip(r);
                count++;
                _position += _step;
            }
            // the last Taps frames are kept for the next call
            Array.Copy(_input, (total - Taps) * 2, _history, 0, Taps * 2);
            _position -= frames;
            return _output.AsSpan(0, count * 2);
        }

        static short Clip(double v) => v > 32767 ? (short)32767 : v < -32768 ? (short)-32768 : (short)Math.Round(v);
    }
}
