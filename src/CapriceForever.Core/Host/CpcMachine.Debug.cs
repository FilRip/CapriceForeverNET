// CapriceForever.Core - Debugger support: memory as seen by the Z80, registers, disassembly (z80dasm of the
// original), breakpoints (tBreakpoint of the engine) and step by step (step_by_step / EC_END_INSTRUCTION).
// To be called on the emulation thread.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    // ------------------------------------------------------------------ memory
    /// <summary>Byte read by the Z80 at this address (current ROM/RAM mapping, no side effect).</summary>
    public byte PeekZ80(ushort address)
    {
        byte* bank = (&NativeCPC->membank_read_0)[address >> 14];
        return bank == null ? (byte)0xFF : bank[address & 0x3FFF];
    }

    /// <summary>Block of the debugger showing the lower ROM in &amp;0000-&amp;3FFF (the rest: what the Z80 reads).</summary>
    public const int LowerRomBlock = -1;

    /// <summary>Block of the debugger showing the upper ROM <paramref name="rom"/> in &amp;C000-&amp;FFFF (the rest: what the Z80 reads).</summary>
    public static int UpperRomBlock(int rom) => -2 - rom;

    /// <summary>Upper ROM shown by a block (-1: none).</summary>
    public static int UpperRomOfBlock(int block) => block <= -2 && block > CartridgeBlockBase ? -2 - block : -1;

    const int CartridgeBlockBase = -1000;

    /// <summary>Block of the debugger showing the page <paramref name="page"/> of the cartridge of the CPC+ (the page 0 in &amp;0000-&amp;3FFF, the others in &amp;C000-&amp;FFFF).</summary>
    public static int CartridgeBlock(int page) => CartridgeBlockBase - page;

    /// <summary>Page of the cartridge shown by a block (-1: none).</summary>
    public static int CartridgePageOfBlock(int block) => block <= CartridgeBlockBase && block > CartridgeBlockBase - 256 ? CartridgeBlockBase - block : -1;

    /// <summary>The block shows a ROM chosen in the list (not the mapping of the Z80) at this address.</summary>
    public static bool BlockShowsRomAt(int block, ushort address) => block < 0 && (RomBlockStart(block) == 0 ? address < 0x4000 : address >= 0xC000);

    /// <summary>Where a block of a ROM shows it: &amp;0000 (the lower ROM, the page 0 of the cartridge) or &amp;C000.</summary>
    public static ushort RomBlockStart(int block) => block == LowerRomBlock || CartridgePageOfBlock(block) == 0 ? (ushort)0x0000 : (ushort)0xC000;

    /// <summary>The ROM shown by a block (the lower ROM, an upper ROM, a page of the cartridge); null when absent.</summary>
    static byte* RomOfBlock(tNativeCPC* cpc, int block)
    {
        if (block == LowerRomBlock)
            return cpc->pbROMlo;
        int page = CartridgePageOfBlock(block);
        if (page >= 0)
            return cpc->CartridgePages != null && page < cpc->CartridgePagesCount ? cpc->CartridgePages[page] : null;
        int rom = UpperRomOfBlock(block);
        return rom >= 0 && rom < Native.NB_UPPER_ROMS ? cpc->memmap_ROM[rom] : null;
    }

    /// <summary>The ROM shown by the block is the one mapped now (the Z80 runs it).</summary>
    public bool IsRomOfBlockMapped(int block)
    {
        tGateArray* ga = NativeCPC->GateArray;
        if (block == LowerRomBlock)
            return (ga->ROM_config & 0x04) == 0;
        if (CartridgePageOfBlock(block) is int page && page >= 0)
        {
            byte* rom = RomOfBlock(NativeCPC, block);
            return rom != null && (&NativeCPC->membank_read_0)[page == 0 ? 0 : 3] == rom;
        }
        return block <= -2 && (ga->ROM_config & 0x08) == 0 && ga->upper_ROM == UpperRomOfBlock(block);
    }

    /// <summary>
    /// Byte of the memory shown by the debugger: block 0 is what the Z80 reads (<see cref="PeekZ80"/>), block n the
    /// RAM from n × 64 KB (6128, extensions; &amp;FF beyond the RAM), <see cref="LowerRomBlock"/> and
    /// <see cref="UpperRomBlock"/> what the Z80 reads with that ROM in its place, mapped or not.
    /// </summary>
    public byte PeekBlock(int block, ushort address)
    {
        if (BlockShowsRomAt(block, address))
        {
            byte* rom = RomOfBlock(NativeCPC, block);
            return rom == null ? (byte)0xFF : rom[address & 0x3FFF];
        }
        if (block <= 0)
            return PeekZ80(address);
        long a = (long)block * 0x10000 + address;
        return a < (long)NativeCPC->ram_size * 1024 ? NativeCPC->pbRAM[a] : (byte)0xFF;
    }

    /// <summary>
    /// Writes in the memory shown by the debugger (block 0: where the Z80 would write, as <see cref="PokeZ80"/>). A ROM
    /// shown is written itself (its content of before kept: CpcMachine.UserEdits.cs), a page of the cartridge too.
    /// </summary>
    public void PokeBlock(int block, ushort address, byte value)
    {
        if (BlockShowsRomAt(block, address))
        {
            // a page of the cartridge: its bank changed (CpcMachine.CartridgeEdit.cs); a ROM: changed, its content of
            // before kept (CpcMachine.UserEdits.cs; the window asked the user first)
            if (CartridgePageOfBlock(block) is int page && page >= 0)
            {
                int bank = _cartridgeImage?.BankOfWindowPage(page) ?? -1;
                if (bank >= 0)
                    PokeCartridge(bank, address & 0x3FFF, value);
            }
            else
                PokeRom(block, address, value);
            return;
        }
        if (block <= 0)
        {
            // the RAM where the Z80 writes: the value of before kept (CpcMachine.UserEdits.cs)
            byte* bank = (&NativeCPC->membank_write_0)[address >> 14];
            if (bank != null)
                NoteRamEdit(RamOffset(bank + (address & 0x3FFF)), value);
            PokeZ80(address, value);
            return;
        }
        long a = (long)block * 0x10000 + address;
        if (a < (long)NativeCPC->ram_size * 1024)
        {
            NoteRamEdit(a, value);
            NativeCPC->pbRAM[a] = value;
        }
    }

    /// <summary>
    /// Where the assembler of the debugger writes at an address of a block: the memory seen by the Z80 (block 0) with a
    /// ROM mapped there writes into that ROM (the instructions shown are its own), or into the page of the cartridge.
    /// </summary>
    public int WriteTargetBlock(int block, ushort address)
    {
        if (block != 0)
            return block;
        tGateArray* ga = NativeCPC->GateArray;
        byte* seen = (&NativeCPC->membank_read_0)[address >> 14];
        if (seen == null || RamOffset(seen) >= 0)
            return 0;
        int page = CartridgePageOf(seen);
        if (page >= 0)
            return CartridgeBlock(page);
        if (address < 0x4000 && (ga->ROM_config & 0x04) == 0 && seen == NativeCPC->pbROMlo)
            return LowerRomBlock;
        if (address >= 0xC000 && (ga->ROM_config & 0x08) == 0)
            for (int i = 0; i < Native.NB_UPPER_ROMS; i++)
                if (NativeCPC->memmap_ROM[i] == seen)
                    return UpperRomBlock(i);
        return 0;
    }

    /// <summary>
    /// The ROMs that the debugger can show: the lower ROM, then the upper ROMs present (number, name read in the ROM:
    /// BASIC, AMSDOS...).
    /// </summary>
    public List<(int Block, string Name)> DebugRoms()
    {
        List<(int Block, string Name)> roms = [(LowerRomBlock, Lang.T("Hardware.LowerROM"))];
        for (int i = 0; i < Native.NB_UPPER_ROMS; i++)
        {
            byte* rom = NativeCPC->memmap_ROM[i];
            if (rom == null)
                continue;
            string name = UpperRomName(rom);
            roms.Add((UpperRomBlock(i), name == null ? $"ROM {i}" : $"ROM {i} : {name}"));
        }
        // the pages of the cartridge of a CPC+ (those the Plus sees now)
        if (IsPlus && NativeCPC->CartridgePages != null)
        {
            for (int p = 0; p < NativeCPC->CartridgePagesCount && p < 256; p++)
            {
                string name = p == 0 ? null : UpperRomName(NativeCPC->CartridgePages[p]);
                string label = Lang.F("Debugger.CartridgePage", p, p == 0 ? "&0000" : "&C000");
                roms.Add((CartridgeBlock(p), name == null ? label : $"{label} : {name}"));
            }
        }
        return roms;
    }

    /// <summary>
    /// Name of an upper ROM from its header: byte 0 the type (0 foreground, 1 background, 2 extension, &amp;80 BASIC),
    /// bytes 4-5 the address of the table of the commands, whose first one is the name of the ROM (last letter + &amp;80).
    /// Null when it does not look like one.
    /// </summary>
    static string UpperRomName(byte* rom)
    {
        if ((rom[0] & 0x7F) > 2)
            return null;
        int table = rom[4] | rom[5] << 8;
        if (table < 0xC000)
            return null;
        StringBuilder name = new();
        for (int a = table - 0xC000; a < 0x4000 && name.Length < 16; a++)
        {
            byte c = rom[a];
            char ch = (char)(c & 0x7F);
            if (ch < ' ' || ch > '~')
                return null;
            name.Append(ch);
            if ((c & 0x80) != 0)
                return name.ToString().Trim();
        }
        return null;
    }

    /// <summary>Writes a byte where the Z80 would write it (RAM under the ROMs).</summary>
    void PokeZ80Core(ushort address, byte value)
    {
        byte* bank = (&NativeCPC->membank_write_0)[address >> 14];
        if (bank != null)
            bank[address & 0x3FFF] = value;
    }

    /// <summary>Description of the memory mapped at an address (RAM, lower ROM, upper ROM n).</summary>
    public string MappingAt(ushort address)
    {
        tGateArray* ga = NativeCPC->GateArray;
        if (address < 0x4000 && (ga->ROM_config & 0x04) == 0)
            return Lang.T("Hardware.LowerROM");
        if (address >= 0xC000 && (ga->ROM_config & 0x08) == 0)
            return $"ROM {ga->upper_ROM}";
        return "RAM";
    }

    // ------------------------------------------------------------------ registers
    public Z80State GetZ80State()
    {
        tZ80Regs* r = &NativeCPC->Z80->Regs;
        return new Z80State
        {
            AF = r->AF.UShort.l,
            BC = r->BC.UShort.l,
            DE = r->DE.UShort.l,
            HL = r->HL.UShort.l,
            IX = r->IX.UShort.l,
            IY = r->IY.UShort.l,
            SP = r->SP.UShort.l,
            PC = r->PC.UShort.l,
            AF2 = r->AFx.UShort.l,
            BC2 = r->BCx.UShort.l,
            DE2 = r->DEx.UShort.l,
            HL2 = r->HLx.UShort.l,
            I = r->I,
            R = (byte)((r->R & 0x7F) | (r->Rb7 & 0x80)),
            IM = r->IM,
            IFF1 = r->IFF1 != 0,
            IFF2 = r->IFF2 != 0,
            Halt = r->HALT != 0,
        };
    }

    /// <summary>Changes a 16 bits register by name (AF, BC, DE, HL, IX, IY, SP, PC, AF', BC', DE', HL').</summary>
    bool SetRegisterCore(string name, ushort value)
    {
        tZ80Regs* r = &NativeCPC->Z80->Regs;
        tLittleEndianRegister* reg = name.ToUpperInvariant() switch
        {
            "AF" => &r->AF,
            "BC" => &r->BC,
            "DE" => &r->DE,
            "HL" => &r->HL,
            "IX" => &r->IX,
            "IY" => &r->IY,
            "SP" => &r->SP,
            "PC" => &r->PC,
            "AF'" => &r->AFx,
            "BC'" => &r->BCx,
            "DE'" => &r->DEx,
            "HL'" => &r->HLx,
            _ => null,
        };
        if (reg == null)
            return false;
        reg->UShort.l = value;
        if (reg == &r->PC)
            NativeCPC->LastBreakpointPC = Native.BREAKPOINT_INACTIVE;
        return true;
    }

    // ------------------------------------------------------------------ disassembly
    /// <summary>Block of 64 KB disassembled (0: what the Z80 reads; a ROM chosen), for <see cref="DasmRead"/>.</summary>
    [ThreadStatic] static int t_dasmBlock;

    static byte DasmRead(tNativeCPC* cpc, uint address)
    {
        address &= 0xFFFF;
        if (BlockShowsRomAt(t_dasmBlock, (ushort)address))
        {
            // a ROM chosen in the debugger, mapped or not
            byte* rom = RomOfBlock(cpc, t_dasmBlock);
            return rom == null ? (byte)0xFF : rom[address & 0x3FFF];
        }
        if (t_dasmBlock > 0)
        {
            long a = (long)t_dasmBlock * 0x10000 + address;
            return a < (long)cpc->ram_size * 1024 ? cpc->pbRAM[a] : (byte)0xFF;
        }
        byte* bank = (&cpc->membank_read_0)[address >> 14];
        return bank == null ? (byte)0xFF : bank[address & 0x3FFF];
    }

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
        if (length <= 0 || length > 4)
            length = 1;
        return new DasmLine(address, length,
            Marshal.PtrToStringAnsi((nint)p.MachineCode)?.Trim() ?? "",
            Marshal.PtrToStringAnsi((nint)p.Instruction)?.Trim() ?? "");
    }

    /// <summary>Disassembles in a block of 64 KB of the RAM (0: what the Z80 reads) or in a ROM chosen.</summary>
    public List<DasmLine> Disassemble(ushort address, int count, int block)
    {
        t_dasmBlock = block;
        try
        {
            return Disassemble(address, count);
        }
        finally
        {
            t_dasmBlock = 0;
        }
    }

    public ushort DisassemblyStartBefore(ushort target, int lines, int block)
    {
        t_dasmBlock = block;
        try
        {
            return DisassemblyStartBefore(target, lines);
        }
        finally
        {
            t_dasmBlock = 0;
        }
    }

    public DasmLine DisassembleLine(ushort address, int block)
    {
        t_dasmBlock = block;
        try
        {
            return Disassemble(address);
        }
        finally
        {
            t_dasmBlock = 0;
        }
    }

    /// <summary>Disassembles <paramref name="count"/> instructions from an address.</summary>
    public List<DasmLine> Disassemble(ushort address, int count)
    {
        List<DasmLine> lines = new(count);
        for (int i = 0; i < count; i++)
        {
            DasmLine line = Disassemble(address);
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
                for (int k = 0; k < count - lines; k++)
                    s = (ushort)(s + Disassemble(s).Length);
                return s;
            }
        }
        return target;
    }

    /// <summary>The cycles of the Z80 since the reset (T-states of the CPC, waits included: a NOP is 4, 1 µs).</summary>
    public ulong CyclesFromReset => NativeCPC->timer_from_reset;

    // ------------------------------------------------------------------ beam of the video
    /// <summary>
    /// Where the video engine is in the image (768 x 272): the pixel of the line (X) and the line (Y, below 0 or from
    /// 272 in the borders and the synchronisation that are not shown: after a frame, about 30 lines above the image).
    /// X comes from the horizontal position of the monitor of the CRTC (16 pixels a character), so it is known on
    /// the lines not drawn too; on a line drawn it is the pixel the engine draws next.
    /// </summary>
    public (int X, int Y) BeamPosition()
    {
        tVDU* vdu = NativeCPC->VDU;
        int drawn = (int)(vdu->scr_pos - vdu->scr_base);
        int x = vdu->flag_drawing != 0 && drawn > 0 ? drawn : (NativeCPC->CRTC->HorzPos >> 4) - BeamLeftPixels;
        return (Math.Clamp(x, 0, VisibleWidth - 1), vdu->scrln);
    }

    const int BeamLeftPixels = 16;        // the horizontal position of the monitor where the image starts (HorzPos / 16)

    // ------------------------------------------------------------------ breakpoints
    readonly List<DebugBreakpoint> _breakpoints = [];
    tBreakpoint* _nativeBreakpoints;
    int _nativeCapacity;
    ushort? _tempBreakpoint;

    public IReadOnlyList<DebugBreakpoint> Breakpoints => _breakpoints;

    /// <summary>
    /// Breakpoint for the ROM/RAM currently mapped at this address; in the ROM shown by <paramref name="block"/> (a ROM
    /// chosen in the debugger, mapped or not) when it is at this address.
    /// </summary>
    public DebugBreakpoint CreateBreakpoint(BreakpointKind kind, ushort address, int block = 0)
    {
        if (BlockShowsRomAt(block, address) && (CartridgePageOfBlock(block) < 0 || RomBlockStart(block) == 0))
            return block == LowerRomBlock || CartridgePageOfBlock(block) == 0
                ? new DebugBreakpoint(kind, address, true, false, 0)
                : new DebugBreakpoint(kind, address, false, true, UpperRomOfBlock(block));
        tGateArray* ga = NativeCPC->GateArray;
        bool lower = address < 0x4000 && (ga->ROM_config & 0x04) == 0;
        bool upper = address >= 0xC000 && (ga->ROM_config & 0x08) == 0;
        return new DebugBreakpoint(kind, address, lower, upper, (int)ga->upper_ROM);
    }

    /// <summary>
    /// An execution breakpoint applies to what is mapped now at its address: one tied to a ROM only when that ROM is
    /// mapped (the engine also stops on it when the RAM is there).
    /// </summary>
    bool AppliesNow(DebugBreakpoint bp)
    {
        tGateArray* ga = NativeCPC->GateArray;
        if (bp.LowerRom && bp.Address < 0x4000)
            return (ga->ROM_config & 0x04) == 0;
        if (bp.UpperRom && bp.Address >= 0xC000)
            return (ga->ROM_config & 0x08) == 0 && ga->upper_ROM == bp.UpperRomIndex;
        return true;
    }

    public void AddBreakpoint(DebugBreakpoint bp)
    {
        if (!_breakpoints.Contains(bp))
            _breakpoints.Add(bp);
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
        if (i >= 0)
            _breakpoints.RemoveAt(i);
        else
            _breakpoints.Add(CreateBreakpoint(BreakpointKind.Execute, address));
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
            if (_nativeBreakpoints != null)
                NativeMemory.Free(_nativeBreakpoints);
            _nativeCapacity = Math.Max(16, count * 2);
            _nativeBreakpoints = (tBreakpoint*)NativeMemory.AllocZeroed((nuint)(_nativeCapacity * sizeof(tBreakpoint)));
        }
        int n = 0;
        foreach (DebugBreakpoint bp in _breakpoints)
        {
            tBreakpoint* b = &_nativeBreakpoints[n++];
            b->pc = b->mem_read = b->mem_write = Native.BREAKPOINT_INACTIVE;
            switch (bp.Kind)
            {
                case BreakpointKind.Execute:
                    b->pc = bp.Address;
                    break;
                case BreakpointKind.Read:
                    b->mem_read = bp.Address;
                    break;
                case BreakpointKind.Write:
                    b->mem_write = bp.Address;
                    break;
                default:
                    // a port: the hooks of the engine (PortBreakpointHit), the entry only keeps the checks on
                    break;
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
        PortBreakpointsActive = _breakpoints.Any(b => b.IsPort);
        ForgetUnusedHits();
    }

    void FreeBreakpoints()
    {
        if (_nativeBreakpoints != null)
            NativeMemory.Free(_nativeBreakpoints);
        _nativeBreakpoints = null;
        _nativeCapacity = 0;
    }

    /// <summary>True when the last RunFrame stopped on a breakpoint (cleared by the next RunFrame).</summary>
    public bool BreakpointHit { get; private set; }

    /// <summary>Called by RunFrame for EC_BREAKPOINT: true = stop the frame here.</summary>
    bool OnBreakpoint()
    {
        // a breakpoint of a ROM while the RAM (or another ROM) is there, a condition false, a pass before the one
        // asked: the engine goes on (it does not stop again here)
        if (!ShouldStop(memory: true))
            return false;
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
        ForgetPortHit();
        cpc->step_by_step = 1;
        _running = this;
        try
        {
            for (int guard = 0; guard < 16; guard++)
            {
                uint code = Native.Engine_CPCExecute(cpc);
                SpeechAfterExecute(code);
                ServiceExpansions();
                if ((code & Native.EC_SOUND_BUFFER) != 0)
                    FlushAudio();
                if ((code & Native.EC_FRAME_COMPLETE) != 0)
                    FrameCount++;
                if ((code & (Native.EC_END_INSTRUCTION | Native.EC_ERROR_MASK)) != 0)
                    break;
                // a breakpoint on the current instruction: the engine stops before it, go on
                if ((code & Native.EC_BREAKPOINT) != 0 && cpc->Z80->Regs.PC.UShort.l != pc)
                    break;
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
        if (!over)
            return false;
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

    /// <summary>
    /// "Step out", a part of it: runs instruction by instruction (at most <paramref name="maxInstructions"/>) until a
    /// return (RET, RET cc taken, RETI, RETN) executed with the stack at or above <paramref name="startSp"/>, the SP when
    /// the step out began: the return of the current procedure, after the POP of what it pushed (the returns of the
    /// procedures it calls and of the interruptions are made with the stack below). Stops before on an execution breakpoint.
    /// </summary>
    public StepOutResult StepOutPart(ushort startSp, int maxInstructions)
    {
        tNativeCPC* cpc = NativeCPC;
        for (int i = 0; i < maxInstructions; i++)
        {
            ushort pc = cpc->Z80->Regs.PC.UShort.l;
            ushort sp = cpc->Z80->Regs.SP.UShort.l;
            byte op = PeekZ80(pc);
            bool ret = op == 0xC9 || (op & 0xC7) == 0xC0 || (op == 0xED && (PeekZ80((ushort)(pc + 1)) & 0xC7) == 0x45);
            StepInstruction();
            // a return done (a RET cc not taken leaves SP as it was), with the stack of the current procedure
            if (ret && cpc->Z80->Regs.SP.UShort.l == (ushort)(sp + 2) && (ushort)(sp - startSp) < 0x8000)
                return StepOutResult.Reached;
            if (ShouldStop(memory: false))
                return StepOutResult.Breakpoint;
        }
        return StepOutResult.Running;
    }

    /// <summary>
    /// Runs instruction by instruction up to the start of the next vertical synchronisation of the CRTC
    /// (the VBL: bit 0 of PPI port B goes to 1, the signal tested by the programs and by CALL &amp;BD19).
    /// The emulation stops on the first instruction after the start of the VSYNC.
    /// Stops before on an execution breakpoint; gives up after 3 frames without VSYNC (CRTC reprogrammed).
    /// </summary>
    public VsyncResult RunToVsync()
    {
        tNativeCPC* cpc = NativeCPC;
        bool wasInVsync = cpc->CRTC->flag_invsync != 0;
        long startFrame = FrameCount;
        // a frame is about 20000 µs: at least 5000 instructions, never more than 20000
        for (int i = 0; i < 80000; i++)
        {
            StepInstruction();
            bool inVsync = cpc->CRTC->flag_invsync != 0;
            if (inVsync && !wasInVsync)
                return VsyncResult.Reached;
            wasInVsync = inVsync;
            if (ShouldStop(memory: false))
                return VsyncResult.Breakpoint;
            if (FrameCount - startFrame > 3)
                break;
        }
        return VsyncResult.NoVsync;
    }

    /// <summary>Removes the temporary breakpoint (step over / run to cursor interrupted).</summary>
    public void CancelTemporaryBreakpoint()
    {
        if (!_tempBreakpoint.HasValue)
            return;
        _tempBreakpoint = null;
        ApplyBreakpoints();
    }

    /// <summary>Text dump of memory: 16 bytes per line with ASCII.</summary>
    public string HexDump(ushort address, int lines)
    {
        StringBuilder sb = new();
        for (int l = 0; l < lines; l++)
        {
            ushort a = (ushort)(address + l * 16);
            sb.Append(a.ToString("X4")).Append("  ");
            StringBuilder ascii = new();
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
