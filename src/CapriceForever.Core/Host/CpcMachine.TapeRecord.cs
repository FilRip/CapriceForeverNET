// CapriceForever.Core - Recording on a new tape (Cassette > Créer une cassette): TEmulator::RecordTape /
// SaveRecordedTape / ConvertPPIToWAV. The REC button is down: while the CPC drives the tape motor (SAVE), the
// engine samples the "tape write" bit of the PPI (port C bit 5) into a buffer, 44100 times a second. The buffer
// grows as needed (the original had a fixed length); the recording is given as a WAV file (8 bits mono), the
// format of the tapes recorded by the original, that this emulator reads like any WAV tape.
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

    /// <summary>Inserts a new blank tape and presses REC (TEmulator::RecordTape).</summary>
    public void StartTapeRecording(string name)
    {
        RecTapeRecord(name);
        Guarded(() => StartTapeRecordingCore(name));
    }

    void StartTapeRecordingCore(string name)
    {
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
    }

    /// <summary>After each frame: the buffer of the recording is made larger before it is full.</summary>
    void TickTapeRecording()
    {
        tTape* t = Tape;
        if (t->tape_rec_button == 0 || t->pbPPIBuffer == null) return;
        long used = t->pbPPIData - t->pbPPIBuffer, size = t->pbPPIEnd - t->pbPPIBuffer;
        if (size - used > TapeRecordRate * 2L) return;
        long newSize = size * 2;
        byte* buffer = (byte*)Rt.Malloc((nuint)newSize);
        Buffer.MemoryCopy(t->pbPPIBuffer, buffer, newSize, used);
        Rt.Free(t->pbPPIBuffer);
        t->pbPPIBuffer = buffer;
        t->pbPPIData = buffer + used;
        t->pbPPIEnd = buffer + newSize;
    }

    /// <summary>What was recorded so far, as a WAV file (8 bits mono, 44100 Hz): TEmulator::ConvertPPIToWAV.</summary>
    public byte[] GetRecordedTapeWav()
    {
        tTape* t = Tape;
        int n = (int)Math.Min(TapeRecordedSamples, int.MaxValue - 64);
        var ms = new MemoryStream(44 + n);
        var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + n); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(TapeRecordRate); w.Write(TapeRecordRate); w.Write((short)1); w.Write((short)8);
        w.Write("data"u8); w.Write(n);
        var data = new byte[n];
        for (int i = 0; i < n; i++) data[i] = t->pbPPIBuffer[i] != 0 ? (byte)0xE0 : (byte)0x20;
        w.Write(data);
        return ms.ToArray();
    }

    /// <summary>Releases REC (the tape is then ejected) and returns the WAV of the recording.</summary>
    public byte[] StopTapeRecording()
    {
        var wav = GetRecordedTapeWav();
        Tape->tape_rec_button = 0;
        EjectTape();
        return wav;
    }
}
