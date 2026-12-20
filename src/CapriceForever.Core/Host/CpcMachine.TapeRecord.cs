// CapriceForever.Core - Recording on a new tape (Cassette > Créer une cassette): TEmulator::RecordTape /
// SaveRecordedTape / ConvertPPIToWAV. The REC button is down: while the CPC drives the tape motor (SAVE), the
// engine samples the "tape write" bit of the PPI (port C bit 5) into a buffer, 44100 times a second. The buffer
// grows as needed (the original had a fixed length); the recording is given as a WAV file (8 bits mono), the
// format of the tapes recorded by the original, that this emulator reads like any WAV tape.
// REC can also be pressed on a tape with data (Cassette > Enregistrer): the whole tape is turned into samples
// (TEmulator::ConvertCDTToPPI for a CDT), and the recording goes over it from the position of the tape, as on a
// real tape: what is under is erased, what follows is kept.
using System;
using System.IO;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    public const int TapeRecordRate = 44100;
    const long TapeRecordFirstBuffer = TapeRecordRate * 60L * 5;           // 5 minutes, then doubled as needed

    /// <summary>The REC button of the tape is down (new tape being recorded).</summary>
    public bool IsTapeRecording => Tape->tape_rec_button != 0;

    /// <summary>Samples recorded (44100 per second).</summary>
    public long TapeRecordedSamples => Tape->pbPPIBuffer == null ? 0 : Tape->pbPPIData - Tape->pbPPIBuffer;

    long _tapeRecordLength;      // samples of the tape recorded on (the old ones after the position are kept)

    /// <summary>Inserts a new blank tape and presses REC (TEmulator::RecordTape).</summary>
    public void StartTapeRecording(string name)
    {
        if (RecTapeRecord(name))
            return;
        Guarded(() => StartTapeRecordingCore(name));
    }

    void StartTapeRecordingCore(string name)
    {
        RewindClear();       // its buffers change: the states kept no longer fit
        EjectTape();
        tTape* t = Tape;
        t->pbPPIBuffer = (byte*)Rt.Malloc((nuint)TapeRecordFirstBuffer);
        t->pbPPIData = t->pbPPIBuffer;
        t->pbPPIEnd = t->pbPPIBuffer + TapeRecordFirstBuffer;
        t->csw_sample_rate = TapeRecordRate;
        uint rate = TapeRecordRate;
        t->csw_cycles_per_sample = (((uint)Native.CLOCK_Z80 + (rate / 2)) << Native.TAPE_CSW_CYCLE_SHIFT) / rate;
        t->iTapeCycleCount = (int)t->csw_cycles_per_sample;
        t->tape_play_button = 0;
        t->tape_rec_button = 1;
        t->timer_from_play_ms = 0;
        t->timer_play_ms = 0;
        t->total_duration_ms = 0;
        _tapeName = name;
        _tapeImage = null;
        _tapeRecordLength = 0;
    }

    /// <summary>
    /// REC pressed on a tape with data: <paramref name="samples"/> (the whole tape, GetTapeSamples), the recording
    /// starting at the sample <paramref name="position"/>.
    /// </summary>
    public void StartTapeRecordingAt(byte[] samples, long position, string name)
    {
        if (RecTapeRecordAt(samples, position, name))
            return;
        Guarded(() => StartTapeRecordingAtCore(samples, position, name));
    }

    void StartTapeRecordingAtCore(byte[] samples, long position, string name)
    {
        StartTapeRecordingCore(name);
        tTape* t = Tape;
        position = Math.Clamp(position, 0, samples.Length);
        long size = Math.Max(TapeRecordFirstBuffer, samples.Length + TapeRecordFirstBuffer);
        Rt.Free(t->pbPPIBuffer);
        t->pbPPIBuffer = (byte*)Rt.Malloc((nuint)size);
        new Span<byte>(t->pbPPIBuffer, (int)Math.Min(size, int.MaxValue)).Clear();
        samples.AsSpan().CopyTo(new Span<byte>(t->pbPPIBuffer, samples.Length));
        t->pbPPIData = t->pbPPIBuffer + position;
        t->pbPPIEnd = t->pbPPIBuffer + size;
        t->timer_from_play_ms = (uint)(position * 1000 / TapeRecordRate);
        _tapeRecordLength = samples.Length;
    }

    /// <summary>
    /// The whole tape inserted as samples at 44100 Hz (0 = low, 1 = high), from its start: WAV and CSW from their
    /// pulses, CDT / TZX played by the engine on a copy of the tape (TEmulator::ConvertCDTToPPI). Null: no tape.
    /// </summary>
    public byte[] GetTapeSamples()
    {
        if (!IsTapeInserted || _tapeImage == null)
            return null;
        string ext = Path.GetExtension(_tapeName ?? "").ToLowerInvariant();
        System.Collections.Generic.List<byte> samples = [];
        if (ext is ".wav" or ".csw")
        {
            (System.Collections.Generic.List<uint> pulses, uint rate, bool high) = ext == ".wav" ? TapeAudio.WavToPulses(_tapeImage) : TapeAudio.ReadCsw(_tapeImage);
            double pos = 0;
            bool level = high;
            foreach (uint p in pulses)
            {
                double end = pos + p * (double)TapeRecordRate / rate;
                while (samples.Count < (long)end)
                    samples.Add(level ? (byte)1 : (byte)0);
                pos = end;
                level = !level;
            }
            return samples.ToArray();
        }
        // CDT / TZX: a copy of the tape played from its start
        tTape copy = *Tape;
        Native.Engine_TapeRewind(&copy);
        long count = ((long)Tape->total_duration_ms + 1000) * TapeRecordRate / 1000;
        long cyclesPerSample = ((long)Native.CLOCK_Z80 << Native.CYCLE_ADJUST_SHIFT) / TapeRecordRate;
        byte[] data = new byte[count];
        for (long i = 0; i < count; i++)
        {
            if (copy.dwTapeStage != Native.TAPE_END)
            {
                copy.iTapeCycleCount -= cyclesPerSample;
                if (copy.iTapeCycleCount <= 0)
                    Native.Engine_Tape_UpdateLevel(&copy);
            }
            else if (i > 0)
            {
                Array.Resize(ref data, (int)i);
                break;
            }
            data[i] = copy.bTapeLevel != 0 ? (byte)1 : (byte)0;
        }
        return data;
    }

    /// <summary>Position after the last signal of a tape (half a second after its last edge): to record after it.</summary>
    public static long EndOfTapeData(byte[] samples)
    {
        if (samples == null || samples.Length == 0)
            return 0;
        long last = 0;
        for (long i = 1; i < samples.Length; i++)
            if (samples[i] != samples[i - 1])
                last = i;
        return last == 0 ? 0 : Math.Min(samples.Length, last + TapeRecordRate / 2);
    }

    /// <summary>
    /// Cassette > Aller à la fin: the tape is wound after its last data (to record after it). A WAV or CSW tape
    /// (read sample by sample) is put exactly there; a CDT is put at its end.
    /// </summary>
    public void WindTapeToEnd()
    {
        if (RecSimple(Ev.TapeWindEnd))
            return;
        Guarded(WindTapeToEndCore);
    }

    void WindTapeToEndCore()
    {
        byte[] samples = GetTapeSamples();
        if (samples == null)
            return;
        long end = EndOfTapeData(samples);
        tTape* t = Tape;
        t->tape_play_button = 0;
        if (t->nb_blocks == 0 && t->pbPPIBuffer != null)
        {
            long index = end * t->csw_sample_rate / TapeRecordRate;
            t->pbPPIData = t->pbPPIBuffer + Math.Min(index, t->pbPPIEnd - t->pbPPIBuffer);
        }
        else
            t->dwTapeStage = Native.TAPE_END;
        t->timer_from_play_ms = (uint)(end * 1000 / TapeRecordRate);
    }

    /// <summary>Position of the tape now, in samples at 44100 Hz.</summary>
    public long TapePositionSamples => (long)Tape->timer_from_play_ms * TapeRecordRate / 1000;

    /// <summary>After each frame: the buffer of the recording is made larger before it is full.</summary>
    void TickTapeRecording()
    {
        tTape* t = Tape;
        if (t->tape_rec_button == 0 || t->pbPPIBuffer == null)
            return;
        long used = Math.Max(t->pbPPIData - t->pbPPIBuffer, _tapeRecordLength), size = t->pbPPIEnd - t->pbPPIBuffer;
        if (size - used > TapeRecordRate * 2L)
            return;
        long newSize = size * 2;
        byte* buffer = (byte*)Rt.Malloc((nuint)newSize);
        Buffer.MemoryCopy(t->pbPPIBuffer, buffer, newSize, used);
        long position = t->pbPPIData - t->pbPPIBuffer;
        Rt.Free(t->pbPPIBuffer);
        t->pbPPIBuffer = buffer;
        t->pbPPIData = buffer + position;
        t->pbPPIEnd = buffer + newSize;
    }

    /// <summary>What was recorded so far, as a WAV file (8 bits mono, 44100 Hz): TEmulator::ConvertPPIToWAV.</summary>
    public byte[] GetRecordedTapeWav()
    {
        tTape* t = Tape;
        int n = (int)Math.Min(Math.Max(TapeRecordedSamples, _tapeRecordLength), int.MaxValue - 64);
        MemoryStream ms = new(44 + n);
        BinaryWriter w = new(ms);
        w.Write("RIFF"u8);
        w.Write(36 + n);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(TapeRecordRate);
        w.Write(TapeRecordRate);
        w.Write((short)1);
        w.Write((short)8);
        w.Write("data"u8);
        w.Write(n);
        byte[] data = new byte[n];
        for (int i = 0; i < n; i++)
            data[i] = t->pbPPIBuffer[i] != 0 ? (byte)0xE0 : (byte)0x20;
        w.Write(data);
        return ms.ToArray();
    }

    /// <summary>Releases REC (the tape is then ejected) and returns the WAV of the recording.</summary>
    public byte[] StopTapeRecording()
    {
        RewindClear();
        byte[] wav = GetRecordedTapeWav();
        Tape->tape_rec_button = 0;
        EjectTape();
        return wav;
    }
}
