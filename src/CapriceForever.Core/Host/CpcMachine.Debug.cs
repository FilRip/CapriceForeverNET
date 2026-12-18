// CapriceForever.Core - Debugger support: memory as seen by the Z80, registers, disassembly (z80dasm of the
// original), breakpoints (tBreakpoint of the engine) and step by step (step_by_step / EC_END_INSTRUCTION).
// To be called on the emulation thread.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace CapriceForever.Core.Host;

public enum BreakpointKind { Execute, Read, Write }

/// <summary>Breakpoint of the debugger. For the ROM areas it is tied to the ROM mapped when it was created.</summary>
public sealed record DebugBreakpoint(BreakpointKind Kind, ushort Address, bool LowerRom, bool UpperRom, int UpperRomIndex)
{
    public string Description => Kind switch
    {
        BreakpointKind.Execute => Lang.F("Debug.Execution", Address),
        BreakpointKind.Read => Lang.F("Debug.Read", Address),
        _ => Lang.F("Debug.Write", Address),
    } + (LowerRom && Address < 0x4000 ? Lang.T("Debug.LowerROM") : UpperRom && Address >= 0xC000 ? $" (ROM {UpperRomIndex})" : "");
}

/// <summary>Z80 registers (copy).</summary>
public struct Z80State
{
    public ushort AF, BC, DE, HL, IX, IY, SP, PC, AF2, BC2, DE2, HL2;
    public byte I, R, IM;
    public bool IFF1, IFF2, Halt;
}

public sealed unsafe partial class CpcMachine
{
    // ------------------------------------------------------------------ memory
    /// <summary>Byte read by the Z80 at this address (current ROM/RAM mapping, no side effect).</summary>
    public byte PeekZ80(ushort address)
    {
        byte* bank = (&NativeCPC->membank_read_0)[address >> 14];
        return bank == null ? (byte)0xFF : bank[address & 0x3FFF];
    }

    /// <summary>
    /// Byte of the memory shown by the debugger: block 0 is what the Z80 reads (<see cref="PeekZ80"/>), block n the
    /// RAM from n × 64 KB (6128, extensions; &amp;FF beyond the RAM).
    /// </summary>
    public byte PeekBlock(int block, ushort address)
    {
        if (block <= 0) return PeekZ80(address);
        long a = (long)block * 0x10000 + address;
        return a < (long)NativeCPC->ram_size * 1024 ? NativeCPC->pbRAM[a] : (byte)0xFF;
    }

    /// <summary>Writes in the memory shown by the debugger (block 0: where the Z80 would write, as <see cref="PokeZ80"/>).</summary>
    public void PokeBlock(int block, ushort address, byte value)
    {
        if (block <= 0) { PokeZ80(address, value); return; }
        long a = (long)block * 0x10000 + address;
        if (a < (long)NativeCPC->ram_size * 1024) NativeCPC->pbRAM[a] = value;
    }

    /// <summary>Writes a byte where the Z80 would write it (RAM under the ROMs).</summary>
    void PokeZ80Core(ushort address, byte value)
    {
        byte* bank = (&NativeCPC->membank_write_0)[address >> 14];
        if (bank != null) bank[address & 0x3FFF] = value;
    }

    /// <summary>Description of the memory mapped at an address (RAM, lower ROM, upper ROM n).</summary>
    public string MappingAt(ushort address)
    {
        tGateArray* ga = NativeCPC->GateArray;
        if (address < 0x4000 && (ga->ROM_config & 0x04) == 0) return Lang.T("Hardware.LowerROM");
        if (address >= 0xC000 && (ga->ROM_config & 0x08) == 0) return $"ROM {ga->upper_ROM}";
        return "RAM";
    }

    // ------------------------------------------------------------------ registers
    public Z80State GetZ80State()
    {
        tZ80Regs* r = &NativeCPC->Z80->Regs;
        return new Z80State
        {
            AF = r->AF.UShort.l, BC = r->BC.UShort.l, DE = r->DE.UShort.l, HL = r->HL.UShort.l,
            IX = r->IX.UShort.l, IY = r->IY.UShort.l, SP = r->SP.UShort.l, PC = r->PC.UShort.l,
            AF2 = r->AFx.UShort.l, BC2 = r->BCx.UShort.l, DE2 = r->DEx.UShort.l, HL2 = r->HLx.UShort.l,
            I = r->I, R = (byte)((r->R & 0x7F) | (r->Rb7 & 0x80)), IM = r->IM,
            IFF1 = r->IFF1 != 0, IFF2 = r->IFF2 != 0, Halt = r->HALT != 0,
        };
    }

