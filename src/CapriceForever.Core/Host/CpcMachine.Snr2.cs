// CapriceForever.Core - SNR 2 sessions (.snr2): a session of Caprice Forever .NET that plays again on its own,
// whatever the machine of the person who plays it.
//
// In addition to the SNR (snapshot + keyboard frame by frame), the file holds:
//   - the machine: model, CRTC, memory, peripherals and all its ROMs (system, BASIC, AMSDOS, upper ROMs,
//     cartridge, Multiface 2);
//   - the state of the machine beyond the .sna: all the RAM (extensions too), the fine counters of the Z80,
//     CRTC, Gate Array, PPI, PSG and ASIC (with the register page and the sprites);
//   - the disks in the drives as they are in memory (modifications not saved included), the tape with its position;
//   - the mouse / lightgun connected;
//   - frame by frame, besides the keyboard: disks and tapes inserted, ejected, protected, tape play / stop / rewind,
//     reset, Multiface 2 stop, mouse moves and buttons, and the changes made with the tools (poke, debugger
//     registers, assembler, CRTC registers, inks, ASIC colours, bytes and sectors of the disks: Outils > Disquette and Outils > Fichiers).
// The writes of the CPC on the disks are not stored: they are done again identically during the playing.
//
// File: "CF-SNR2" + version byte, then a GZip stream of chunks (4 bytes id, 4 bytes size, data).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    const byte Snr2Version = 1;
    static readonly byte[] Snr2Magic = Encoding.ASCII.GetBytes("CF-SNR2");

    // events of the stream
    enum Ev : byte
    {
        Keys = 1,
        DiskInsert,
        DiskEject,
        DiskProtect,
        TapeInsert,
        TapeEject,
        TapePlay,
        TapeStop,
        TapeRewind,
        Reset,
        Mf2Stop,
        MouseDevice,
        MouseMove,
        MouseButton,
        MouseLeave,
        Poke,
        Register,
        Ink,
        CrtcAdjust,
        AsicColour,
        AsicWrite,
        DiskByte,
        DiskSector,
        TapeRecord,
        TapeRecordAt,
        TapeWindEnd,
        RunDisk,                // network games only (CpcMachine.RunDisk)
        End = 255,
    }

    // ------------------------------------------------------------------ recording
    MemoryStream _snr2Events;
    BinaryWriter _snr2W;
    byte[] _snr2Start;
    long _snr2LastFrame;
    int _recGuard;              // > 0: inside a recorded call (its inner calls are not recorded again)
    bool _snrApplying;          // the events of a session are being applied

    public bool IsRecordingSnr2 => _snr2W != null;

    /// <summary>Starts recording an SNR 2 session from now.</summary>
    public void StartSnr2Recording()
    {
        StopSnrPlayback();
        StopSnrRecordingSilently();
        _snr2Start = SaveSnr2Start();
        for (int i = 0; i < 10; i++)
            _snrLastKeys[i] = NativeCPC->keyboard_matrix[i];
        _snr2Events = new MemoryStream();
        _snr2W = new BinaryWriter(_snr2Events);
        _snrFrames = 0;
        _snr2LastFrame = 0;
    }

    /// <summary>Notes an event (called at the start of the recorded methods).</summary>
    bool Rec(Ev type)
    {
        if (_snr2W == null || _snrApplying || _recGuard > 0)
            return false;
        // frames elapsed since the previous event (7 bits per byte)
        ulong delta = (ulong)(_snrFrames - _snr2LastFrame);
        _snr2LastFrame = _snrFrames;
        do
        {
            byte b = (byte)(delta & 0x7F);
            delta >>= 7;
            _snr2W.Write((byte)(b | (delta != 0 ? 0x80 : 0)));
        } while (delta != 0);
        _snr2W.Write((byte)type);
        return true;
    }

    static void WriteBytes(BinaryWriter w, byte[] data)
    {
        w.Write(data?.Length ?? -1);
        if (data != null)
            w.Write(data);
    }
    static byte[] ReadBytes(BinaryReader r)
    {
        int n = r.ReadInt32();
        return n < 0 ? null : r.ReadBytes(n);
    }

    /// <summary>Keyboard of the frame (start of RunFrame, after the other events of this moment).</summary>
    void RecordSnr2Keys()
    {
        if (_snr2W == null)
            return;
        byte* m = NativeCPC->keyboard_matrix;
        bool changed = false;
        for (int i = 0; i < 10; i++)
            if (m[i] != _snrLastKeys[i])
                changed = true;
        if (!changed)
            return;
        if (Rec(Ev.Keys))
            for (int i = 0; i < 10; i++)
                _snr2W.Write(m[i]);
        for (int i = 0; i < 10; i++)
            _snrLastKeys[i] = m[i];
    }

    /// <summary>Ends the recording and gives the .snr2 file.</summary>
    public byte[] StopSnr2Recording()
    {
        if (_snr2W == null)
            return null;
        Rec(Ev.End);
        _snr2W.Flush();
        byte[] events = _snr2Events.ToArray();
        _snr2W = null;
        _snr2Events = null;
        MemoryStream output = new();
        output.Write(Snr2Magic);
        output.WriteByte(Snr2Version);
        using (GZipStream gz = new(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gz.Write(_snr2Start);
            WriteChunk(gz, "EVNT", events);
        }
        _snr2Start = null;
        return output.ToArray();
    }

    static void WriteChunk(Stream s, string id, byte[] data)
    {
        s.Write(Encoding.ASCII.GetBytes(id));
        s.Write(BitConverter.GetBytes(data.Length));
        s.Write(data);
    }

    /// <summary>Everything that defines the machine and its state now (chunks).</summary>
    byte[] SaveSnr2Start()
    {
        MemoryStream s = new();
        tNativeCPC* n = NativeCPC;
        WriteChunk(s, "MACH", JsonSerializer.SerializeToUtf8Bytes(_settings, CoreJsonContext.Default.CpcSettings));
        WriteChunk(s, "SNAP", SaveSnapshot());
        // all the RAM (the .sna stops at 128 Kb)
        byte[] ram = new byte[n->ram_size * 1024];
        Marshal.Copy((nint)n->pbRAM, ram, 0, ram.Length);
        WriteChunk(s, "XRAM", ram);
        WriteChunk(s, "STAT", SaveEngineState());
        for (int d = 0; d < 2; d++)
        {
            DiskDrive drive = (DiskDrive)d;
            if (!IsDiskInserted(drive))
                continue;
            MemoryStream w = new();
            BinaryWriter bw = new(w);
            bw.Write(GetDiskName(drive) ?? "");
            bw.Write(IsDiskWriteProtected(drive));
            WriteBytes(bw, GetDiskImage(drive, saved: false));
            WriteChunk(s, d == 0 ? "DSKA" : "DSKB", w.ToArray());
        }
        if (_tapeImage != null && IsTapeInserted)
            WriteChunk(s, "TAPE", SaveTapeState());
        byte[] mouse = [(byte)_mouseDevice];
        WriteChunk(s, "MOUS", mouse);
        byte[] keys = new byte[10];
        for (int i = 0; i < 10; i++)
            keys[i] = n->keyboard_matrix[i];
        WriteChunk(s, "KEYS", keys);
        return s.ToArray();
    }

    // ------------------------------------------------------------------ fine state of the engine
    // The scalar fields (not the pointers) of the chips are copied as they are: the same machine has the same layout.
    static readonly HashSet<string> NotRestored =
    [
        // sound buffers: they belong to the machine that plays
        "FilledBufferSize", "SndBufferSize", "buffer_full", "signal_Left_Chan_Ready", "signal_Right_Chan_Ready",
        "snd_enabled",
    ];

    static readonly Dictionary<Type, List<(int Offset, int Size)>> ScalarCache = [];

    static List<(int Offset, int Size)> ScalarFields(Type t)
    {
        lock (ScalarCache)
        {
            if (ScalarCache.TryGetValue(t, out List<(int Offset, int Size)> list))
                return list;
            list = new List<(int, int)>();
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (NotRestored.Contains(f.Name) || HasPointer(f.FieldType))
                    continue;
                int? offset = f.GetCustomAttribute<FieldOffsetAttribute>()?.Value;
                // (native code of iOS: the attribute may not be seen, its place is asked otherwise)
                if (offset == null)
                    try
                    {
                        offset = (int)Marshal.OffsetOf(t, f.Name);
                    }
                    catch (Exception)
                    {
                    }
                if (offset == null)
                    continue;
                list.Add((offset.Value, Marshal.SizeOf(f.FieldType.IsEnum ? Enum.GetUnderlyingType(f.FieldType) : f.FieldType)));
            }
            ScalarCache[t] = list;
            return list;
        }
    }

    static bool HasPointer(Type t)
    {
        if (t.IsPointer || t.IsFunctionPointer || t == typeof(nint) || t == typeof(nuint))
            return true;
        if (t.IsPrimitive || t.IsEnum)
            return false;
        foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            if (HasPointer(f.FieldType))
                return true;
        return false;
    }

    static void SaveScalars<T>(BinaryWriter w, T* p) where T : unmanaged
    {
        byte[] raw = new byte[sizeof(T)];
        Marshal.Copy((nint)p, raw, 0, raw.Length);
        w.Write(raw.Length);
        w.Write(raw);
    }

    static void RestoreScalars<T>(BinaryReader r, T* p) where T : unmanaged
    {
        int n = r.ReadInt32();
        byte[] raw = r.ReadBytes(n);
        if (n != sizeof(T))
            return;           // other layout: left as the snapshot put it
        byte* dst = (byte*)p;
        foreach ((int offset, int size) in ScalarFields(typeof(T)))
            for (int i = 0; i < size; i++)
                dst[offset + i] = raw[offset + i];
    }

    byte[] SaveEngineState()
    {
        tNativeCPC* n = NativeCPC;
        MemoryStream s = new();
        BinaryWriter w = new(s);
        SaveScalars(w, n->Z80);
        SaveScalars(w, n->CRTC);
        SaveScalars(w, n->GateArray);
        SaveScalars(w, n->PPI);
        SaveScalars(w, n->PSG);
        w.Write(n->timer_from_reset);
        w.Write(IsPlus);
        if (IsPlus && n->ASIC != null)
        {
            SaveScalars(w, n->ASIC);
            byte[] page = new byte[16384];
            Marshal.Copy((nint)n->ASIC->RegisterPage, page, 0, page.Length);
            w.Write(page);
            byte[] sprites = new byte[4096];
            Marshal.Copy((nint)n->ASIC->sprites, sprites, 0, sprites.Length);
            w.Write(sprites);
        }
        return s.ToArray();
    }

    void RestoreEngineState(byte[] data)
    {
        tNativeCPC* n = NativeCPC;
        BinaryReader r = new(new MemoryStream(data));
        RestoreScalars(r, n->Z80);
        RestoreScalars(r, n->CRTC);
        RestoreScalars(r, n->GateArray);
        RestoreScalars(r, n->PPI);
        RestoreScalars(r, n->PSG);
        n->timer_from_reset = r.ReadUInt64();
        bool plus = r.ReadBoolean();
        if (plus && IsPlus && n->ASIC != null)
        {
            RestoreScalars(r, n->ASIC);
            Marshal.Copy(r.ReadBytes(16384), 0, (nint)n->ASIC->RegisterPage, 16384);
            Marshal.Copy(r.ReadBytes(4096), 0, (nint)n->ASIC->sprites, 4096);
        }
    }

    // ------------------------------------------------------------------ tape with its position
    byte[] _tapeImage;          // image of the tape inserted (for the SNR 2 sessions)

    // cursors of tTape: offset in one of the buffers of the tape
    static readonly int[] TapeCursorOffsets =
    [
        32,  // pwTapePulseTablePtr
        40,  // pbTapeBlock
        48,  // pbTapeBlockData
        112, // pbCSWData
        136, // pbPPIData
        152, // pbGenSymDef
        160, // pbGenStream
        168, // pbGenSymbolData
    ];

    byte*[] TapeRegions(tTape* t) => new[]
    {
        (byte*)t->pwTapePulseTable, (byte*)t->pwTapePulseTableEnd,
        t->pbTapeImage, t->pbTapeImageEnd,
        t->pbCSWBuffer, t->pbCSWEnd,
        t->pbPPIBuffer, t->pbPPIEnd,
    };

    byte[] SaveTapeState()
    {
        tTape* t = Tape;
        MemoryStream s = new();
        BinaryWriter w = new(s);
        w.Write(_tapeName ?? "");
        WriteBytes(w, _tapeImage);
        SaveScalars(w, t);
        byte*[] regions = TapeRegions(t);
        foreach (int off in TapeCursorOffsets)
        {
            byte* ptr = *(byte**)((byte*)t + off);
            int region = -1;
            long offset = 0;
            for (int i = 0; i < regions.Length; i += 2)
                if (ptr != null && regions[i] != null && ptr >= regions[i] && ptr <= regions[i + 1])
                {
                    region = i / 2;
                    offset = ptr - regions[i];
                    break;
                }
            w.Write(region);
            w.Write(offset);
        }
        return s.ToArray();
    }

    void RestoreTapeState(byte[] data)
    {
        BinaryReader r = new(new MemoryStream(data));
        string name = r.ReadString();
        byte[] image = ReadBytes(r);
        if (image == null)
            return;
        InsertTape(image, name);
        tTape* t = Tape;
        RestoreScalars(r, t);
        byte*[] regions = TapeRegions(t);
        foreach (int off in TapeCursorOffsets)
        {
            int region = r.ReadInt32();
            long offset = r.ReadInt64();
            byte** field = (byte**)((byte*)t + off);
            if (region >= 0 && regions[region * 2] != null && regions[region * 2] + offset <= regions[region * 2 + 1])
                *field = regions[region * 2] + offset;
            else if (region < 0)
                *field = null;
        }
        t->pbMessagesStart = t->pbMessagesEnd = null;
    }

    // ------------------------------------------------------------------ playing
    byte[] _snr2Play;
    int _snr2Pos;
    long _snr2NextFrame;

    public bool IsPlayingSnr2 => _snr2Play != null;

    /// <summary>
    /// Puts the state of the session in this machine (created with <see cref="Snr2File.Settings"/>, two frames run)
    /// and starts playing it.
    /// </summary>
    public void StartSnr2Playback(Snr2File f)
    {
        StopSnrPlayback();
        StopSnr2Playback();
        LoadSnr2State(f);
        _snr2Play = f.Chunks["EVNT"];
        _snr2Pos = 0;
        _snrPlayedFrames = 0;
        _snr2NextFrameBase = 0;
        ReadNextSnr2Frame();
        ApplySnr2Events();          // events of the very start
    }

    /// <summary>The state of a session (machine, RAM, chips, disks, tape) put in this machine, without its events.</summary>
    void LoadSnr2State(Snr2File f)
    {
        _snrApplying = true;
        try
        {
            LoadSnapshot(f.Chunks["SNAP"]);
            tNativeCPC* n = NativeCPC;
            if (f.Chunks.TryGetValue("XRAM", out byte[] ram) && ram.Length == n->ram_size * 1024)
                Marshal.Copy(ram, 0, (nint)n->pbRAM, ram.Length);
            for (int d = 0; d < 2; d++)
            {
                DiskDrive drive = (DiskDrive)d;
                if (IsDiskInserted(drive))
                    EjectDisk(drive);
                if (!f.Chunks.TryGetValue(d == 0 ? "DSKA" : "DSKB", out byte[] disk))
                    continue;
                BinaryReader r = new(new MemoryStream(disk));
                string name = r.ReadString();
                bool wp = r.ReadBoolean();
                InsertDisk(drive, ReadBytes(r), name, wp);
            }
            EjectTape();
            if (f.Chunks.TryGetValue("TAPE", out byte[] tape))
                RestoreTapeState(tape);
            if (f.Chunks.TryGetValue("STAT", out byte[] state))
                RestoreEngineState(state);
            SetMouseDevice(f.Chunks.TryGetValue("MOUS", out byte[] mouse) ? (CpcMouseDevice)mouse[0] : CpcMouseDevice.None);
            SetCheatMode(CheatMode.None);
            if (f.Chunks.TryGetValue("KEYS", out byte[] keys))
                for (int i = 0; i < 10; i++)
                    n->keyboard_matrix[i] = keys[i];
        }
        finally
        {
            _snrApplying = false;
        }
    }

    void ReadNextSnr2Frame()
    {
        ulong delta = 0;
        int shift = 0;
        while (_snr2Pos < _snr2Play.Length)
        {
            byte b = _snr2Play[_snr2Pos++];
            delta |= (ulong)(b & 0x7F) << shift;
            shift += 7;
            if ((b & 0x80) == 0)
                break;
        }
        _snr2NextFrame = _snr2NextFrameBase + (long)delta;      // frame of the event: the previous one + delta
        _snr2NextFrameBase = _snr2NextFrame;
    }

    long _snr2NextFrameBase;

    /// <summary>Applies the events of the current frame boundary.</summary>
    void ApplySnr2Events()
    {
        _snrApplying = true;
        try
        {
            while (_snr2Play != null && _snr2Pos < _snr2Play.Length && _snr2NextFrame == _snrPlayedFrames)
            {
                BinaryReader r = new(new MemoryStream(_snr2Play, _snr2Pos + 1, _snr2Play.Length - _snr2Pos - 1));
                Ev type = (Ev)_snr2Play[_snr2Pos];
                if (type == Ev.End)
                {
                    StopSnr2Playback();
                    SnrPlaybackEnded?.Invoke();
                    return;
                }
                ApplySnr2Event(type, r);
                _snr2Pos += 1 + (int)r.BaseStream.Position;
                ReadNextSnr2Frame();
            }
        }
        finally
        {
            _snrApplying = false;
        }
    }

    void ApplySnr2Event(Ev type, BinaryReader r)
    {
        tNativeCPC* n = NativeCPC;
        switch (type)
        {
            case Ev.Keys:
                for (int i = 0; i < 10; i++)
                    n->keyboard_matrix[i] = r.ReadByte();
                break;
            case Ev.DiskInsert:
                {
                    DiskDrive d = (DiskDrive)r.ReadByte();
                    string name = r.ReadString();
                    bool wp = r.ReadBoolean();
                    InsertDisk(d, ReadBytes(r), name, wp);
                    break;
                }
            case Ev.DiskEject:
                EjectDisk((DiskDrive)r.ReadByte());
                break;
            case Ev.DiskProtect:
                SetDiskWriteProtected((DiskDrive)r.ReadByte(), r.ReadBoolean());
                break;
            case Ev.TapeInsert:
                {
                    string name = r.ReadString();
                    InsertTape(ReadBytes(r), name);
                    break;
                }
            case Ev.TapeEject:
                EjectTape();
                break;
            case Ev.TapeRecord:
                StartTapeRecording(r.ReadString());
                break;
            case Ev.TapeWindEnd:
                WindTapeToEnd();
                break;
            case Ev.TapeRecordAt:
                {
                    string name = r.ReadString();
                    long pos = r.ReadInt64();
                    StartTapeRecordingAt(ReadBytes(r), pos, name);
                    break;
                }
            case Ev.TapePlay:
                PlayTape();
                break;
            case Ev.TapeStop:
                StopTape();
                break;
            case Ev.TapeRewind:
                RewindTape();
                break;
            case Ev.Reset:
                Reset();
                break;
            case Ev.Mf2Stop:
                StopMultiface2();
                break;
            case Ev.RunDisk:
                RunDiskCore();
                break;
            case Ev.MouseDevice:
                SetMouseDevice((CpcMouseDevice)r.ReadByte());
                break;
            case Ev.MouseMove:
                MouseMove(r.ReadDouble(), r.ReadDouble());
                break;
            case Ev.MouseButton:
                {
                    CpcMouseButton b = (CpcMouseButton)r.ReadByte();
                    bool p = r.ReadBoolean();
                    MouseButtonChanged(b, p, r.ReadDouble(), r.ReadDouble());
                    break;
                }
            case Ev.MouseLeave:
                MouseLeave();
                break;
            case Ev.Poke:
                PokeZ80(r.ReadUInt16(), r.ReadByte());
                break;
            case Ev.Register:
                SetRegister(r.ReadString(), r.ReadUInt16());
                break;
            case Ev.Ink:
                SetInk(r.ReadByte(), r.ReadByte());
                break;
            case Ev.CrtcAdjust:
                AdjustCrtcRegister(r.ReadByte(), r.ReadInt32());
                break;
            case Ev.AsicColour:
                SetAsicColour(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                break;
            case Ev.AsicWrite:
                WriteAsic(r.ReadUInt16(), r.ReadByte());
                break;
            case Ev.DiskSector:
                {
                    DiskDrive d = (DiskDrive)r.ReadByte();
                    int t = r.ReadByte(), sd = r.ReadByte(), i = r.ReadByte();
                    WriteDiskSector(d, t, sd, i, r.ReadBytes(r.ReadInt32()));
                    break;
                }
            case Ev.DiskByte:
                {
                    DiskDrive d = (DiskDrive)r.ReadByte();
                    int t = r.ReadByte(), sd = r.ReadByte(), i = r.ReadByte();
                    WriteDiskSectorByte(d, t, sd, i, r.ReadInt32(), r.ReadByte());
                    break;
                }
            default:
                throw new InvalidDataException(Lang.F("Snr2.UnknownEventSNR2Session", (int)type));
        }
    }

    /// <summary>End of each frame.</summary>
    void TickSnr2()
    {
        if (_snr2W != null)
        {
            _snrFrames++;
            return;
        }
        if (_snr2Play == null)
            return;
        _snrPlayedFrames++;
        ApplySnr2Events();
    }

    public void StopSnr2Playback()
    {
        if (_snr2Play == null)
            return;
        _snr2Play = null;
        for (int i = 0; i < 10; i++)
            NativeCPC->keyboard_matrix[i] = 0xFF;
    }

    /// <summary>A session is played (the keyboard, the joysticks and the mouse of the PC are not taken).</summary>
    bool InputLocked => (_snrPlay != null || _snr2Play != null) && !_snrApplying;

    // ------------------------------------------------------------------ recording of the actions
    // Called at the start of the public methods that change the machine. They return true when the action must not
    // be done now: during a network game, it goes to the two machines, at the same frame (CpcMachine.Net.cs).
    bool RecDisk(Ev type, DiskDrive d, Action<BinaryWriter> more = null) =>
        Act(type, w =>
        {
            w.Write((byte)d);
            more?.Invoke(w);
        });

    bool RecInsertDisk(DiskDrive d, byte[] image, string name, bool wp) =>
        RecDisk(Ev.DiskInsert, d, w =>
        {
            w.Write(name ?? "");
            w.Write(wp);
            WriteBytes(w, image);
        });

    bool RecInsertTape(byte[] image, string name) => Act(Ev.TapeInsert, w =>
    {
        w.Write(name ?? "");
        WriteBytes(w, image);
    });

    bool RecSimple(Ev type) => Act(type);

    bool RecMouseMove(double x, double y) => Act(Ev.MouseMove, w =>
    {
        w.Write(x);
        w.Write(y);
    });

    bool RecMouseButton(CpcMouseButton b, bool pressed, double x, double y) =>
        Act(Ev.MouseButton, w =>
        {
            w.Write((byte)b);
            w.Write(pressed);
            w.Write(x);
            w.Write(y);
        });

    bool RecMouseDevice(CpcMouseDevice d) => Act(Ev.MouseDevice, w => w.Write((byte)d));
    bool RecPoke(ushort a, byte v) => Act(Ev.Poke, w =>
    {
        w.Write(a);
        w.Write(v);
    });
    bool RecRegister(string name, ushort v) => Act(Ev.Register, w =>
    {
        w.Write(name);
        w.Write(v);
    });
    bool RecInk(int pen, int hw) => Act(Ev.Ink, w =>
    {
        w.Write((byte)pen);
        w.Write((byte)hw);
    });
    bool RecCrtc(int reg, int delta) => Act(Ev.CrtcAdjust, w =>
    {
        w.Write((byte)reg);
        w.Write(delta);
    });
    bool RecAsicColour(int i, int r, int g, int b) => Act(Ev.AsicColour, w =>
    {
        w.Write((byte)i);
        w.Write((byte)r);
        w.Write((byte)g);
        w.Write((byte)b);
    });
    bool RecAsicWrite(ushort a, byte v) => Act(Ev.AsicWrite, w =>
    {
        w.Write(a);
        w.Write(v);
    });
    bool RecTapeRecord(string name) => Act(Ev.TapeRecord, w => w.Write(name));
    bool RecTapeRecordAt(byte[] samples, long pos, string name) => Act(Ev.TapeRecordAt, w =>
    {
        w.Write(name);
        w.Write(pos);
        WriteBytes(w, samples);
    });
    bool RecDiskSector(DiskDrive d, int t, int sd, int i, byte[] data) =>
        Act(Ev.DiskSector, w =>
        {
            w.Write((byte)d);
            w.Write((byte)t);
            w.Write((byte)sd);
            w.Write((byte)i);
            w.Write(data.Length);
            w.Write(data);
        });
    bool RecDiskByte(DiskDrive d, int t, int sd, int i, int offset, byte v) =>
        Act(Ev.DiskByte, w =>
        {
            w.Write((byte)d);
            w.Write((byte)t);
            w.Write((byte)sd);
            w.Write((byte)i);
            w.Write(offset);
            w.Write(v);
        });

    // ------------------------------------------------------------------ public methods (recorded)
    T Guarded<T>(Func<T> body)
    {
        _recGuard++;
        try
        {
            return body();
        }
        finally
        {
            _recGuard--;
        }
    }
    void Guarded(Action body)
    {
        _recGuard++;
        try
        {
            body();
        }
        finally
        {
            _recGuard--;
        }
    }

    public void InsertDisk(DiskDrive d, byte[] image, string name, bool writeProtected = false)
    {
        if (RecInsertDisk(d, image, name, writeProtected))
            return;
        Guarded(() => InsertDiskCore(d, image, name, writeProtected));
    }
    public void EjectDisk(DiskDrive d)
    {
        if (RecDisk(Ev.DiskEject, d))
            return;
        Guarded(() => EjectDiskCore(d));
    }
    public void SetDiskWriteProtected(DiskDrive d, bool value)
    {
        if (RecDisk(Ev.DiskProtect, d, w => w.Write(value)))
            return;
        Guarded(() => SetDiskWriteProtectedCore(d, value));
    }
    public void InsertTape(byte[] image, string name)
    {
        if (RecInsertTape(image, name))
            return;
        Guarded(() => InsertTapeCore(image, name));
    }
    public void EjectTape()
    {
        if (RecSimple(Ev.TapeEject))
            return;
        Guarded(EjectTapeCore);
    }
    public void RewindTape()
    {
        if (RecSimple(Ev.TapeRewind))
            return;
        Guarded(RewindTapeCore);
    }
    public void PlayTape()
    {
        if (RecSimple(Ev.TapePlay))
            return;
        Guarded(PlayTapeCore);
    }
    public void StopTape()
    {
        if (RecSimple(Ev.TapeStop))
            return;
        Guarded(StopTapeCore);
    }
    public uint Reset() => RecSimple(Ev.Reset) ? 0 : Guarded(ResetCore);
    public void StopMultiface2()
    {
        if (RecSimple(Ev.Mf2Stop))
            return;
        Guarded(StopMultiface2Core);
    }
    public void SetMouseDevice(CpcMouseDevice device)
    {
        if (InputLocked || RecMouseDevice(device))
            return;
        Guarded(() => SetMouseDeviceCore(device));
    }
    public void MouseMove(double x, double y)
    {
        if (InputLocked || RecMouseMove(x, y))
            return;
        Guarded(() => MouseMoveCore(x, y));
    }
    public void MouseLeave()
    {
        if (InputLocked || RecSimple(Ev.MouseLeave))
            return;
        Guarded(MouseLeaveCore);
    }
    public void MouseButtonChanged(CpcMouseButton button, bool pressed, double x, double y)
    {
        if (InputLocked || RecMouseButton(button, pressed, x, y))
            return;
        Guarded(() => MouseButtonChangedCore(button, pressed, x, y));
    }
    public void PokeZ80(ushort address, byte value)
    {
        if (RecPoke(address, value))
            return;
        Guarded(() => PokeZ80Core(address, value));
    }
    public bool SetRegister(string name, ushort value) => !RecRegister(name, value) && Guarded(() => SetRegisterCore(name, value));
    public uint AdjustCrtcRegister(int register, int delta) => RecCrtc(register, delta) ? 0 : Guarded(() => AdjustCrtcRegisterCore(register, delta));
    public void SetInk(int pen, int hardwareColor)
    {
        if (RecInk(pen, hardwareColor))
            return;
        Guarded(() => SetInkCore(pen, hardwareColor));
    }
    public void SetAsicColour(int index, int r, int g, int b)
    {
        if (RecAsicColour(index, r, g, b))
            return;
        Guarded(() => SetAsicColourCore(index, r, g, b));
    }
    public void WriteAsic(ushort address, byte value)
    {
        if (RecAsicWrite(address, value))
            return;
        Guarded(() => WriteAsicCore(address, value));
    }
}
