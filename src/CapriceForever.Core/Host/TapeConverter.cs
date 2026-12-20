// CapriceForever.Core - Conversion of tapes (Cassette > Convertir): CDT / TZX, WAV and CSW, in every direction.
// A tape is first turned into its pulses (lengths of the levels, in seconds): a WAV by its samples (threshold at 0),
// a CSW by its run lengths, a CDT by the engine playing it. Then written:
// - WAV 8 bits mono, at the rate chosen;
// - CSW 1.01 (RLE);
// - CDT, by direct recording only (block &15: the levels sample by sample, every loader is kept), or by decoding
//   the data blocks of the CPC (pilot tone, sync, bits of two pulses: block &11 with the timings measured, as
//   CSW2CDT does), the rest (silences: &20 pause; what is not data: &15) being kept as it is.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

public static class TapeConverter
{
    const double TzxClock = 3500000;        // the TZX timings are in Z80 cycles of the ZX Spectrum (3.5 MHz)

    // ------------------------------------------------------------------ reading
    public static TapePulses FromRuns(List<uint> runs, uint rate, bool startHigh)
    {
        double[] s = new double[runs.Count];
        for (int i = 0; i < s.Length; i++)
            s[i] = runs[i] / (double)rate;
        return new TapePulses(s, startHigh);
    }

    public static TapePulses FromWav(byte[] wav)
    {
        (List<uint> p, uint r, bool h) = TapeAudio.WavToPulses(wav);
        return FromRuns(p, r, h);
    }
    public static TapePulses FromCsw(byte[] csw)
    {
        (List<uint> p, uint r, bool h) = TapeAudio.ReadCsw(csw);
        return FromRuns(p, r, h);
    }