    /// <summary>Changes a 16 bits register by name (AF, BC, DE, HL, IX, IY, SP, PC, AF', BC', DE', HL').</summary>
    bool SetRegisterCore(string name, ushort value)
    {
        tZ80Regs* r = &NativeCPC->Z80->Regs;
        tLittleEndianRegister* reg = name.ToUpperInvariant() switch
        {
            "AF" => &r->AF, "BC" => &r->BC, "DE" => &r->DE, "HL" => &r->HL,
            "IX" => &r->IX, "IY" => &r->IY, "SP" => &r->SP, "PC" => &r->PC,
            "AF'" => &r->AFx, "BC'" => &r->BCx, "DE'" => &r->DEx, "HL'" => &r->HLx,
            _ => null,
        };
        if (reg == null) return false;
        reg->UShort.l = value;
        if (reg == &r->PC) NativeCPC->LastBreakpointPC = Native.BREAKPOINT_INACTIVE;
        return true;
    }

    // ------------------------------------------------------------------ disassembly
    /// <summary>Block of 64 KB disassembled (0: what the Z80 reads), for <see cref="DasmRead"/>.</summary>
    [ThreadStatic] static int t_dasmBlock;

    static byte DasmRead(tNativeCPC* cpc, uint address)
    {
        address &= 0xFFFF;
        if (t_dasmBlock > 0)
        {
            long a = (long)t_dasmBlock * 0x10000 + address;
            return a < (long)cpc->ram_size * 1024 ? cpc->pbRAM[a] : (byte)0xFF;
        }
        byte* bank = (&cpc->membank_read_0)[address >> 14];
        return bank == null ? (byte)0xFF : bank[address & 0x3FFF];
    }

    public readonly record struct DasmLine(ushort Address, int Length, string Bytes, string Text);

    /// <summary>Z80dasmDecodeInstruction of the original (mnemonics in lower case, numbers with "#").</summary>
    public DasmLine Disassemble(ushort address)
    {
        TZ80dasmParam p = default;
        p.NativeCPC = NativeCPC;
        p.ReadFunction = &DasmRead;
        p.StartAddress = 0;
        p.DummyZ80 = 1;
        uint next = Native.Z80dasmDecodeInstruction(address, &p);
        int length = (int)((next - address) & 0xFFFF);
        if (length <= 0 || length > 4) length = 1;
        return new DasmLine(address, length,
            Marshal.PtrToStringAnsi((nint)p.MachineCode)?.Trim() ?? "",
            Marshal.PtrToStringAnsi((nint)p.Instruction)?.Trim() ?? "");
    }

    /// <summary>Disassembles in a block of 64 KB of the RAM (0: what the Z80 reads).</summary>
    public List<DasmLine> Disassemble(ushort address, int count, int block)
    {
        t_dasmBlock = block;
        try { return Disassemble(address, count); }
        finally { t_dasmBlock = 0; }
    }

    public ushort DisassemblyStartBefore(ushort target, int lines, int block)
    {
        t_dasmBlock = block;
        try { return DisassemblyStartBefore(target, lines); }
        finally { t_dasmBlock = 0; }
    }

    public DasmLine DisassembleLine(ushort address, int block)
    {
        t_dasmBlock = block;
        try { return Disassemble(address); }
        finally { t_dasmBlock = 0; }
    }

    /// <summary>Disassembles <paramref name="count"/> instructions from an address.</summary>
    public List<DasmLine> Disassemble(ushort address, int count)
    {
        var lines = new List<DasmLine>(count);
        for (int i = 0; i < count; i++)
        {
            var line = Disassemble(address);
            lines.Add(line);
            address = (ushort)(address + line.Length);
        }
        return lines;
    }

    /// <summary>
    /// Start address of a disassembly that shows <paramref name="lines"/> instructions before <paramref name="target"/>
    /// (Z80 code has no fixed length: tries the start points that fall exactly on the target).
    /// </summary>
    public ushort DisassemblyStartBefore(ushort target, int lines)
    {
        // the decoding starts far enough before (at least 16 instructions): the Z80 code resynchronises by itself,
        // a short look-back would often start in the middle of an instruction (wrong lines when scrolling up)
        int lookBack = (lines + 16) * 4;
        for (int back = lookBack; back >= 0; back--)
        {
            ushort start = (ushort)(target - back);
            ushort a = start;
            int count = 0;
            while (count < lookBack && a != target && ((ushort)(target - a)) <= back)
            {
                a = (ushort)(a + Disassemble(a).Length);
                count++;
            }
            if (a == target && count >= lines)
            {
                // keep exactly "lines" instructions before the target
                ushort s = start;
                for (int k = 0; k < count - lines; k++) s = (ushort)(s + Disassemble(s).Length);
                return s;
            }
        }
        return target;
    }

