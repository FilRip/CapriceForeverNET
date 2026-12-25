// Rewind ("retour arrière"): after each frame, the state of the machine is kept (RAM, Z80, chips, disk controller,
// tape...), as the difference (XOR) from the state of the frame before; the differences go back and forth: from the
// state of a frame and the difference, the state of the frame before or after it is found again. Only what changed
// is stored (some Kb per frame), for the number of seconds chosen (machine settings).
//
// The state is copied as it is in memory, pointers included: it is put back into the same machine, whose buffers
// do not move. What changes them (a disk or a tape inserted or ejected, Le Hacker) forgets the states kept.
// The settings of the host (volume, screen, speed, keys pressed, debugger) are not part of the state.
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    // a block of memory of the machine kept in the state; Keep: parts of it that are not put back (settings of the host)
    readonly record struct RewindRegion(nint Ptr, int Size, (int Offset, int Length)[] Keep);

    RewindRegion[] _rwRegions;
    int _rwSize;
    byte[] _rwCur, _rwTmp;          // state at the position _rwPos; buffer of the next one
    // differences: _rwDeltas[i] goes from the state i to i+1 (and back); circular list
    byte[][] _rwDeltas = [];
    int _rwFirst, _rwCount;         // first difference, number of differences (states = _rwCount + 1)
    int _rwPos;                     // position of _rwCur: 0 (oldest) .. _rwCount (newest)
    long _rwBytes;                  // size of the differences
    bool _rwRendering;

    /// <summary>Seconds kept (0: no rewind). The states kept are forgotten when it changes.</summary>
    public int RewindSeconds
    {
        get => _rewindSeconds;
        set
        {
            value = Math.Clamp(value, 0, 3600);
            if (value != _rewindSeconds)
            {
                _rewindSeconds = value;
                RewindClear();
            }
        }
    }
    int _rewindSeconds;

    /// <summary>At most this memory for the differences (the oldest go first).</summary>
    public long RewindMaxBytes { get; set; } = 1024L * 1024 * 1024;

    int RewindCapacity => _rewindSeconds * 50;

    /// <summary>Number of frames kept before the position (that can be gone back).</summary>
    public int RewindFramesBack => _rwCur == null ? 0 : _rwPos;
    /// <summary>Number of frames kept after the position (gone back: that can be gone forward again).</summary>
    public int RewindFramesForward => _rwCur == null ? 0 : _rwCount - _rwPos;
    /// <summary>Memory used by the states kept.</summary>
    public long RewindMemory => _rwBytes + (_rwCur?.Length ?? 0) * 2L;

    /// <summary>Forgets the states kept.</summary>
    public void RewindClear()
    {
        _rwCur = null;
        _rwTmp = null;
        _rwDeltas = [];
        _rwFirst = _rwCount = _rwPos = 0;
        _rwBytes = 0;
    }

    /// <summary>After a frame: its state is kept (not while gone back: RewindResume first).</summary>
    public void RewindCapture()
    {
        if (_rewindSeconds <= 0 || NativeCPC == null)
            return;
        if (_rwRegions == null)
            BuildRewindRegions();
        // the machine went on from a frame gone back: what was after it is forgotten
        if (_rwCur != null && _rwPos != _rwCount)
            DropForward();
        if (_rwCur == null || _rwCur.Length != _rwSize)
        {
            RewindClear();
            _rwCur = new byte[_rwSize];
            _rwTmp = new byte[_rwSize];
            ReadState(_rwCur);
            return;
        }
        ReadState(_rwTmp);
        byte[] delta = MakeDelta(_rwCur, _rwTmp);
        (_rwCur, _rwTmp) = (_rwTmp, _rwCur);
        // circular list
        int cap = RewindCapacity;
        if (_rwDeltas.Length != cap)
        {
            byte[][] list = new byte[cap][];
            int keep = Math.Min(_rwCount, cap);
            for (int i = 0; i < keep; i++)
                list[i] = _rwDeltas[(_rwFirst + _rwCount - keep + i) % _rwDeltas.Length];
            for (int i = 0; i < _rwCount - keep; i++)
                _rwBytes -= _rwDeltas[(_rwFirst + i) % _rwDeltas.Length].Length;
            _rwDeltas = list;
            _rwFirst = 0;
            _rwCount = _rwPos = keep;
        }
        while (_rwCount >= cap || (_rwCount > 0 && _rwBytes + delta.Length > RewindMaxBytes))
        {
            _rwBytes -= _rwDeltas[_rwFirst].Length;
            _rwDeltas[_rwFirst] = null;
            _rwFirst = (_rwFirst + 1) % cap;
            _rwCount--;
        }
        _rwDeltas[(_rwFirst + _rwCount) % cap] = delta;
        _rwCount++;
        _rwBytes += delta.Length;
        _rwPos = _rwCount;
    }

    /// <summary>
    /// Goes back (negative) or forward in the states kept, by at most <paramref name="frames"/>; the machine is
    /// put in the state found, its image drawn again (its sound not played). Returns the number of frames moved.
    /// </summary>
    public int RewindMove(int frames)
    {
        if (_rwCur == null || frames == 0)
            return 0;
        int moved = 0;
        while (frames < 0 && _rwPos > 0)
        {
            ApplyDelta(_rwCur, Delta(_rwPos - 1));
            _rwPos--;
            frames++;
            moved--;
        }
        while (frames > 0 && _rwPos < _rwCount)
        {
            ApplyDelta(_rwCur, Delta(_rwPos));
            _rwPos++;
            frames--;
            moved++;
        }
        if (moved != 0)
            RenderRewindPosition();
        return moved;
    }

    /// <summary>
    /// The machine goes on from the state of the position (gone back): the states after it are forgotten (done by
    /// itself at the next frame kept, too).
    /// </summary>
    public void RewindResume()
    {
        if (_rwCur == null)
            return;
        WriteState(_rwCur);
        DropForward();
    }

    /// <summary>
    /// The debugger ("<<", ">>"): one state kept back (-1) or forward (1). Back: when the machine ran since the
    /// state of the position (stopped in the middle of a frame, steps), to that state first, then to the frame
    /// before. The image of the state drawn again; the execution history forgotten (it was after the state).
    /// Returns true when the machine moved.
    /// </summary>
    public bool RewindStep(int direction)
    {
        if (!RewindCanStep(direction))
            return false;
        if (direction < 0 && MovedSincePosition())
            RenderRewindPosition();
        else if (RewindMove(direction < 0 ? -1 : 1) == 0)
            return false;
        ClearHistory();
        return true;
    }

    /// <summary>One state kept back (-1) or forward (1) exists (RewindStep).</summary>
    public bool RewindCanStep(int direction)
    {
        if (_rwCur == null || NativeCPC == null)
            return false;
        if (direction > 0)
            return _rwPos < _rwCount;
        return _rwPos > 0 || MovedSincePosition();
    }

    /// <summary>The machine is no longer in the state of the position: it ran since it was kept or put back.</summary>
    bool MovedSincePosition()
    {
        ReadState(_rwTmp);
        int at = 0;
        foreach (RewindRegion r in _rwRegions)
        {
            // the parts kept from the host (settings, debugger) are not compared: they are never put back
            int from = 0;
            foreach ((int offset, int length) in r.Keep)
            {
                if (offset > from && !SameState(at + from, offset - from))
                    return true;
                from = Math.Max(from, offset + length);
            }
            if (from < r.Size && !SameState(at + from, r.Size - from))
                return true;
            at += r.Size;
        }
        return false;
    }

    bool SameState(int at, int length) => _rwCur.AsSpan(at, length).SequenceEqual(_rwTmp.AsSpan(at, length));

    void DropForward()
    {
        int cap = _rwDeltas.Length;
        for (int i = _rwPos; i < _rwCount; i++)
        {
            int at = (_rwFirst + i) % cap;
            _rwBytes -= _rwDeltas[at].Length;
            _rwDeltas[at] = null;
        }
        _rwCount = _rwPos;
    }

    /// <summary>The image of the position drawn again (clean, after the bands of interference).</summary>
    public void RewindRedraw()
    {
        if (_rwCur != null)
            RenderRewindPosition();
    }

    byte[] Delta(int index) => _rwDeltas[(_rwFirst + index) % _rwDeltas.Length];

    /// <summary>
    /// The image of the position: the state before it, one frame run (silent, nothing kept), then the exact state
    /// of the position again.
    /// </summary>
    void RenderRewindPosition()
    {
        if (_rwPos > 0)
        {
            byte[] d = Delta(_rwPos - 1);
            ApplyDelta(_rwCur, d);
            WriteState(_rwCur);
            AudioHandler audio = AudioOutput;
            AudioOutput = null;
            _rwRendering = true;
            try
            {
                RunFrame();
            }
            finally
            {
                _rwRendering = false;
                AudioOutput = audio;
                NativeCPC->PSG->FilledBufferSize = 0;
            }
            ApplyDelta(_rwCur, d);
        }
        WriteState(_rwCur);
    }

    // ------------------------------------------------------------------ the state: blocks of memory
    void BuildRewindRegions()
    {
        tNativeCPC* n = NativeCPC;
        List<RewindRegion> list =
        [
            new((nint)n->pbRAM, (int)n->ram_size * 1024, Array.Empty<(int, int)>()),
            new((nint)n, sizeof(tNativeCPC), Fields<tNativeCPC>(
                "paused", "turbo_mode", "wait_for_next_frame", "step_by_step", "SoundVolume", "ScreenType", "ScreenIntensity",
                "NightModeActive", "ShowBrightSYNC", "Mode2AntiAliasing", "SpeakerStereo", "Speaker16Bits", "SpeakerFreq",
                "PlayCityStereo", "PlayCity16Bits", "PlayCityFreq", "PlayCityInvert", "Breakpoints", "LastBreakpointPC",
                "nb_breakpoints", "text_capture", "fdc_event_capture", "printer_event_capture", "albireo_event_capture",
                "asic_event_capture", "keyboard_matrix", "active_colours", "SpeakerSynthetizerPtr", "PlayCitySynthetizerPtr",
                "SpeakerSynthetizerStereo16Ptr", "SpeakerSynthetizerMono16Ptr", "PlayCitySynthetizerStereo16Ptr",
                "PlayCitySynthetizerStereo16InvertPtr", "PlayCitySynthetizerMono16Ptr", "amx_mouse_last_pos_X",
                "amx_mouse_last_pos_Y", "symbiface_mouse_last_pos_X", "symbiface_mouse_last_pos_Y",
                "multiplay_mouse_last_pos_X", "multiplay_mouse_last_pos_Y")),
            new((nint)n->Z80, sizeof(tZ80), Array.Empty<(int, int)>()),
            new((nint)n->CRTC, sizeof(tCRTC), Array.Empty<(int, int)>()),
            new((nint)n->GateArray, sizeof(tGateArray), Array.Empty<(int, int)>()),
            new((nint)n->PPI, sizeof(tPPI), Array.Empty<(int, int)>()),
            new((nint)n->PSG, sizeof(tPSG), Fields<tPSG>(
                "Level_PP", "Level_AR", "Level_AL", "Level_BR", "Level_BL", "Level_CR", "Level_CL", "Level_PLAYCITY",
                "pbSndBuffer", "pbSndBufferEnd", "snd_bufferptr", "FilledBufferSize", "SndBufferSize", "buffer_full",
                "snd_volume", "snd_enabled", "signal_Left_Chan_Ready", "signal_Right_Chan_Ready")),
        ];
        if (n->VDU != null)
            list.Add(new((nint)n->VDU, sizeof(tVDU), Array.Empty<(int, int)>()));
        if (n->FDC != null)
        {
            list.Add(new((nint)n->FDC, sizeof(tFDC), Array.Empty<(int, int)>()));
            // the drives: their head (track, side, motor...), not their tracks
            int head = (int)Marshal.OffsetOf<tDrive>(nameof(tDrive.track_0));
            if (n->FDC->DriveA != null)
                list.Add(new((nint)n->FDC->DriveA, head, Array.Empty<(int, int)>()));
            if (n->FDC->DriveB != null)
                list.Add(new((nint)n->FDC->DriveB, head, Array.Empty<(int, int)>()));
        }
        if (n->Tape != null)
            list.Add(new((nint)n->Tape, sizeof(tTape), Array.Empty<(int, int)>()));
        if (IsPlus && n->ASIC != null)
        {
            list.Add(new((nint)n->ASIC, sizeof(tASIC), Array.Empty<(int, int)>()));
            list.Add(new((nint)n->ASIC->RegisterPage, 16384, Array.Empty<(int, int)>()));
            list.Add(new((nint)n->ASIC->sprites, 4096, Array.Empty<(int, int)>()));
        }
        _rwRegions = [.. list];
        _rwSize = 0;
        foreach (RewindRegion r in _rwRegions)
            _rwSize += r.Size;
    }

    // the structures of the engine are blittable (primitive fields, fixed buffers, pointers): their sizes need no
    // marshalling code (NativeAOT: the libretro core, iOS)
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050", Justification = "blittable structures of the engine")]
    // Marshal.OffsetOf<T>: the type known when compiling, NativeAOT makes the data it needs (not with OffsetOf(Type))
    static (int, int)[] Fields<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields)] T>(
        params string[] names) where T : struct
    {
        Type t = typeof(T);
        List<(int, int)> list = [];
        foreach (string name in names)
        {
            FieldInfo f = t.GetField(name);
            if (f == null)
                continue;
            int offset = (int)Marshal.OffsetOf<T>(name);
            Type type = f.FieldType;
            int size = type.IsPointer || type.IsFunctionPointer ? IntPtr.Size
                : f.GetCustomAttributes(typeof(System.Runtime.CompilerServices.FixedBufferAttribute), false) is { Length: > 0 } fb
                    ? ((System.Runtime.CompilerServices.FixedBufferAttribute)fb[0]).Length * SizeOf(((System.Runtime.CompilerServices.FixedBufferAttribute)fb[0]).ElementType)
                    : SizeOf(type.IsEnum ? Enum.GetUnderlyingType(type) : type);
            list.Add((offset, size));
        }
        list.Sort();
        return [.. list];
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050", Justification = "blittable structures of the engine")]
    static int SizeOf(Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.Byte or TypeCode.SByte or TypeCode.Boolean => 1,
        TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Char => 2,
        TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Single => 4,
        TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Double => 8,
        _ => type == typeof(IntPtr) || type == typeof(UIntPtr) ? IntPtr.Size : Marshal.SizeOf(type),
    };

    void ReadState(byte[] dst)
    {
        int at = 0;
        foreach (RewindRegion r in _rwRegions)
        {
            new ReadOnlySpan<byte>((void*)r.Ptr, r.Size).CopyTo(dst.AsSpan(at, r.Size));
            at += r.Size;
        }
    }

    void WriteState(byte[] src)
    {
        int at = 0;
        foreach (RewindRegion r in _rwRegions)
        {
            Span<byte> target = new((void*)r.Ptr, r.Size);
            int from = 0;
            foreach ((int offset, int length) in r.Keep)
            {
                if (offset > from)
                    src.AsSpan(at + from, offset - from).CopyTo(target[from..]);
                from = Math.Max(from, offset + length);
            }
            if (from < r.Size)
                src.AsSpan(at + from, r.Size - from).CopyTo(target[from..]);
            at += r.Size;
        }
    }

    // ------------------------------------------------------------------ differences
    // A difference: runs of (bytes equal: varint) (bytes different: varint) (these bytes XOR); XOR goes both ways.
    byte[] _rwOut = new byte[65536];

    byte[] MakeDelta(byte[] a, byte[] b)
    {
        int n = a.Length, o = 0, i = 0, last = 0;
        int vec = Vector<byte>.Count;
        while (i < n)
        {
            // equal bytes (by vectors when possible)
            while (i + vec <= n && new Vector<byte>(a, i) == new Vector<byte>(b, i))
                i += vec;
            while (i < n && a[i] == b[i])
                i++;
            if (i >= n)
                break;
            int start = i;
            // different bytes; up to 8 equal bytes inside are taken too (shorter than a new run)
            int lastDiff = i;
            while (i < n && i - lastDiff <= 8)
            {
                if (a[i] != b[i])
                    lastDiff = i;
                i++;
            }
            int end = lastDiff + 1;
            int len = end - start;
            Ensure(o + 10 + len);
            o = WriteVarint(_rwOut, o, start - last);
            o = WriteVarint(_rwOut, o, len);
            for (int k = 0; k < len; k++)
                _rwOut[o + k] = (byte)(a[start + k] ^ b[start + k]);
            o += len;
            last = end;
            i = end;
        }
        return _rwOut.AsSpan(0, o).ToArray();
    }

    void Ensure(int size)
    {
        if (size > _rwOut.Length)
            Array.Resize(ref _rwOut, Math.Max(size, _rwOut.Length * 2));
    }

    static int WriteVarint(byte[] buf, int o, int v)
    {
        while (v >= 0x80)
        {
            buf[o++] = (byte)(v | 0x80);
            v >>= 7;
        }
        buf[o++] = (byte)v;
        return o;
    }

    static int ReadVarint(byte[] buf, ref int o)
    {
        int v = 0, shift = 0;
        byte b;
        do
        {
            b = buf[o++];
            v |= (b & 0x7F) << shift;
            shift += 7;
        } while ((b & 0x80) != 0);
        return v;
    }

    static void ApplyDelta(byte[] state, byte[] delta)
    {
        int o = 0, at = 0;
        while (o < delta.Length)
        {
            at += ReadVarint(delta, ref o);
            int len = ReadVarint(delta, ref o);
            Span<byte> s = state.AsSpan(at, len);
            Span<byte> d = delta.AsSpan(o, len);
            int k = 0;
            int vec = Vector<byte>.Count;
            for (; k + vec <= len; k += vec)
                (new Vector<byte>(s[k..]) ^ new Vector<byte>(d[k..])).CopyTo(s[k..]);
            for (; k < len; k++)
                s[k] ^= d[k];
            o += len;
            at += len;
        }
    }
}
