// CapriceForever.Core - The bytes changed by the user, shown in the "modified" colour (Fichier > Préférences) by the
// windows Mémoire, the Z80 debugger and the explorer of the cartridge:
//   - the RAM: a byte written by the window Mémoire or the assembler of the debugger (PokeBlock) keeps the value it
//     had before; it is modified while it differs from it (the CPU writing that value back makes it white again);
//   - the cartridge of a CPC+: a byte of a bank that differs from its file (CartridgeImage.IsByteModified);
//   - the ROMs (lower ROM, upper ROMs) changed by the window Mémoire or the debugger (once the user agreed): a ROM keeps
//     its content of before the first change, a byte is modified while it differs from it; a ROM modified is offered
//     to be saved into a file when the machine reads its ROMs again (ModifiedRoms).
// The disks have their own comparison (CpcMachine.DiskOriginal.cs).
using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Byte of the RAM (offset in pbRAM) written by the user -> its value before.</summary>
    readonly Dictionary<long, byte> _ramEdits = [];

    /// <summary>A ROM changed by the user (block of the debugger) -> its memory and its content before the first change.</summary>
    readonly Dictionary<int, (IntPtr Rom, byte[] Before)> _romEdits = [];

    /// <summary>The block shows a ROM itself (lower ROM, upper ROM), not a page of the cartridge: changing it is asked first.</summary>
    public static bool IsRomBlock(int block) => block < 0 && CartridgePageOfBlock(block) < 0;

    /// <summary>The memory of a ROM is a page of the cartridge (CPC+): its page, -1 otherwise.</summary>
    int CartridgePageOf(byte* rom)
    {
        if (rom == null || _cartridgeData == null || _cartridgeImage == null)
            return -1;
        long o = rom - _cartridgeData;
        return o >= 0 && o < (long)_cartridgeImage.Window.Length * Native.ROM_SIZE && o % Native.ROM_SIZE == 0 ? (int)(o / Native.ROM_SIZE) : -1;
    }

    /// <summary>Writes into a ROM shown by a block (the debugger, the window Mémoire): its content of before kept.</summary>
    void PokeRom(int block, ushort address, byte value)
    {
        byte* rom = RomOfBlock(NativeCPC, block);
        if (rom == null)
            return;
        int page = CartridgePageOf(rom);
        if (page >= 0)
        {
            // the lower ROM, the ROM 0 or 7 of a CPC+ are pages of its cartridge
            int bank = _cartridgeImage.BankOfWindowPage(page);
            if (bank >= 0)
                PokeCartridge(bank, address & 0x3FFF, value);
            return;
        }
        if (!_romEdits.TryGetValue(block, out (IntPtr Rom, byte[] Before) e) || e.Rom != (IntPtr)rom)
            _romEdits[block] = e = ((IntPtr)rom, new ReadOnlySpan<byte>(rom, Native.ROM_SIZE).ToArray());
        rom[address & 0x3FFF] = value;
    }

    /// <summary>The ROM changed by the user, if this memory is one: its content of before (null otherwise).</summary>
    byte[] RomBefore(byte* p, out byte* rom)
    {
        foreach ((IntPtr r, byte[] before) in _romEdits.Values)
        {
            byte* start = (byte*)r;
            if (p >= start && p < start + Native.ROM_SIZE)
            {
                rom = start;
                return before;
            }
        }
        rom = null;
        return null;
    }

    /// <summary>
    /// The ROMs changed by the user that differ from their content of before: their block, name and content (to save
    /// them before the machine reads its ROMs again).
    /// </summary>
    public List<(int Block, string Name, byte[] Data)> ModifiedRoms()
    {
        List<(int, string, byte[])> list = [];
        Dictionary<int, string> names = [];
        foreach ((int b, string n) in DebugRoms())
            names[b] = n;
        foreach ((int block, (IntPtr r, byte[] before)) in _romEdits)
        {
            ReadOnlySpan<byte> now = new((byte*)r, Native.ROM_SIZE);
            if (RomOfBlock(NativeCPC, block) == (byte*)r && !now.SequenceEqual(before))
                list.Add((block, names.TryGetValue(block, out string name) ? name : $"ROM {UpperRomOfBlock(block)}", now.ToArray()));
        }
        return list;
    }

    /// <summary>The ROMs saved (or not wanted): no longer modified, their content of now is the one of before.</summary>
    public void ForgetRomEdits() => _romEdits.Clear();

    /// <summary>Offset in the RAM of a byte of a bank of the engine (-1: not in the RAM).</summary>
    long RamOffset(byte* p)
    {
        long o = p - NativeCPC->pbRAM;
        return o >= 0 && o < (long)NativeCPC->ram_size * 1024 ? o : -1;
    }

    /// <summary>A byte of the RAM about to be written by the user: its value of before kept (the first time).</summary>
    void NoteRamEdit(long offset, byte value)
    {
        if (offset < 0)
            return;
        byte now = NativeCPC->pbRAM[offset];
        if (!_ramEdits.TryGetValue(offset, out byte before))
        {
            if (now != value)
                _ramEdits[offset] = now;
        }
        else if (before == value)
            _ramEdits.Remove(offset);       // back to its value: no longer a change
    }

    /// <summary>The byte of the RAM written by the user still differs from its value of before.</summary>
    bool IsRamEdited(long offset) =>
        offset >= 0 && _ramEdits.TryGetValue(offset, out byte before) && NativeCPC->pbRAM[offset] != before;

    /// <summary>
    /// The byte shown by the debugger at an address of a block (as <see cref="PeekBlock"/>) was changed by the user
    /// (the RAM) or differs from the file of the cartridge.
    /// </summary>
    public bool IsModifiedAt(int block, ushort address)
    {
        byte* p;
        if (BlockShowsRomAt(block, address))
        {
            int page = CartridgePageOfBlock(block);
            if (page < 0)
            {
                // a ROM: changed by the user, or a page of the cartridge (CPC+)
                byte* r = RomOfBlock(NativeCPC, block);
                if (r == null)
                    return false;
                page = CartridgePageOf(r);
                if (page < 0)
                {
                    byte[] before = RomBefore(r, out byte* start);
                    return before != null && r[address & 0x3FFF] != before[address & 0x3FFF];
                }
            }
            if (_cartridgeImage == null)
                return false;
            int bank = _cartridgeImage.BankOfWindowPage(page);
            return bank >= 0 && _cartridgeImage.IsByteModified(bank, address & 0x3FFF);
        }
        if (block > 0)
        {
            long a = (long)block * 0x10000 + address;
            return a < (long)NativeCPC->ram_size * 1024 && IsRamEdited(a);
        }
        p = (&NativeCPC->membank_read_0)[address >> 14];
        if (p == null)
            return false;
        p += address & 0x3FFF;
        long ram = RamOffset(p);
        if (ram >= 0)
            return IsRamEdited(ram);
        // a ROM changed by the user, seen by the Z80
        byte[] romBefore = RomBefore(p, out byte* romStart);
        if (romBefore != null)
            return *p != romBefore[p - romStart];
        // a page of the cartridge seen by the Z80
        if (_cartridgeImage != null && _cartridgeData != null)
        {
            long c = p - _cartridgeData;
            if (c >= 0 && c < (long)_cartridgeImage.Window.Length * Native.ROM_SIZE)
            {
                int bank = _cartridgeImage.BankOfWindowPage((int)(c / Native.ROM_SIZE));
                return bank >= 0 && _cartridgeImage.IsByteModified(bank, (int)(c % Native.ROM_SIZE));
            }
        }
        return false;
    }

    /// <summary>Bytes of the RAM changed by the user, or a cartridge changed: something can be in the "modified" colour.</summary>
    public bool HasModifications => _ramEdits.Count > 0 || _romEdits.Count > 0 || _cartridgeImage?.Modified == true;

    /// <summary>The bytes of a block modified (<see cref="IsModifiedAt"/>) from an address; null when none is.</summary>
    public bool[] ModifiedMask(int block, ushort start, int count)
    {
        if (!HasModifications)
            return null;
        bool[] mask = new bool[count];
        bool any = false;
        for (int i = 0; i < count; i++)
            any |= mask[i] = IsModifiedAt(block, (ushort)(start + i));
        return any ? mask : null;
    }

    /// <summary>The bytes of a bank of the cartridge that differ from its file; null when none does.</summary>
    public bool[] CartridgeModifiedMask(int bank, int start, int count)
    {
        if (_cartridgeImage?.Modified != true)
            return null;
        bool[] mask = new bool[count];
        bool any = false;
        for (int i = 0; i < count; i++)
            any |= mask[i] = _cartridgeImage.IsByteModified(bank, start + i);
        return any ? mask : null;
    }
}
