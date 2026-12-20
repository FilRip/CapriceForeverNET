// CapriceForever.Core - Audio tapes: WAV and CSW files converted to pulse lengths.
// Port of TAudioContext::ConvertWAVToCSW / InflateDataFromCSW (Windows/TAudioContext.cpp).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace CapriceForever.Core.Host;

public static class TapeAudio
{
    /// <summary>
    /// Converts a WAV file (PCM 8/16/24/32 bits or float, mono or stereo: first channel)
    /// to a list of pulse lengths (number of samples at the same level), like ConvertWAVToCSW
    /// (threshold at 0, no filtering: the original default settings).
    /// </summary>
    public static (List<uint> pulses, uint sampleRate, bool startHigh) WavToPulses(byte[] wav)
    {
        if (wav.Length < 12 || Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(wav, 8, 4) != "WAVE")
            throw new InvalidDataException(Lang.T("TapeAudio.ThisFileNotWAVAudioFile"));
        int pos = 12, format = 0, channels = 0, bits = 0, dataPos = -1, dataLen = 0;
        uint rate = 0;
        while (pos + 8 <= wav.Length)
        {
            string id = Encoding.ASCII.GetString(wav, pos, 4);
            int len = BitConverter.ToInt32(wav, pos + 4);
            if (id == "fmt ")
            {
                format = BitConverter.ToUInt16(wav, pos + 8);
                channels = BitConverter.ToUInt16(wav, pos + 10);
                rate = BitConverter.ToUInt32(wav, pos + 12);
                bits = BitConverter.ToUInt16(wav, pos + 22);
                if (format == 0xFFFE && len >= 26)
                    format = BitConverter.ToUInt16(wav, pos + 32); // WAVE_FORMAT_EXTENSIBLE
            }
            else if (id == "data")
            {
                dataPos = pos + 8;
                dataLen = Math.Min(len < 0 ? int.MaxValue : len, wav.Length - dataPos);
                break;
            }
            pos += 8 + len + (len & 1);
        }
        if (dataPos < 0 || channels == 0 || rate == 0 || (format != 1 && format != 3))
            throw new InvalidDataException(Lang.T("TapeAudio.WAVFormatNotSupportedPCMFloat"));
        int frame = channels * bits / 8;
        int count = dataLen / frame;
        List<uint> pulses = new(count / 8);
        bool first = true, last = false, startHigh = false;
        uint run = 1;
        for (int i = 0; i < count; i++)
        {
            int o = dataPos + i * frame;
            double s = (format, bits) switch
            {
                (1, 8) => wav[o] - 128,
                (1, 16) => BitConverter.ToInt16(wav, o),
                (1, 24) => (wav[o] | wav[o + 1] << 8 | (sbyte)wav[o + 2] << 16) / 256.0,
                (1, 32) => BitConverter.ToInt32(wav, o) / 65536.0,
                (3, 32) => BitConverter.ToSingle(wav, o) * 32767.0,
                (3, 64) => BitConverter.ToDouble(wav, o) * 32767.0,
                _ => throw new InvalidDataException(Lang.F("TapeAudio.WAVFormatNotSupportedBits", bits)),
            };
            bool level = s > 0;
            if (first)
            {
                startHigh = level;
                last = level;
                first = false;
                continue;
            }
            if (level == last)
                run++;
            else
            {
                pulses.Add(run);
                run = 1;
                last = level;
            }
        }
        if (run != 0)
            pulses.Add(run);
        return (pulses, rate, startHigh);
    }

    /// <summary>Reads a CSW file (version 1 RLE or version 2 RLE / Z-RLE).</summary>
    public static (List<uint> pulses, uint sampleRate, bool startHigh) ReadCsw(byte[] f)
    {
        if (f.Length < 0x20 || Encoding.ASCII.GetString(f, 0, 22) != "Compressed Square Wave")
            throw new InvalidDataException(Lang.T("TapeAudio.ThisFileNotCSWFile"));
        int major = f[0x17];
        uint rate;
        int compression, flags, dataStart;
        if (major == 1)
        {
            rate = (uint)(f[0x19] | f[0x1A] << 8);
            compression = f[0x1B];
            flags = f[0x1C];
            dataStart = 0x20;
        }
        else
        {
            rate = BitConverter.ToUInt32(f, 0x19);
            compression = f[0x21];
            flags = f[0x22];
            int ext = f[0x23];
            dataStart = 0x34 + ext;
        }
        byte[] data;
        if (compression == 2)
        {
            using ZLibStream z = new(new MemoryStream(f, dataStart, f.Length - dataStart), CompressionMode.Decompress);
            using MemoryStream ms = new();
            z.CopyTo(ms);
            data = ms.ToArray();
        }
        else
            data = f.AsSpan(dataStart).ToArray();
        List<uint> pulses = [];
        for (int i = 0; i < data.Length;)
        {
            uint n = data[i++];
            if (n == 0)
            {
                if (i + 4 > data.Length)
                    break;
                n = BitConverter.ToUInt32(data, i);
                i += 4;
            }
            pulses.Add(n);
        }
        return (pulses, rate, (flags & 1) != 0);
    }

    /// <summary>CSW RLE encoding of pulse lengths (as built by ConvertWAVToCSW).</summary>
    public static byte[] EncodeCswRle(List<uint> pulses)
    {
        MemoryStream ms = new(pulses.Count + 16);
        foreach (uint n in pulses)
        {
            if (n > 0 && n < 256)
                ms.WriteByte((byte)n);
            else
            {
                ms.WriteByte(0);
                ms.WriteByte((byte)n);
                ms.WriteByte((byte)(n >> 8));
                ms.WriteByte((byte)(n >> 16));
                ms.WriteByte((byte)(n >> 24));
            }
        }
        return ms.ToArray();
    }
}
