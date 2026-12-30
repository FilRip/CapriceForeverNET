// CapriceForever.Core - The cartridge of the CPC+ seen and changed by the explorer of the cartridge (Cartouche >
// Explorer), the debugger and the graphics explorer: its banks as its file holds them (CartridgeImage); a byte changed
// in a bank the Plus sees now is changed in the pages of the machine at once (the Z80 reads it). The file is written
// again only when the user asks (SaveCartridgeFile).
using System;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>A cartridge is in the CPC+ (its banks can be read and changed).</summary>
    public bool HasCartridge => _cartridgeImage != null && _cartridgeData != null;

    /// <summary>The cartridge was changed since it was read or saved (a "*" in the status bar).</summary>
    public bool CartridgeModified => _cartridgeImage?.Modified == true;

    /// <summary>What the explorer of the cartridge shows of it (null: no cartridge).</summary>
    public CartridgeSummary DescribeCartridge()
    {
        if (!HasCartridge)
            return null;
        CartridgeImage c = _cartridgeImage;
        int n = c.Banks.Length;
        CartridgeSummary s = new()
        {
            Format = c.Format,
            Path = _settings.CartridgePath,
            Modified = c.Modified,
            Count = c.Count,
            Current = c.Current,
            BlockBanks = c.BlockBanks,
            Names = c.Switches ? c.Names : [],
            BankBlock = new int[n],
            BankPage = new int[n],
            BankWindowPage = new int[n],
            BankSaved = new int[n],
            BankRomName = new string[n],
        };
        for (int b = 0; b < n; b++)
        {
            (s.BankBlock[b], s.BankPage[b]) = c.Switches ? c.BankPlace(b) : (-1, b);
            s.BankWindowPage[b] = c.WindowPageOfBank(b);
            s.BankSaved[b] = c.SavedBytes(b);
            fixed (byte* rom = c.Banks[b])
                s.BankRomName[b] = UpperRomName(rom);
        }
        return s;
    }

    /// <summary>A copy of a bank of the cartridge (null: none).</summary>
    public byte[] ReadCartridgeBank(int bank) =>
        _cartridgeImage == null || bank < 0 || bank >= _cartridgeImage.Banks.Length ? null : (byte[])_cartridgeImage.Banks[bank].Clone();

    /// <summary>All the banks of the cartridge one after the other (the graphics explorer).</summary>
    public byte[] ReadCartridgeBanks()
    {
        if (_cartridgeImage == null)
            return null;
        byte[][] banks = _cartridgeImage.Banks;
        byte[] all = new byte[banks.Length * Native.ROM_SIZE];
        for (int i = 0; i < banks.Length; i++)
            banks[i].CopyTo(all, i * Native.ROM_SIZE);
        return all;
    }

    /// <summary>Changes a byte of a bank; the Z80 reads it at once when the Plus sees that bank.</summary>
    public void PokeCartridge(int bank, int offset, byte value)
    {
        if (!HasCartridge)
            return;
        int page = _cartridgeImage.Poke(bank, offset, value);
        if (page >= 0 && page < _cartridgeImage.Window.Length)
            _cartridgeData[page * Native.ROM_SIZE + offset] = value;
        else if (page == -2)
            CopyCartridgeWindow();
    }

    /// <summary>Replaces a bank (a file of the PC loaded into it): at most 16 KB from its start.</summary>
    public void WriteCartridgeBank(int bank, byte[] data)
    {
        if (!HasCartridge || data == null)
            return;
        int n = Math.Min(data.Length, Native.ROM_SIZE);
        for (int i = 0; i < n; i++)
            PokeCartridge(bank, i, data[i]);
    }

    /// <summary>The file of the cartridge with its changes, which are then no longer pending (the caller writes it).</summary>
    public byte[] SaveCartridgeFile() => _cartridgeImage?.Save();

    /// <summary>The cartridge saved under another name: that file is now its file.</summary>
    public void SetCartridgePath(string path) => _settings.CartridgePath = path;

    /// <summary>The file of the cartridge with its changes, without forgetting them (a copy saved elsewhere).</summary>
    public byte[] CartridgeFileBytes() => _cartridgeImage?.FileBytes();
}