    // ------------------------------------------------------------------ WAV and CSW
    /// <summary>WAV 8 bits mono at <paramref name="rate"/> Hz (high &amp;E0, low &amp;20, as the recordings of the emulator).</summary>
    public static byte[] ToWav(TapePulses tape, int rate)
    {
        long total = (long)Math.Ceiling(tape.Duration * rate);
        MemoryStream ms = new((int)Math.Min(int.MaxValue - 64, total + 44));
        BinaryWriter w = new(ms);
        w.Write("RIFF"u8);
        w.Write(0);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate);
        w.Write((short)1);
        w.Write((short)8);
        w.Write("data"u8);
        w.Write(0);
        double t = 0;
        long written = 0;
        bool level = tape.StartHigh;
        foreach (double s in tape.Seconds)
        {
            t += s;
            long end = (long)Math.Round(t * rate);
            byte v = level ? (byte)0xE0 : (byte)0x20;
            for (; written < end; written++)
                ms.WriteByte(v);
            level = !level;
        }
        ms.Position = 4;
        w.Write((int)(ms.Length - 8));
        ms.Position = 40;
        w.Write((int)(ms.Length - 44));
        return ms.ToArray();
    }

    /// <summary>CSW 1.01, RLE, at <paramref name="rate"/> Hz (at most 65535).</summary>
    public static byte[] ToCsw(TapePulses tape, int rate)
    {
        MemoryStream ms = new();
        BinaryWriter w = new(ms);
        w.Write(Encoding.ASCII.GetBytes("Compressed Square Wave"));
        w.Write((byte)0x1A);
        w.Write((byte)1);
        w.Write((byte)1);
        w.Write((ushort)Math.Min(rate, 65535));
        w.Write((byte)1);                                   // RLE
        w.Write((byte)(tape.StartHigh ? 1 : 0));
        w.Write((byte)0);
        w.Write((byte)0);
        w.Write((byte)0);
        double t = 0;
        long done = 0;
        foreach (double s in tape.Seconds)
        {
            t += s;
            long end = (long)Math.Round(t * rate);
            long n = Math.Max(1, end - done);                // a pulse never disappears
            done += n;
            if (n < 256)
                w.Write((byte)n);
            else
            {
                w.Write((byte)0);
                w.Write((uint)n);
            }
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ CDT
    /// <summary>
    /// CDT (TZX 1.20) of a tape. <paramref name="directRate"/>: samples per second of the &amp;15 blocks
    /// (44100: 79 cycles a sample).
    /// </summary>
    public static CdtConversion ToCdt(TapePulses tape, CdtMethod method, int directRate = 44100, string description = null)
    {
        MemoryStream f = new();
        f.Write("ZXTape!"u8);
        f.WriteByte(0x1A);
        f.WriteByte(1);
        f.WriteByte(20);
        if (!string.IsNullOrEmpty(description))
        {
            byte[] text = Encoding.ASCII.GetBytes(description.Length > 255 ? description[..255] : description);
            f.WriteByte(0x30);
            f.WriteByte((byte)text.Length);
            f.Write(text);
        }
        double[] t = new double[tape.Seconds.Length];
        for (int i = 0; i < t.Length; i++)
            t[i] = tape.Seconds[i] * TzxClock;
        int data = 0, direct = 0, pauses = 0;
        int n = t.Length, start = 0, k = 0;
        if (method == CdtMethod.DataBlocks)
        {
            while (k < n)
            {
                if (TryDecode(t, k, out byte[] block, out int next))
                {
                    Filler(f, t, tape.StartHigh, start, k, directRate, ref direct, ref pauses);
                    f.Write(block);
                    data++;
                    k = start = next;
                }
                else
                    k++;
            }
        }
        Filler(f, t, tape.StartHigh, start, n, directRate, ref direct, ref pauses);
        return new CdtConversion(f.ToArray(), data, direct, pauses);
    }

    /// <summary>
    /// A data block of the CPC firmware (or alike) at pulse <paramref name="i"/>: at least 256 pulses of the pilot
    /// tone, two shorter sync pulses, then bits of two equal pulses (a 1 about twice as long as a 0, the pilot
    /// pulse being a 1). Gives the block &amp;11 and the pulse after the data.
    /// </summary>
    static bool TryDecode(double[] t, int i, out byte[] block, out int next)
    {
        block = null;
        next = i;
        int n = t.Length;
        double p = t[i];
        if (p < 400 || p > 8000)
            return false;
        double sum = 0;
        int j = i;
        while (j < n && Math.Abs(t[j] - (j == i ? p : sum / (j - i))) < 0.2 * (j == i ? p : sum / (j - i)))
        {
            sum += t[j];
            j++;
        }
        int pilotCount = j - i;
        if (pilotCount < 256 || j + 2 >= n)
            return false;
        double pilot = sum / pilotCount;
        double s1 = t[j], s2 = t[j + 1];
        if (s1 > 0.85 * pilot || s2 > 0.85 * pilot || s1 < 0.15 * pilot || s2 < 0.15 * pilot)
            return false;

        List<bool> bits = [];
        double zeroSum = 0, oneSum = 0;
        int zeros = 0, ones = 0;
        int k = j + 2;
        while (k + 1 < n)
        {
            double a = t[k], b = t[k + 1];
            if (a > 1.6 * pilot || b > 1.6 * pilot || a < 0.2 * pilot || b < 0.2 * pilot)
                break;
            if (Math.Abs(a - b) > 0.45 * Math.Max(a, b))
                break;     // the two halves of a bit are alike
            bool one = a + b > 1.5 * pilot;
            bits.Add(one);
            if (one)
            {
                oneSum += a + b;
                ones++;
            }
            else
            {
                zeroSum += a + b;
                zeros++;
            }
            k += 2;
        }
        if (bits.Count < 8)
            return false;

        int bytes = (bits.Count + 7) / 8;
        int used = bits.Count % 8 == 0 ? 8 : bits.Count % 8;
        byte[] dataBytes = new byte[bytes];
        for (int b = 0; b < bits.Count; b++)
            if (bits[b])
                dataBytes[b >> 3] |= (byte)(0x80 >> (b & 7));
        ushort zero = (ushort)Math.Round(zeros > 0 ? zeroSum / zeros / 2 : pilot / 2);
        ushort oneLen = (ushort)Math.Round(ones > 0 ? oneSum / ones / 2 : pilot);

        MemoryStream ms = new(bytes + 19);
        BinaryWriter w = new(ms);
        w.Write((byte)0x11);
        w.Write((ushort)Math.Round(pilot));
        w.Write((ushort)Math.Round(s1));
        w.Write((ushort)Math.Round(s2));
        w.Write(zero);
        w.Write(oneLen);
        w.Write((ushort)Math.Min(pilotCount, 65535));
        w.Write((byte)used);
        w.Write((ushort)0);                                  // pause: the silence after is a block &20
        w.Write((byte)bytes);
        w.Write((byte)(bytes >> 8));
        w.Write((byte)(bytes >> 16));
        w.Write(dataBytes);
        block = ms.ToArray();
        next = k;
        return true;
    }

    /// <summary>
    /// The pulses <paramref name="from"/> to <paramref name="to"/> that are not data: a silence (no edge, or a few
    /// very long levels) becomes a pause &amp;20, the rest a direct recording &amp;15.
    /// </summary>
    static void Filler(MemoryStream f, double[] t, bool startHigh, int from, int to, int rate, ref int direct, ref int pauses)
    {
        if (to <= from)
            return;
        double total = 0;
        for (int i = from; i < to; i++)
            total += t[i];
        int count = to - from;
        if (count <= 2 || total / count > 20000)
        {
            int ms = (int)Math.Clamp(Math.Round(total / (TzxClock / 1000)), 1, 65535);
            f.WriteByte(0x20);
            f.WriteByte((byte)ms);
            f.WriteByte((byte)(ms >> 8));
            pauses++;
            return;
        }
        // direct recording: one bit per sample, the level (1 = high), the first bit is the most significant
        ushort perSample = (ushort)Math.Round(TzxClock / rate);
        List<byte> bits = [];
        int cur = 0, nb = 0;
        double time = 0;
        long done = 0;
        for (int i = from; i < to; i++)
        {
            bool high = startHigh ^ ((i & 1) != 0);
            time += t[i];
            long end = (long)Math.Round(time / perSample);
            for (; done < end; done++)
            {
                cur = cur << 1 | (high ? 1 : 0);
                if (++nb == 8)
                {
                    bits.Add((byte)cur);
                    cur = 0;
                    nb = 0;
                }
            }
        }
        int used = nb == 0 ? 8 : nb;
        if (nb != 0)
            bits.Add((byte)(cur << (8 - nb)));
        // blocks of at most &FFFFFF bytes
        for (int o = 0; o < bits.Count; o += 0xFFFFFF)
        {
            int len = Math.Min(0xFFFFFF, bits.Count - o);
            bool last = o + len >= bits.Count;
            f.WriteByte(0x15);
            f.WriteByte((byte)perSample);
            f.WriteByte((byte)(perSample >> 8));
            f.WriteByte(0);
            f.WriteByte(0);                  // no pause
            f.WriteByte((byte)(last ? used : 8));
            f.WriteByte((byte)len);
            f.WriteByte((byte)(len >> 8));
            f.WriteByte((byte)(len >> 16));
            f.Write(bits.GetRange(o, len).ToArray());
            direct++;
        }
    }
}