    // ------------------------------------------------------------------ breakpoints
    readonly List<DebugBreakpoint> _breakpoints = new();
    tBreakpoint* _nativeBreakpoints;
    int _nativeCapacity;
    ushort? _tempBreakpoint;

    public IReadOnlyList<DebugBreakpoint> Breakpoints => _breakpoints;

    /// <summary>Breakpoint for the ROM/RAM currently mapped at this address.</summary>
    public DebugBreakpoint CreateBreakpoint(BreakpointKind kind, ushort address)
    {
        tGateArray* ga = NativeCPC->GateArray;
        bool lower = address < 0x4000 && (ga->ROM_config & 0x04) == 0;
        bool upper = address >= 0xC000 && (ga->ROM_config & 0x08) == 0;
        return new DebugBreakpoint(kind, address, lower, upper, (int)ga->upper_ROM);
    }

    public void AddBreakpoint(DebugBreakpoint bp)
    {
        if (!_breakpoints.Contains(bp)) _breakpoints.Add(bp);
        ApplyBreakpoints();
    }

    public void RemoveBreakpoint(DebugBreakpoint bp)
    {
        _breakpoints.Remove(bp);
        ApplyBreakpoints();
    }

    /// <summary>Adds or removes an execution breakpoint at this address.</summary>
    public void ToggleBreakpoint(ushort address)
    {
        int i = _breakpoints.FindIndex(b => b.Kind == BreakpointKind.Execute && b.Address == address);
        if (i >= 0) _breakpoints.RemoveAt(i);
        else _breakpoints.Add(CreateBreakpoint(BreakpointKind.Execute, address));
        ApplyBreakpoints();
    }

    public void ClearBreakpoints()
    {
        _breakpoints.Clear();
        ApplyBreakpoints();
    }

    /// <summary>Copies the breakpoints (and the temporary one of "step over") into the engine table.</summary>
    void ApplyBreakpoints()
    {
        int count = _breakpoints.Count + (_tempBreakpoint.HasValue ? 1 : 0);
        if (count > _nativeCapacity)
        {
            if (_nativeBreakpoints != null) NativeMemory.Free(_nativeBreakpoints);
            _nativeCapacity = Math.Max(16, count * 2);
            _nativeBreakpoints = (tBreakpoint*)NativeMemory.AllocZeroed((nuint)(_nativeCapacity * sizeof(tBreakpoint)));
        }
        int n = 0;
        foreach (var bp in _breakpoints)
        {
            tBreakpoint* b = &_nativeBreakpoints[n++];
            b->pc = b->mem_read = b->mem_write = Native.BREAKPOINT_INACTIVE;
            switch (bp.Kind)
            {
                case BreakpointKind.Execute: b->pc = bp.Address; break;
                case BreakpointKind.Read: b->mem_read = bp.Address; break;
                default: b->mem_write = bp.Address; break;
            }
            // lower ROM: always the same; RAM breakpoints are seen whatever the ROM state
            b->lowerROM = (uint)(bp.LowerRom || bp.Address < 0x4000 ? 1 : 0);
            b->upperROM = (uint)(bp.UpperRom ? 1 : 0);
            b->upperROMindex = (uint)bp.UpperRomIndex;
        }
        if (_tempBreakpoint.HasValue)
        {
            tBreakpoint* b = &_nativeBreakpoints[n++];
            b->pc = _tempBreakpoint.Value;
            b->mem_read = b->mem_write = Native.BREAKPOINT_INACTIVE;
            b->lowerROM = 1;
            b->upperROM = 1;
            b->upperROMindex = NativeCPC->GateArray->upper_ROM;
        }
        NativeCPC->Breakpoints = _nativeBreakpoints;
        NativeCPC->nb_breakpoints = (uint)n;
    }

    void FreeBreakpoints()
    {
        if (_nativeBreakpoints != null) NativeMemory.Free(_nativeBreakpoints);
        _nativeBreakpoints = null;
        _nativeCapacity = 0;
    }

    /// <summary>True when the last RunFrame stopped on a breakpoint (cleared by the next RunFrame).</summary>
    public bool BreakpointHit { get; private set; }

    /// <summary>Called by RunFrame for EC_BREAKPOINT: true = stop the frame here.</summary>
    bool OnBreakpoint()
    {
        if (_tempBreakpoint.HasValue)
        {
            _tempBreakpoint = null;
            ApplyBreakpoints();
        }
        BreakpointHit = true;
        return true;
    }

