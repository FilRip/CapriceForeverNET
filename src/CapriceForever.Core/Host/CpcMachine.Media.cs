// CapriceForever.Core - Disks, tapes, snapshots and auto-typing.
// Port of Windows/TEmulator.cpp (LoadDisk, EjectDisk, WriteDisk, DetectAutoStart, HandleAutoType,
// InsertTape*, PlayTape, StopTape, RewindTape, EjectTape, LoadSnapshot, ApplySnapshot, ApplySnapshotChunkMEM)
// and Windows/TAudioContext.cpp (ConvertWAVToCSW). Copyright (C) Frédéric Coste - .NET port, GPL v3.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    // ================================================================== disks
    tDiskOperation* DiskOperation => (tDiskOperation*)(_context + Native.CONTEXT_OFFSET_DISKOPERATION);

    tDrive* GetDrive(DiskDrive d) => d == DiskDrive.A ? NativeCPC->FDC->DriveA : NativeCPC->FDC->DriveB;

    readonly string[] _diskNames = new string[2];

    /// <summary>Name of the disk image in the drive (null when empty).</summary>
    public string GetDiskName(DiskDrive d) => _diskNames[(int)d];

    public bool IsDiskInserted(DiskDrive d) => GetDrive(d)->dataP != null;

    /// <summary>
    /// The disk differs from the disk as it was inserted or saved (written by the CPC, changed in Outils > Disquette);
    /// its bytes put back to their values: no longer modified (CpcMachine.DiskOriginal.cs).
    /// </summary>
    public bool IsDiskModified(DiskDrive d)
    {
        tDrive* drive = GetDrive(d);
        if (drive->altered == 0)
            return false;
        if (drive->dataP != null && !DiskDiffers(d))
            drive->altered = 0;           // the same as on the disk again
        return drive->altered != 0;
    }

    public bool IsDiskWriteProtected(DiskDrive d) => GetDrive(d)->write_protected != 0;

    void SetDiskWriteProtectedCore(DiskDrive d, bool value)
    {
        tDrive* drive = GetDrive(d);
        drive->write_protected = value ? ~0u : 0u;
        drive->signal_updated++;
    }

    /// <summary>TEmulator::EjectDisk</summary>
    void EjectDiskCore(DiskDrive d)
    {
        RewindClear();       // its buffers change: the states kept no longer fit
        tDiskOperation* op = DiskOperation;
        op->NativeCPC = NativeCPC;
        op->Drive = GetDrive(d);
        op->DiskContentP = null;
        Native.Engine_DiskEject(op);
        if (op->DiskContentP != null)
        {
            Rt.Free(op->DiskContentP);
            op->DiskContentP = null;
        }
        _diskNames[(int)d] = null;
        _diskOriginal[(int)d] = null;
        op->Drive->signal_updated++;
        op->Drive->signal_content_change++;
    }

    /// <summary>TEmulator::LoadDisk (DSK and extended DSK images).</summary>
    /// <summary>True for the images converted to DSK when inserted (IPF, RAW): never written back.</summary>
    public static bool IsConvertedDiskImage(string name)
    {
        string ext = System.IO.Path.GetExtension(name ?? "").ToLowerInvariant();
        return ext == ".ipf" || ext == ".raw";
    }

    void InsertDiskCore(DiskDrive d, byte[] image, string name, bool writeProtected)
    {
        RewindClear();       // its buffers change: the states kept no longer fit
        // IPF / RAW (TEmulator: TIPFContainer / TRAWContainer then BuildDSKStructure)
        if (Disk.FluxDiskImage.IsIpf(image))
            image = Disk.FluxDiskImage.IpfToDsk(image, checkPlatform: false);
        else if (Disk.FluxDiskImage.IsRaw(image))
            image = Disk.FluxDiskImage.RawToDsk(image);
        EjectDisk(d);
        tDiskOperation* op = DiskOperation;
        op->NativeCPC = NativeCPC;
        op->Drive = GetDrive(d);
        op->disk_size = (uint)image.Length;
        op->DiskContentP = (byte*)Rt.Malloc((nuint)image.Length);
        image.AsSpan().CopyTo(new Span<byte>(op->DiskContentP, image.Length));
        if (writeProtected)
        {
            op->Drive->write_protected = ~0u;
            op->Drive->read_only = 1;
        }
        op->Drive->signal_updated++;
        op->Drive->signal_content_change++;

        uint err = Native.Engine_DiskLoad(op);
        if (err == Native.vfsErrDSKExtraInfo)
        {
            op->Drive->additional_info_available = 1;
            err = 0;
        }
        if (err != 0)
        {
            _diskCarry = null;
            EjectDisk(d);
            throw new InvalidDataException(err switch
            {
                Native.vfsErrDSKNoData => Lang.T("Media.IncompleteDiskImageMissingData"),
                Native.vfsErrDSKTooManySides => Lang.T("Media.InvalidDiskImageTooManySides"),
                Native.vfsErrDSKNoTrackInfo => Lang.T("Media.InvalidDiskImageTrackInfoSignature"),
                Native.vfsErrDSKBadSignature => Lang.T("Media.ThisFileNotDSKDiskImageSignature"),
                _ => Lang.F("Media.ErrorWhileLoadingDiskImageCode0x", err)
            });
        }
        _diskNames[(int)d] = name;
        // what it is compared with: the disk inserted, or that of a disk inserted again (swap, USIfAC)
        _diskOriginal[(int)d] = _diskCarry ?? TakeDiskOriginal(d);
        _diskCarry = null;
    }

    /// <summary>
    /// TEmulator::WriteDisk: returns the DSK image of the disk in the drive, with the CPC's changes. <paramref name="saved"/>:
    /// the image is written into its file (no longer modified, the disk is compared with it from now); false: a copy
    /// (an SNR session, a disk swapped), the disk stays as it was.
    /// </summary>
    public byte[] GetDiskImage(DiskDrive d, bool saved = true)
    {
        tDrive* drive = GetDrive(d);
        if (drive->dataP == null)
            return null;
        tDiskOperation* op = DiskOperation;
        op->NativeCPC = NativeCPC;
        op->Drive = drive;
        uint altered = drive->altered;
        if (drive->new_data_size != 0)
        {
            Native.Engine_DiskOptimize(op);
            drive->new_dataP = (byte*)Rt.Malloc(drive->new_data_size);
        }
        uint err = Native.Engine_DiskSave(op);
        if (err != 0)
            throw new IOException(Lang.F("Media.ErrorWhileSavingDiskImageCode0x", err));
        byte[] result = new byte[drive->data_size];
        new ReadOnlySpan<byte>(drive->dataP, result.Length).CopyTo(result);
        if (saved)
        {
            drive->altered = 0;
            KeepDiskOriginal(d);
        }
        else
            drive->altered = altered;
        return result;
    }

    /// <summary>TEmulator::DetectAutoStart: command that starts the program of the disk (e.g. RUN"DISC), or null.</summary>
    public string DetectAutoStart(DiskDrive d, byte user = 0)
    {
        tDiskOperation* op = DiskOperation;
        new Span<byte>(op, sizeof(tDiskOperation)).Clear();
        op->NativeCPC = NativeCPC;
        op->Drive = GetDrive(d);
        op->User = user;
        byte* command = stackalloc byte[64];
        new Span<byte>(command, 64).Clear();
        op->Param = command;
        uint rc = Native.Native_DiskAutoStart(op);
        if (rc != Native.AutoStartOK)
            return null;
        return Rt.ToStr((sbyte*)command);
    }

    // ================================================================== auto-type
    // TEmulator::HandleAutoType: one key every AUTOTYPEPRESS + AUTOTYPERELEASE frames (80 ms + 80 ms).
    const int AutoTypePressFrames = 80 / Native.CYCLES_MS + 1;
    const int AutoTypeReleaseFrames = 80 / Native.CYCLES_MS + 1;
    readonly Queue<char> _autoType = new();
    int _autoTypeDelay, _autoTypeState;
    char _autoTypeChar;

    /// <summary>Types a text on the CPC keyboard ('\n' = RETURN), after <paramref name="delayFrames"/> frames.</summary>
    public void AutoType(string text, int delayFrames = 0)
    {
        _autoType.Clear();
        foreach (char c in text)
            _autoType.Enqueue(c == '\n' ? '\r' : c);
        _autoTypeDelay = Math.Max(1, delayFrames);
        _autoTypeState = 1;
    }

    /// <summary>
    /// Types a text after the one being typed (the keyboard of the phone: each character as it comes, none lost when
    /// they come faster than the CPC takes them); <see cref="AutoTypeDel"/> = DEL.
    /// </summary>
    public void TypeMore(string text)
    {
        foreach (char c in text)
            _autoType.Enqueue(c == '\n' ? '\r' : c);
        if (_autoTypeState == 0 && _autoType.Count > 0)
        {
            _autoTypeDelay = 1;
            _autoTypeState = 1;
        }
    }

    public bool IsAutoTyping => _autoTypeState != 0;

    /// <summary>Characters still to type.</summary>
    public int AutoTypeRemaining => _autoType.Count;

    /// <summary>Stops the typing in progress (the keys are released).</summary>
    public void CancelAutoType()
    {
        if (_autoTypeState == 0)
            return;
        if (_autoTypeState == 2)
            AutoTypeKey(_autoTypeChar, false);
        _autoType.Clear();
        ReleaseMatrixKey(Native.CPC_KBD_SHIFT);
        ReleaseMatrixKey(Native.CPC_KBD_CTRL);
        _autoTypeState = 0;
    }

    /// <summary>
    /// A text of the PC made typeable on the keyboard of this CPC (its language): line ends as RETURN followed by
    /// a short pause (the time for the CPC to take the line in, or to show what it prints), typographic signs
    /// replaced (’ “ ” « » – … and non-breaking space), accents taken away when the CPC has no key for them
    /// (é -> e on an English CPC); <paramref name="skipped"/> counts the characters left out.
    /// </summary>
    public string TextForKeyboard(string text, out int skipped)
    {
        skipped = 0;
        StringBuilder sb = new(text.Length);
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (char raw in text)
        {
            string c = raw switch
            {
                '\u2018' or '\u2019' or '\u201A' or '\u2032' => "'",
                '\u201C' or '\u201D' or '\u201E' or '\u00AB' or '\u00BB' or '\u2033' => "\"",
                '\u2013' or '\u2014' or '\u2212' => "-",
                '\u2026' => "...",
                '\u00A0' or '\u202F' or '\u2009' => " ",
                '\u0153' => "oe",
                '\u0152' => "OE",
                '\u00E6' => "ae",
                '\u00C6' => "AE",
                _ => raw.ToString(),
            };
            foreach (char ch in c)
            {
                if (ch == '\n')
                {
                    sb.Append('\n').Append(AutoTypeShortPause);
                    continue;
                }
                if (Typeable(ch))
                {
                    sb.Append(ch);
                    continue;
                }
                // é -> e when the CPC (keyboard other than French) has no such key
                string plain = ch.ToString().Normalize(System.Text.NormalizationForm.FormD);
                if (plain.Length > 1 && Typeable(plain[0]))
                    sb.Append(plain[0]);
                else
                    skipped++;
            }
        }
        return sb.ToString();

        bool Typeable(char ch)
        {
            if (ch >= 256)
                return false;
            byte index = Native.ascii_to_cpc_keyindex[ch];
            return index != Native.CPC_KEY_INVALID && KeyboardMap[index] != 0xFF;
        }
    }

    /// <summary>Auto-type: one second pause.</summary>
    public const char AutoTypePause = '\uE000';
    /// <summary>Auto-type: short pause (0.3 s), after each line of a pasted text.</summary>
    public const char AutoTypeShortPause = '\uE002';
    /// <summary>Auto-type: key f1 (on the CPC+ start menu, f1 = BASIC).</summary>
    public const char AutoTypeF1 = '\uE001';
    /// <summary>Auto-type: key DEL (the delete key of the keyboard of the phone).</summary>
    public const char AutoTypeDel = '\uE003';

    /// <summary>A key of the auto-type pressed or released: f1, DEL (by their place in the matrix) or a character.</summary>
    void AutoTypeKey(char c, bool down)
    {
        byte matrix = c == AutoTypeF1 ? (byte)0x15 : c == AutoTypeDel ? (byte)0x97 : (byte)0;
        if (matrix != 0)
        {
            if (down)
                PressMatrixKey(matrix);
            else
                ReleaseMatrixKey(matrix);
        }
        else if (down)
            AsciiKeyDown(c);
        else
            AsciiKeyUp(c);
    }
    /// <summary>Prefix that leaves the CPC+ start menu for BASIC (empty on a classic CPC).</summary>
    public string AutoTypeStartBasic => IsPlus ? $"{AutoTypeF1}{AutoTypePause}" : "";

    void HandleAutoType()
    {
        if (_autoTypeState == 0 || --_autoTypeDelay > 0)
            return;
        switch (_autoTypeState)
        {
            case 1: // next key
                if (_autoType.Count == 0)
                {
                    ReleaseMatrixKey(Native.CPC_KBD_SHIFT);
                    ReleaseMatrixKey(Native.CPC_KBD_CTRL);
                    _autoTypeState = 0;
                    return;
                }
                _autoTypeChar = _autoType.Dequeue();
                if (_autoTypeChar == AutoTypePause)
                {
                    _autoTypeDelay = 50;
                    return;
                }
                if (_autoTypeChar == AutoTypeShortPause)
                {
                    _autoTypeDelay = 15;
                    return;
                }
                AutoTypeKey(_autoTypeChar, true);
                _autoTypeDelay = AutoTypePressFrames;
                _autoTypeState = 2;
                break;
            case 2: // release
                AutoTypeKey(_autoTypeChar, false);
                _autoTypeDelay = AutoTypeReleaseFrames;
                _autoTypeState = 1;
                break;
        }
    }

    // ================================================================== tapes
    tTape* Tape => NativeCPC->Tape;
    string _tapeName;

    public string TapeName => _tapeName;
    public bool IsTapeInserted => _tapeName != null;
    public bool IsTapePlaying => Tape->tape_play_button != 0;
    public bool IsTapeMotorOn => Tape->tape_motor != 0;

    /// <summary>True while a tape is being read (PLAY pressed and motor driven by the CPC).</summary>
    public bool IsTapeLoading => IsTapeInserted && IsTapePlaying && IsTapeMotorOn;

    /// <summary>True if a key of the CPC keyboard matrix (or a joystick direction/fire) is pressed.</summary>
    public bool AnyKeyPressed
    {
        get
        {
            for (int i = 0; i < Native.NATIVECPC_KEYBOARD_MATRIX_NBLINES; i++)
                if (NativeCPC->keyboard_matrix[i] != 0xFF)
                    return true;
            return false;
        }
    }

    uint _fdcSignature;
    int _diskHoldFrames;
    bool _diskMotorWasOn;

    /// <summary>
    /// Disk activity, to call once per frame: true while the drive motor turns and the FDC works
    /// (a command, data transfer or head move in the last 0.5 s, or the motor spin-up of 1.5 s).
    /// A motor left on without any FDC work (some games) is not counted as activity.
    /// </summary>
    public bool UpdateDiskActivity()
    {
        tFDC* fdc = NativeCPC->FDC;
        bool motor = fdc->motor != 0;
        uint sig = fdc->phase * 0x9E3779B1u ^ fdc->cmd_index * 0x85EBCA6Bu ^ fdc->byte_count * 0xC2B2AE35u
                   ^ fdc->sector_read_count * 0x27D4EB2Fu ^ fdc->DriveA->current_track * 31u ^ fdc->DriveB->current_track * 131u;
        if (!motor)
            _diskHoldFrames = 0;
        else if (!_diskMotorWasOn)
            _diskHoldFrames = 75;                          // spin-up wait of AMSDOS
        else if (sig != _fdcSignature || fdc->phase != Native.CMD_PHASE)
            _diskHoldFrames = Math.Max(_diskHoldFrames, 25);
        else if (_diskHoldFrames > 0)
            _diskHoldFrames--;
        _fdcSignature = sig;
        _diskMotorWasOn = motor;
        return motor && _diskHoldFrames > 0;
    }
    // ------------------------------------------------------------------ disk drive light (status bar)
    uint _ledSignature;
    int _ledHold;

    /// <summary>
    /// Drive light: the FDC is reading or writing data, or moving the head (shown a few frames after, so that a
    /// short access is seen). 0 = off, 1 = drive A, 2 = drive B; +4 when it writes.
    /// </summary>
    public int DiskLed { get; private set; }

    /// <summary>Called after each frame.</summary>
    void UpdateDiskLed()
    {
        tFDC* fdc = NativeCPC->FDC;
        uint sig = fdc->byte_count * 0x9E3779B1u ^ fdc->sector_read_count * 0x85EBCA6Bu ^ fdc->cmd_index * 0xC2B2AE35u
                   ^ fdc->DriveA->current_track * 31u ^ fdc->DriveB->current_track * 131u ^ fdc->phase * 0x27D4EB2Fu;
        bool busy = fdc->phase == Native.EXEC_PHASE || sig != _ledSignature;
        _ledSignature = sig;
        if (busy && fdc->active_drive != null)
        {
            int cmd = (int)(fdc->command[0] & 0x1F);
            bool write = cmd is 0x05 or 0x09 or 0x0D;
            DiskLed = (fdc->active_drive == fdc->DriveB ? 2 : 1) | (write ? 4 : 0);
            _ledHold = 6;                                 // 120 ms
        }
        else if (_ledHold > 0 && --_ledHold == 0)
            DiskLed = 0;
    }

    public uint TapePositionMs => Tape->timer_from_play_ms;
    public uint TapeDurationMs => Tape->total_duration_ms;

    /// <summary>TEmulator::EjectTape</summary>
    void EjectTapeCore()
    {
        RewindClear();       // its buffers change: the states kept no longer fit
        tTape* t = Tape;
        t->tape_play_button = 0;
        t->tape_rec_button = 0;
        if (t->pbCSWBuffer != null)
        {
            Rt.Free(t->pbCSWBuffer);
            t->pbCSWBuffer = null;
        }
        if (t->pbPPIBuffer != null)
        {
            Rt.Free(t->pbPPIBuffer);
            t->pbPPIBuffer = null;
        }
        Native.Engine_TapeEject(t);
        _tapeName = null;
        _tapeImage = null;
    }

    /// <summary>TEmulator::InsertTape: CDT/TZX, CSW or WAV image, chosen by the file extension.</summary>
    void InsertTapeCore(byte[] image, string name)
    {
        RewindClear();       // its buffers change: the states kept no longer fit
        string ext = Path.GetExtension(name).ToLowerInvariant();
        EjectTape();
        if (ext == ".wav")
        {
            (List<uint> pulses, uint rate, bool polarity) = TapeAudio.WavToPulses(image);
            InsertTapePulses(pulses, rate, polarity);
        }
        else if (ext == ".csw")
        {
            (List<uint> pulses, uint rate, bool polarity) = TapeAudio.ReadCsw(image);
            InsertTapePulses(pulses, rate, polarity);
        }
        else
        {
            byte* data = (byte*)Rt.Malloc((nuint)image.Length);
            image.AsSpan().CopyTo(new Span<byte>(data, image.Length));
            uint err = Native.Engine_TapeInsert(Tape, data, (uint)image.Length);
            Rt.Free(data);
            if (err != 0)
            {
                EjectTape();
                throw new InvalidDataException(Lang.F("CdtViewer.ThisFileNotValidCDTTZXTapeImageCode", err));
            }
        }
        _tapeName = name;
        _tapeImage = image;
        RewindTape();
    }

    /// <summary>TEmulator::InsertTapeCSW (the tape is a list of pulse lengths in samples).</summary>
    void InsertTapePulses(List<uint> pulses, uint sampleRate, bool startHigh)
    {
        if (pulses.Count == 0)
            throw new InvalidDataException(Lang.T("Media.NoUsableSignalThisAudioFile"));
        tTape* t = Tape;
        // CSW buffer (RLE), kept for the engine
        byte[] csw = TapeAudio.EncodeCswRle(pulses);
        t->bTapeLevel = (byte)(startHigh ? Native.TAPE_LEVEL_HIGH : Native.TAPE_LEVEL_LOW);
        t->csw_sample_rate = sampleRate;
        t->csw_cycles_per_sample = (uint)(((Native.CLOCK_Z80 + (sampleRate / 2)) << Native.TAPE_CSW_CYCLE_SHIFT) / sampleRate);
        t->iTapeCycleCount = t->csw_cycles_per_sample;
        t->pbCSWBuffer = (byte*)Rt.Malloc((nuint)csw.Length);
        csw.AsSpan().CopyTo(new Span<byte>(t->pbCSWBuffer, csw.Length));
        t->pbCSWData = t->pbCSWBuffer;
        t->pbCSWEnd = t->pbCSWBuffer + csw.Length;
        ulong total = 0;
        foreach (uint p in pulses)
            total += p;
        t->total_duration_s = (uint)(total / sampleRate) + 1;
        t->total_duration_ms = (t->total_duration_s + 1) * 1000;
        // first pulse
        t->csw_nbsamples = *t->pbCSWData++;
        if (t->csw_nbsamples == 0 && t->pbCSWEnd - t->pbCSWData >= 4)
        {
            t->csw_nbsamples = (uint)(t->pbCSWData[0] | t->pbCSWData[1] << 8 | t->pbCSWData[2] << 16 | t->pbCSWData[3] << 24);
            t->pbCSWData += 4;
        }
        // PPI buffer: one level per sample
        t->pbPPIBuffer = (byte*)Rt.Malloc((nuint)total);
        t->pbPPIData = t->pbPPIBuffer;
        t->pbPPIEnd = t->pbPPIBuffer + total;
        byte level = (byte)(startHigh ? Native.TAPE_LEVEL_HIGH : Native.TAPE_LEVEL_LOW);
        byte* p2 = t->pbPPIBuffer;
        foreach (uint n in pulses)
        {
            new Span<byte>(p2, (int)n).Fill(level);
            p2 += n;
            level = (byte)(level == Native.TAPE_LEVEL_LOW ? Native.TAPE_LEVEL_HIGH : Native.TAPE_LEVEL_LOW);
        }
        t->counter000_ms = 0;
    }

    /// <summary>TEmulator::RewindTape</summary>
    void RewindTapeCore()
    {
        tTape* t = Tape;
        Native.Engine_TapeRewind(t);
        if (t->pbPPIBuffer != null)
            t->pbPPIData = t->pbPPIBuffer;
        t->timer_from_play_ms = t->blocks != null ? t->blocks[t->current_block].time_offset_ms : 0;
        t->timer_play_ms = 0;
    }

    /// <summary>TEmulator::PlayTape</summary>
    void PlayTapeCore()
    {
        Tape->tape_play_button = 1;
        Tape->bTapeLevel = (byte)Native.TAPE_LEVEL_LOW;
        Tape->iTapeCycleCount = Native.TAPE_PLAY_START_PAUSE;
    }

    /// <summary>TEmulator::StopTape</summary>
    void StopTapeCore()
    {
        Tape->tape_play_button = 0;
        Tape->tape_rec_button = 0;
        Tape->bTapeLevel = (byte)Native.TAPE_LEVEL_LOW;
        Tape->iTapeCycleCount = Native.TAPE_PLAY_START_PAUSE;
    }

    // ================================================================== snapshots
    /// <summary>Applies a snapshot (TEmulator::LoadSnapshot / ApplySnapshot). The machine must already be the right model.</summary>
    public void LoadSnapshot(byte[] file)
    {
        SnapshotInfo info = SnapshotInfo.Read(file);
        fixed (byte* fileP = file)
        {
            byte* end = fileP + file.Length;
            // header + RAM dump
            uint ramBytes = info.DumpSizeKB * 1024;
            if (ramBytes > NativeCPC->ram_size * 1024)
                ramBytes = NativeCPC->ram_size * 1024;
            if (0x100 + ramBytes > file.Length)
                ramBytes = (uint)Math.Max(0, file.Length - 0x100);
            Buffer.MemoryCopy(fileP + 0x100, NativeCPC->pbRAM, ramBytes, ramBytes);
            if (NativeCPC->Z80OUTHandlerPtr == null || NativeCPC->SetAYRegisterPtr == null)
                throw new InvalidOperationException(Lang.T("Media.EngineNotReady"));
            ApplySnapshot(fileP);
            // chunks (version 3)
            byte* p = fileP + 0x100 + info.DumpSizeKB * 1024;
            while (p + 8 <= end)
            {
                uint size = (uint)(p[4] | p[5] << 8 | p[6] << 16 | p[7] << 24);
                if (p + 8 + size > end)
                    break;
                if ((p[0] == 'M' && p[1] == 'E' && p[2] == 'M') || (p[0] == 'M' && p[1] == 'X'))
                    ApplySnapshotChunkMEM(p, size);
                else if (p[0] == 'C' && p[1] == 'P' && p[2] == 'C' && p[3] == '+' && IsPlus)
                    ApplySnapshotChunkPLUS(p, size);
                else if (p[0] == 'C' && p[1] == 'F' && p[2] == 'C' && p[3] == 'R' && size >= 4 && _cartridgeImage != null && _cartridgeData != null)
                {
                    // the block or group of the cartridge seen when the snapshot was taken (SnapshotCartridge.cs)
                    if (_cartridgeImage.Select(p[8] | p[9] << 8 | p[10] << 16 | p[11] << 24))
                        CopyCartridgeWindow();
                }
                p += 8 + size;
            }
        }
        ReapplyMouseDevice();         // lightgun or mouse connected again (TEmulator: mLightgunPlugEvent)
    }

    const int SNA_CHUNK_PLUS_SIZE = 0x8f8;

    /// <summary>TEmulator::ApplySnapshotChunkPLUS: sprites, palette, ASIC registers and DMA.</summary>
    void ApplySnapshotChunkPLUS(byte* dataP, uint size)
    {
        if (size != SNA_CHUNK_PLUS_SIZE)
            throw new InvalidDataException(Lang.T("Media.InvalidCPCBlockSnapshot"));
        tNativeCPC* n = NativeCPC;
        tASIC* asic = n->ASIC;
        dataP += 8;
        // hardware sprites pixels
        for (uint addr = 0; addr < 0x800; addr++, dataP++)
        {
            Native.Engine_WriteASIC(n, 0x4000 + addr * 2, (byte)((*dataP >> 4) & 0xf));
            Native.Engine_WriteASIC(n, 0x4000 + addr * 2 + 1, (byte)(*dataP & 0xf));
        }
        // hardware sprites settings
        for (uint addr = 0; addr < 0x80; addr++, dataP++)
        {
            if ((addr & 7) < 5)
                Native.Engine_WriteASIC(n, 0x6000 + addr, *dataP);
            else
                asic->RegisterPage[0x2000 + addr] = *dataP;
        }
        // palette
        for (uint addr = 0; addr < 0x40; addr++, dataP++)
            Native.Engine_WriteASIC(n, 0x6400 + addr, *dataP);
        // registers
        for (uint addr = 0x6800; addr <= 0x6805; addr++)
            Native.Engine_WriteASIC(n, addr, *dataP++);
        dataP += 2;  // internal data
        dataP += 8;  // analog input channels
        // DMA
        for (uint addr = 0; addr < 0xc; addr++, dataP++)
            Native.Engine_WriteASIC(n, 0x6c00 + addr, *dataP);
        dataP += 3;  // unused
        Native.Engine_WriteASIC(n, 0x6c0f, *dataP);
        asic->RegisterPage[0x2c0f] = *dataP++;
        tDMAChannel* ch = &asic->dma_ch_0;
        for (int i = 0; i < Native.ASIC_NB_DMA_CHANNELS; i++, dataP += 7)
        {
            ch[i].loops = (ushort)(dataP[0] | dataP[1] << 8);
            ch[i].loop_address = (ushort)(dataP[2] | dataP[3] << 8);
            ch[i].pause_ticks = (ushort)(dataP[4] | dataP[5] << 8);
            ch[i].tick_cycles = dataP[6];
        }
        // the last value of the secondary ROM mapping register (RMR2, &A0-&BF; ACE, No$CPC): the page of the
        // cartridge in place of the lower ROM, and where (&0000, &4000, &8000, or the register page at &4000)
        byte rmr2 = *dataP++;
        if ((rmr2 & 0xE0) == 0xA0 && n->CartridgePages != null && (rmr2 & 7) < n->CartridgePagesCount)
        {
            uint membank = (uint)(rmr2 >> 3) & 3;
            asic->registerPageOn = (byte)(membank == 3 ? 1 : 0);
            n->GateArray->lower_ROM_bank = membank == 3 ? 0 : membank;
            n->pbROMlo = n->CartridgePages[rmr2 & 7];
        }
        asic->locked = (byte)(*dataP++ != 0 ? Native.cFalse : Native.cTrue);
        asic->lockSeqPos = *dataP;
        Native.Engine_GAMemoryManager(n);
    }

    /// <summary>TEmulator::SaveSnapshotChunkPLUS.</summary>
    byte[] SaveSnapshotChunkPLUS()
    {
        byte[] chunk = new byte[8 + SNA_CHUNK_PLUS_SIZE];
        tASIC* asic = NativeCPC->ASIC;
        fixed (byte* start = chunk)
        {
            byte* p = start;
            *p++ = (byte)'C';
            *p++ = (byte)'P';
            *p++ = (byte)'C';
            *p++ = (byte)'+';
            *p++ = SNA_CHUNK_PLUS_SIZE & 0xff;
            *p++ = SNA_CHUNK_PLUS_SIZE >> 8;
            *p++ = 0;
            *p++ = 0;
            for (int addr = 0; addr < 0x800; addr++)
                *p++ = (byte)(((asic->sprites[addr * 2] & 0xf) << 4) | (asic->sprites[addr * 2 + 1] & 0xf));
            for (int addr = 0; addr < 0x80; addr++)
                *p++ = asic->RegisterPage[0x2000 + addr];
            for (int addr = 0; addr < 0x40; addr++)
                *p++ = asic->RegisterPage[0x2400 + addr];
            for (int addr = 0; addr < 6; addr++)
                *p++ = asic->RegisterPage[0x2800 + addr];
            p += 2;   // internal data
            p += 8;   // analog input channels
            for (int addr = 0; addr < 0xc; addr++)
                *p++ = asic->RegisterPage[0x2c00 + addr];
            p += 3;   // unused
            *p++ = asic->RegisterPage[0x2c0f];
            tDMAChannel* ch = &asic->dma_ch_0;
            for (int i = 0; i < Native.ASIC_NB_DMA_CHANNELS; i++)
            {
                *p++ = (byte)ch[i].loops;
                *p++ = (byte)(ch[i].loops >> 8);
                *p++ = (byte)ch[i].loop_address;
                *p++ = (byte)(ch[i].loop_address >> 8);
                *p++ = (byte)ch[i].pause_ticks;
                *p++ = (byte)(ch[i].pause_ticks >> 8);
                *p++ = ch[i].tick_cycles;
            }
            *p++ = Rmr2Value();
            *p++ = (byte)(asic->locked == Native.cTrue ? 0 : 1);
            *p++ = (byte)asic->lockSeqPos;
        }
        return chunk;
    }

    /// <summary>The value of RMR2 that gives the lower ROM of now (a page of the cartridge, where it is): &amp;A0-&amp;BF, 0 if unknown.</summary>
    byte Rmr2Value()
    {
        tNativeCPC* n = NativeCPC;
        if (n->CartridgePages == null)
            return 0;
        for (uint page = 0; page < 8 && page < n->CartridgePagesCount; page++)
        {
            if (n->CartridgePages[page] != n->pbROMlo)
                continue;
            uint membank = n->ASIC->registerPageOn != 0 ? 3 : n->GateArray->lower_ROM_bank & 3;
            return (byte)(0xA0 | membank << 3 | page);
        }
        return 0;
    }

    void ApplySnapshotChunkMEM(byte* p, uint size)
    {
        uint offset;
        if (p[2] == 'M')
            offset = (uint)(p[3] - '0') * 0x10000;
        else
        {
            offset = (uint)((p[2] - '0') * 0x10) * 0x10000;
            if (p[3] >= 'a')
                offset += (uint)(p[3] - 'a' + 0xA) * 0x10000;
            else if (p[3] >= 'A')
                offset += (uint)(p[3] - 'A' + 0xA) * 0x10000;
            else
                offset += (uint)(p[3] - '0') * 0x10000;
        }
        if (offset > (NativeCPC->ram_size - 64) * 1024)
            return;
        if (size < 0x10000)
        {
            if (Native.DecodeRLE(NativeCPC->pbRAM + offset, p + 8, size, 0x10000, 0xE5) != 0x10000)
                throw new InvalidDataException(Lang.T("Media.InvalidSnapshotWrongCompressedMemory"));
        }
        else
            Buffer.MemoryCopy(p + 8, NativeCPC->pbRAM + offset, 0x10000, 0x10000);
    }

    /// <summary>TEmulator::ApplySnapshot</summary>
    void ApplySnapshot(byte* sh)
    {
        tNativeCPC* n = NativeCPC;
        tZ80* z = n->Z80;
        z->Regs.AF.UChar.h = sh[0x12];
        z->Regs.AF.UChar.l = sh[0x11];
        z->Regs.BC.UChar.h = sh[0x14];
        z->Regs.BC.UChar.l = sh[0x13];
        z->Regs.DE.UChar.h = sh[0x16];
        z->Regs.DE.UChar.l = sh[0x15];
        z->Regs.HL.UChar.h = sh[0x18];
        z->Regs.HL.UChar.l = sh[0x17];
        z->Regs.R = (byte)(sh[0x19] & 0x7F);
        z->Regs.Rb7 = (byte)(sh[0x19] & 0x80);
        z->Regs.I = sh[0x1A];
        // both ways: a snapshot taken under DI must not keep the interrupts of the machine it is loaded into
        z->Regs.IFF1 = sh[0x1B] != 0 ? (byte)Native.Pflag : (byte)0;
        z->Regs.IFF2 = sh[0x1C] != 0 ? (byte)Native.Pflag : (byte)0;
        z->Regs.HALT = 0;
        z->Regs.EI_issued = 0;
        z->Regs.IX.UChar.h = sh[0x1E];
        z->Regs.IX.UChar.l = sh[0x1D];
        z->Regs.IY.UChar.h = sh[0x20];
        z->Regs.IY.UChar.l = sh[0x1F];
        z->Regs.SP.UChar.h = sh[0x22];
        z->Regs.SP.UChar.l = sh[0x21];
        z->Regs.PC.UChar.h = sh[0x24];
        z->Regs.PC.UChar.l = sh[0x23];
        z->Regs.IM = sh[0x25];
        z->Regs.AFx.UChar.h = sh[0x27];
        z->Regs.AFx.UChar.l = sh[0x26];
        z->Regs.BCx.UChar.h = sh[0x29];
        z->Regs.BCx.UChar.l = sh[0x28];
        z->Regs.DEx.UChar.h = sh[0x2B];
        z->Regs.DEx.UChar.l = sh[0x2A];
        z->Regs.HLx.UChar.h = sh[0x2D];
        z->Regs.HLx.UChar.l = sh[0x2C];

        // Gate Array
        tGateArray* ga = n->GateArray;
        tLittleEndianRegister port = default;
        port.UChar.h = 0x7F;
        for (int i = 0; i < 17; i++)
        {
            ga->pen = (uint)i;
            n->Z80OUTHandlerPtr(n, port, (uint)(sh[0x2F + i] | (1 << 6)));
            if (ga->newcolor_delay != 0)
            {
                ga->newcolor_delay = 0;
                ga->ink_values[ga->pen] = ga->newcolor;
                ga->palette[ga->pen] = n->colours[ga->newcolor];
            }
        }
        n->Z80OUTHandlerPtr(n, port, (uint)(sh[0x2E] & 0x3F));
        n->Z80OUTHandlerPtr(n, port, (uint)((sh[0x40] & 0x3F) | (2 << 6)));
        n->Z80OUTHandlerPtr(n, port, (uint)((sh[0x41] & 0x3F) | (3 << 6)));
        // CRTC
        port.UChar.h = 0xBD;
        for (int i = 0; i < 18; i++)
        {
            n->CRTC->reg_select = (uint)i;
            n->Z80OUTHandlerPtr(n, port, sh[0x43 + i]);
        }
        port.UChar.h = 0xBC;
        n->Z80OUTHandlerPtr(n, port, sh[0x42]);
        // ROM select
        port.UChar.h = 0xDF;
        n->Z80OUTHandlerPtr(n, port, sh[0x55]);
        // PPI
        port.UChar.h = 0xF7;
        n->Z80OUTHandlerPtr(n, port, sh[0x59]);
        port.UChar.h = 0xF4;
        n->Z80OUTHandlerPtr(n, port, sh[0x56]);
        port.UChar.h = 0xF5;
        n->Z80OUTHandlerPtr(n, port, sh[0x57]);
        port.UChar.h = 0xF6;
        n->Z80OUTHandlerPtr(n, port, sh[0x58]);
        // PSG
        tPSG* psg = n->PSG;
        psg->control = n->PPI->portC;
        psg->reg_select = sh[0x5A];
        for (int i = 0; i < 16; i++)
            n->SetAYRegisterPtr(psg, (uint)i, sh[0x5B + i]);

        if (sh[0x10] < 3)
            return;

        // Version 3
        n->FDC->motor = sh[0x9C];
        n->FDC->DriveA->current_track = sh[0x9D];
        n->FDC->DriveB->current_track = sh[0x9E];
        n->printer_port = (byte)(sh[0xA1] ^ 0x80);
        psg->AmplitudeEnv = sh[0xA2] << 1;
        psg->FirstPeriod = 0;
        byte env = psg->RegisterAY.UChar.EnvType;
        if (sh[0xA3] == 0x01 && env is 4 or 5 or 6 or 7 or 13 or 14 or 15)
            psg->FirstPeriod = 1;
        else if (sh[0xA3] == 0xFF && env is 0 or 1 or 2 or 3 or 9 or 10 or 11)
            psg->FirstPeriod = 1;

        tCRTC* crtc = n->CRTC;
        tVDU* vdu = n->VDU;
        crtc->addr = (uint)(sh[0xA5] + sh[0xA6] * 256);
        vdu->scanline = sh[0xA7] + sh[0xA8] * 256;
        if (vdu->scanline > crtc->MaxVSync)
            vdu->scanline = crtc->MaxVSync;
        crtc->char_count = sh[0xA9];
        crtc->line_count = (uint)(sh[0xAB] & 127);
        crtc->raster_count = (uint)(sh[0xAC] & 31);
        crtc->hsw_count = sh[0xAE] & 15;
        crtc->vsw_count = sh[0xAF] & 15;
        uint flags = (uint)(sh[0xB0] + sh[0xB1] * 256);
        crtc->flag_invsync = (flags & 1) != 0 ? 1u : 0u;
        if ((flags & 2) != 0)
        {
            crtc->flags1.inHSYNC = 0xFF;
            crtc->flag_hadhsync = 1;
            if (crtc->hsw_count >= 3 && crtc->hsw_count < 7)
                crtc->flag_inmonhsync = 1;
        }
        crtc->flag_invta = (flags & 0x80) != 0 ? 1u : 0u;
        ga->hs_count = (uint)(sh[0xB2] & 3);
        ga->sl_count = sh[0xB3];
        z->Regs.int_pending = sh[0xB4];
        crtc->sl_count = crtc->flag_invta != 0 ? 0 : ((crtc->line_count << 3) | (crtc->raster_count & 7));
    }

    /// <summary>
    /// Saves a version 3 snapshot (header + uncompressed RAM, readable by every CPC emulator); on a CPC+, with its
    /// cartridge unless <paramref name="withCartridge"/> is false (the states of libretro: the cartridge is the content).
    /// </summary>
    public byte[] SaveSnapshot(bool withCartridge = true)
    {
        tNativeCPC* n = NativeCPC;
        uint ramKB = Math.Min(n->ram_size, 128u);
        byte[] file = new byte[0x100 + ramKB * 1024];
        fixed (byte* sh = file)
        {
            Encoding.ASCII.GetBytes("MV - SNA").CopyTo(file, 0);
            sh[0x10] = 3;
            tZ80* z = n->Z80;
            sh[0x11] = z->Regs.AF.UChar.l;
            sh[0x12] = z->Regs.AF.UChar.h;
            sh[0x13] = z->Regs.BC.UChar.l;
            sh[0x14] = z->Regs.BC.UChar.h;
            sh[0x15] = z->Regs.DE.UChar.l;
            sh[0x16] = z->Regs.DE.UChar.h;
            sh[0x17] = z->Regs.HL.UChar.l;
            sh[0x18] = z->Regs.HL.UChar.h;
            sh[0x19] = (byte)((z->Regs.R & 0x7F) | (z->Regs.Rb7 & 0x80));
            sh[0x1A] = z->Regs.I;
            sh[0x1B] = (byte)(z->Regs.IFF1 != 0 ? 1 : 0);
            sh[0x1C] = (byte)(z->Regs.IFF2 != 0 ? 1 : 0);
            sh[0x1D] = z->Regs.IX.UChar.l;
            sh[0x1E] = z->Regs.IX.UChar.h;
            sh[0x1F] = z->Regs.IY.UChar.l;
            sh[0x20] = z->Regs.IY.UChar.h;
            sh[0x21] = z->Regs.SP.UChar.l;
            sh[0x22] = z->Regs.SP.UChar.h;
            sh[0x23] = z->Regs.PC.UChar.l;
            sh[0x24] = z->Regs.PC.UChar.h;
            sh[0x25] = z->Regs.IM;
            sh[0x26] = z->Regs.AFx.UChar.l;
            sh[0x27] = z->Regs.AFx.UChar.h;
            sh[0x28] = z->Regs.BCx.UChar.l;
            sh[0x29] = z->Regs.BCx.UChar.h;
            sh[0x2A] = z->Regs.DEx.UChar.l;
            sh[0x2B] = z->Regs.DEx.UChar.h;
            sh[0x2C] = z->Regs.HLx.UChar.l;
            sh[0x2D] = z->Regs.HLx.UChar.h;
            tGateArray* ga = n->GateArray;
            sh[0x2E] = (byte)ga->pen;
            for (int i = 0; i < 17; i++)
                sh[0x2F + i] = (byte)ga->ink_values[i];
            sh[0x40] = (byte)(ga->ROM_config & 0x3F);
            sh[0x41] = (byte)(ga->RAM_config & 0x3F);
            sh[0x42] = (byte)n->CRTC->reg_select;
            for (int i = 0; i < 18; i++)
                sh[0x43 + i] = (byte)n->CRTC->registers[i];
            sh[0x55] = (byte)ga->upper_ROM;
            sh[0x56] = (byte)n->PPI->portA;
            sh[0x57] = (byte)n->PPI->portB;
            sh[0x58] = (byte)n->PPI->portC;
            sh[0x59] = (byte)n->PPI->control;
            sh[0x5A] = (byte)n->PSG->reg_select;
            for (int i = 0; i < 16; i++)
                sh[0x5B + i] = n->PSG->RegisterAY.Index[i];
            sh[0x6B] = (byte)ramKB;
            sh[0x6C] = (byte)(ramKB >> 8);
            sh[0x6D] = n->CPCModel switch
            {
                Native.PLUS_MODEL_6128_UK or Native.PLUS_MODEL_6128_FR or Native.PLUS_MODEL_6128_SP => 4,
                Native.PLUS_MODEL_464_UK or Native.PLUS_MODEL_464_FR or Native.PLUS_MODEL_464_SP => 5,
                Native.CPC_MODEL_464_UK or Native.CPC_MODEL_464_FR or Native.CPC_MODEL_464_SP => 0,
                Native.CPC_MODEL_664_UK or Native.CPC_MODEL_664_FR => 1,
                _ => 2,
            };
            sh[0x9C] = (byte)n->FDC->motor;
            sh[0x9D] = (byte)n->FDC->DriveA->current_track;
            sh[0x9E] = (byte)n->FDC->DriveB->current_track;
            sh[0xA1] = (byte)(n->printer_port ^ 0x80);
            sh[0xA4] = (byte)n->crtc_type;
            sh[0xA5] = (byte)n->CRTC->addr;
            sh[0xA6] = (byte)(n->CRTC->addr >> 8);
            sh[0xA7] = (byte)n->VDU->scanline;
            sh[0xA8] = (byte)(n->VDU->scanline >> 8);
            sh[0xA9] = (byte)n->CRTC->char_count;
            sh[0xAB] = (byte)n->CRTC->line_count;
            sh[0xAC] = (byte)n->CRTC->raster_count;
            sh[0xAE] = (byte)n->CRTC->hsw_count;
            sh[0xAF] = (byte)n->CRTC->vsw_count;
            uint flags = (n->CRTC->flag_invsync != 0 ? 1u : 0) | (n->CRTC->flags1.inHSYNC != 0 ? 2u : 0) | (n->CRTC->flag_invta != 0 ? 0x80u : 0);
            sh[0xB0] = (byte)flags;
            sh[0xB2] = (byte)ga->hs_count;
            sh[0xB3] = (byte)ga->sl_count;
            sh[0xB4] = z->Regs.int_pending;
            Encoding.ASCII.GetBytes("Caprice Forever .NET").CopyTo(file, 0xE0);
            Buffer.MemoryCopy(n->pbRAM, sh + 0x100, ramKB * 1024, ramKB * 1024);
        }
        // CPC+ : ASIC state in a "CPC+" chunk (version 3 format)
        if (IsPlus)
        {
            byte[] plus = SaveSnapshotChunkPLUS();
            int len = file.Length;
            Array.Resize(ref file, len + plus.Length);
            plus.CopyTo(file, len);
            // and its cartridge (CART, CFCR: SnapshotCartridge.cs), but a system one not changed (the snapshot stays small)
            if (withCartridge && _cartridgeImage != null && (_cartridgeImage.Modified || !Cartridge.IsSystem(_settings.CartridgePath)))
            {
                byte[] cart = SnapshotCartridge.Chunks(_cartridgeImage, _settings.CartridgePath);
                len = file.Length;
                Array.Resize(ref file, len + cart.Length);
                cart.CopyTo(file, len);
            }
        }
        return file;
    }
}
