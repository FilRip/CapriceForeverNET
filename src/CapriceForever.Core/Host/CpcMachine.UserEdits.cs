// CapriceForever.Core - The bytes changed by the user, shown in the "modified" colour (Fichier > Préférences) by the
// windows Mémoire, the Z80 debugger and the explorer of the cartridge:
//   - the RAM: a byte written by the window Mémoire or the assembler of the debugger (PokeBlock) keeps the value it
//     had before; it is modified while it differs from it (the CPU writing that value back makes it white again);
//   - the cartridge of a CPC+: a byte of a bank that differs from its file (CartridgeImage.IsByteModified).
// The ROMs cannot be changed. The disks have their own comparison (CpcMachine.DiskOriginal.cs).
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Byte of the RAM (offset in pbRAM) written by the user -> its value before.</summary>
    readonly Dictionary<long, byte> _ramEdits = [];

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
            if (page < 0 || _cartridgeImage == null)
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
    public bool HasModifications => _ramEdits.Count > 0 || _cartridgeImage?.Modified == true;

    /// <summary>The bytes of a block modified (<see cref="IsModifiedAt"/>) from an address; null when none is.</summary>
    public bool[] ModifiedMask(int block, ushort start, int count)
    {
        if (_ramEdits.Count == 0 && _cartridgeImage?.Modified != true)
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