    // ------------------------------------------------------------------ step by step
    /// <summary>Executes one Z80 instruction (the frame continues later from there).</summary>
    public void StepInstruction()
    {
        tNativeCPC* cpc = NativeCPC;
        ushort pc = cpc->Z80->Regs.PC.UShort.l;
        cpc->step_by_step = 1;
        _running = this;
        try
        {
            for (int guard = 0; guard < 16; guard++)
            {
                uint code = Native.Engine_CPCExecute(cpc);
                SpeechAfterExecute(code);
                ServiceExpansions();
                if ((code & Native.EC_SOUND_BUFFER) != 0) FlushAudio();
                if ((code & Native.EC_FRAME_COMPLETE) != 0) FrameCount++;
                if ((code & (Native.EC_END_INSTRUCTION | Native.EC_ERROR_MASK)) != 0) break;
                // a breakpoint on the current instruction: the engine stops before it, go on
                if ((code & Native.EC_BREAKPOINT) != 0 && cpc->Z80->Regs.PC.UShort.l != pc) break;
            }
        }
        finally
        {
            cpc->step_by_step = 0;
        }
        cpc->LastBreakpointPC = cpc->Z80->Regs.PC.UShort.l;   // no new stop on the reached instruction
    }

    /// <summary>
    /// "Step over": a CALL, RST, DJNZ or block instruction (LDIR, CPIR, INIR, OTIR...) is run up to the next
    /// instruction with a temporary breakpoint; any other instruction is executed alone.
    /// Returns true if the emulation must run until the temporary breakpoint.
    /// </summary>
    public bool PrepareStepOver()
    {
        ushort pc = NativeCPC->Z80->Regs.PC.UShort.l;
        byte op = PeekZ80(pc);
        byte op2 = PeekZ80((ushort)(pc + 1));
        bool over = op == 0xCD || (op & 0xC7) == 0xC4 || (op & 0xC7) == 0xC7 || op == 0x10
                    || (op == 0xED && (op2 & 0xF4) == 0xB0);
        if (!over) return false;
        _tempBreakpoint = (ushort)(pc + Disassemble(pc).Length);
        ApplyBreakpoints();
        NativeCPC->LastBreakpointPC = pc;
        return true;
    }

    /// <summary>Runs until this address (temporary breakpoint, "run to cursor").</summary>
    public void PrepareRunTo(ushort address)
    {
        _tempBreakpoint = address;
        ApplyBreakpoints();
        NativeCPC->LastBreakpointPC = NativeCPC->Z80->Regs.PC.UShort.l;
    }

    /// <summary>Result of <see cref="RunToVsync"/>.</summary>
    public enum VsyncResult { Reached, Breakpoint, NoVsync }

    /// <summary>
    /// Runs instruction by instruction up to the start of the next vertical synchronisation of the CRTC
    /// (the VBL: bit 0 of PPI port B goes to 1, the signal tested by the programs and by CALL &amp;BD19).
    /// The emulation stops on the first instruction after the start of the VSYNC.
    /// Stops before on an execution breakpoint; gives up after 3 frames without VSYNC (CRTC reprogrammed).
    /// </summary>
    public VsyncResult RunToVsync()
    {
        tNativeCPC* cpc = NativeCPC;
        var executeBreakpoints = _breakpoints.Where(b => b.Kind == BreakpointKind.Execute).Select(b => b.Address).ToHashSet();
        bool wasInVsync = cpc->CRTC->flag_invsync != 0;
        long startFrame = FrameCount;
        // a frame is about 20000 µs: at least 5000 instructions, never more than 20000
        for (int i = 0; i < 80000; i++)
        {
            StepInstruction();
            bool inVsync = cpc->CRTC->flag_invsync != 0;
            if (inVsync && !wasInVsync) return VsyncResult.Reached;
            wasInVsync = inVsync;
            if (executeBreakpoints.Contains(cpc->Z80->Regs.PC.UShort.l)) return VsyncResult.Breakpoint;
            if (FrameCount - startFrame > 3) break;
        }
        return VsyncResult.NoVsync;
    }

    /// <summary>Removes the temporary breakpoint (step over / run to cursor interrupted).</summary>
    public void CancelTemporaryBreakpoint()
    {
        if (!_tempBreakpoint.HasValue) return;
        _tempBreakpoint = null;
        ApplyBreakpoints();
    }

    /// <summary>Text dump of memory: 16 bytes per line with ASCII.</summary>
    public string HexDump(ushort address, int lines)
    {
        var sb = new StringBuilder();
        for (int l = 0; l < lines; l++)
        {
            ushort a = (ushort)(address + l * 16);
            sb.Append(a.ToString("X4")).Append("  ");
            var ascii = new StringBuilder();
            for (int i = 0; i < 16; i++)
            {
                byte b = PeekZ80((ushort)(a + i));
                sb.Append(b.ToString("X2")).Append(i == 7 ? "  " : " ");
                char c = (char)(b & 0x7F);
                ascii.Append(c >= 32 && c < 127 ? c : '.');
            }
            sb.Append(' ').Append(ascii).AppendLine();
        }
        return sb.ToString();
    }
}
