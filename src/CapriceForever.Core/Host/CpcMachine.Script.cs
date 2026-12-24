// CapriceForever.Core - What the scripts of Cheats > Scripts need from the machine (TCheatAction* of the original):
// the RAM of the CPC as it is (diff=, equal=), the keyboard matrix (cpckeypressed=, pressedkeyscount=, shift/ctrl),
// the sides of a disk (flipsides), the tape counter (tapecounter=), the tape and printer ports (notape, noprinter).
using System;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>A byte of the RAM of the CPC (bank 0, not the ROMs: *(NativeCPC->pbRAM + address)).</summary>
    public byte PeekRam(int address) => NativeCPC->pbRAM[address & 0xFFFF];

    /// <summary>Key of the matrix pressed (code (line &lt;&lt; 4) | bit, as PRESS_KEY).</summary>
    public bool IsMatrixKeyPressed(int code) =>
        (code >> 4) < Native.NATIVECPC_KEYBOARD_MATRIX_NBLINES && (NativeCPC->keyboard_matrix[code >> 4] & (1 << (code & 7))) == 0;

    /// <summary>Number of keys pressed in the keyboard matrix (joysticks included).</summary>
    public int PressedKeysCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Native.NATIVECPC_KEYBOARD_MATRIX_NBLINES; i++)
                for (int b = 0; b < 8; b++)
                    if ((NativeCPC->keyboard_matrix[i] & (1 << b)) == 0)
                        n++;
            return n;
        }
    }

    /// <summary>Releases all the keys of the matrix (keyup=all).</summary>
    public void ReleaseAllMatrixKeys()
    {
        if (InputLocked)
            return;
        if (_netLocal != null)
        {
            Array.Fill(_netLocal, (byte)0xFF);
            return;
        }
        for (int i = 0; i < Native.NATIVECPC_KEYBOARD_MATRIX_NBLINES; i++)
            NativeCPC->keyboard_matrix[i] = 0xFF;
    }

    /// <summary>The disk of a drive turned over (other side of a double sided disk): DriveAFlipped.</summary>
    public bool IsDiskFlipped(DiskDrive d) => GetDrive(d)->flipped != 0;
    public void SetDiskFlipped(DiskDrive d, bool flipped)
    {
        GetDrive(d)->flipped = flipped ? 1u : 0u;
        GetDrive(d)->signal_updated++;
    }

    /// <summary>Puts the tape at <paramref name="ms"/> from its start (tapecounter=: 3 s per unit of the counter).</summary>
    public void SetTapePositionMs(long ms)
    {
        tTape* t = Tape;
        if (!IsTapeInserted)
            return;
        ms = Math.Max(0, ms);
        t->tape_play_button = 0;
        if (t->nb_blocks == 0 && t->pbPPIBuffer != null)
        {
            // WAV / CSW: read sample by sample
            long index = ms * t->csw_sample_rate / 1000;
            t->pbPPIData = t->pbPPIBuffer + Math.Min(index, t->pbPPIEnd - t->pbPPIBuffer);
        }
        else
        {
            // CDT: wound from the start by the engine, without the CPU
            Native.Engine_TapeRewind(t);
            long cycles = ms * (Native.CLOCK_Z80 / 1000) << Native.CYCLE_ADJUST_SHIFT;
            long step = 4000L << Native.CYCLE_ADJUST_SHIFT;        // 1 ms
            while (cycles > 0 && t->dwTapeStage != Native.TAPE_END)
            {
                t->iTapeCycleCount -= step;
                cycles -= step;
                while (t->iTapeCycleCount <= 0 && t->dwTapeStage != Native.TAPE_END)
                    Native.Engine_Tape_UpdateLevel(t);
            }
        }
        t->timer_from_play_ms = (uint)Math.Min(ms, uint.MaxValue);
        t->timer_play_ms = 0;
    }

    /// <summary>Tape port (notape: nothing plugged) and printer port (noprinter).</summary>
    public void SetTapeConnected(bool connected) => Tape->connected = connected ? 1u : 0u;
    public void SetPrinterConnected(bool connected) => NativeCPC->Printer->connected = connected ? 1u : 0u;

    /// <summary>Samples of a tape (GetTapeSamples) as a WAV file, 8 bits mono at 44100 Hz.</summary>
    public static byte[] TapeSamplesToWav(byte[] samples)
    {
        System.IO.MemoryStream ms = new(44 + samples.Length);
        System.IO.BinaryWriter w = new(ms);
        w.Write("RIFF"u8);
        w.Write(36 + samples.Length);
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
        w.Write(samples.Length);
        foreach (byte s in samples)
            w.Write(s != 0 ? (byte)0xE0 : (byte)0x20);
        return ms.ToArray();
    }

    /// <summary>Samples of a tape as a CSW 1.01 file (RLE of the lengths of the levels).</summary>
    public static byte[] TapeSamplesToCsw(byte[] samples)
    {
        System.IO.MemoryStream ms = new();
        System.IO.BinaryWriter w = new(ms);
        w.Write(System.Text.Encoding.ASCII.GetBytes("Compressed Square Wave"));
        w.Write((byte)0x1A);
        w.Write((byte)1);
        w.Write((byte)1);
        w.Write((ushort)TapeRecordRate);
        w.Write((byte)1);                                    // RLE
        w.Write((byte)(samples.Length > 0 && samples[0] != 0 ? 1 : 0));
        w.Write((byte)0);
        w.Write((byte)0);
        w.Write((byte)0);
        int i = 0;
        while (i < samples.Length)
        {
            int j = i;
            while (j < samples.Length && (samples[j] != 0) == (samples[i] != 0))
                j++;
            int run = j - i;
            if (run < 256)
                w.Write((byte)run);
            else
            {
                w.Write((byte)0);
                w.Write(run);
            }
            i = j;
        }
        return ms.ToArray();
    }

    /// <summary>Samples of a tape as PPI data: one byte per sample at 44100 Hz, &amp;80 (high) or &amp;00 (low).</summary>
    public static byte[] TapeSamplesToPpi(byte[] samples)
    {
        byte[] data = new byte[samples.Length];
        for (int i = 0; i < samples.Length; i++)
            data[i] = samples[i] != 0 ? (byte)Native.TAPE_LEVEL_HIGH : (byte)0;
        return data;
    }
}

public sealed unsafe partial class CpcMachine
{
    /// <summary>
    /// sectorflagsa=: gives the status bytes ST1 and ST2 (errors read by the FDC) to the sectors of ID C H R N of the
    /// disk of a drive, on every track and side (TCheatActionSectorFlagsA). Returns the number of sectors changed.
    /// </summary>
    public int SetSectorFlags(DiskDrive d, byte c, byte h, byte r, byte n, byte st1, byte st2)
    {
        tDrive* drive = GetDrive(d);
        if (drive->dataP == null)
            return 0;
        int changed = 0, sides = drive->sides != 0 ? 2 : 1;
        for (int t = 0; t < drive->tracks && t < Native.DSK_TRACKMAX; t++)
            for (int s = 0; s < sides; s++)
            {
                tTrack* track = GetTrack(drive, t, s);
                for (int i = 0; i < track->sectors && i < Native.DSK_SECTORMAX; i++)
                {
                    tSector* sector = &track->sector_0 + i;
                    if (sector->CHRN[0] == c && sector->CHRN[1] == h && sector->CHRN[2] == r && sector->CHRN[3] == n)
                    {
                        sector->flags[0] = st1;
                        sector->flags[1] = st2;
                        changed++;
                    }
                }
            }
        return changed;
    }
}
