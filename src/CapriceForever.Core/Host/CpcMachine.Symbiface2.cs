// CapriceForever.Core - The Symbiface II (Dr.Zed, 2006): its IDE disk (&FD06-&FD0F, the IDE of the X-Mass) is a
// folder of the PC (FolderFatDisk), its 512 Ko of RAM the standard expansion (&7Fxx, C0-FF), its PS/2 mouse (&FD10)
// and its clock (&FD14-&FD15) those of the Symbiface of the engine, and its 32 rewritable ROMs (512 Ko of static RAM
// kept by a battery, here a file):
//   &DFxx   (decoded completely) selects the ROM, only the 5 low bits counted: the 32 ROMs come back every 32 numbers
//           and are seen in place of the other ROMs of the same numbers (switches 0-7 and jumper J2 for 8-31: the ROMs
//           seen, a mask of the settings; the 7, AMSDOS, can be left to the CPC);
//   INP &FD11 shows the ROMs of the board, OUT &FD11 hides them;
//   INP &FD17 shows the ROM selected by &DFxx at &4000-&7FFF, to read and write it (whatever the switches),
//   OUT &FD17 ends it.
//
// The RSF3 (CpcMachine.Rsf3.cs) uses the same code for its 128 ROMs (its compatibility with the Symbiface II): the ROMs
// seen are those it says (Rsf3Card.IsEnabled), their changes go into its ROM table.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    const int Symbiface2RomSize = 32 * Native.ROM_SIZE;

    byte* _sf2Rom;                          // the 32 ROMs (static RAM of the board), or the 128 of the RSF3
    int _sf2Pages = 32;
    byte[] _sf2Saved;                       // as last written in their file
    readonly byte*[] _sf2Map = new byte*[256];   // the upper ROMs of the CPC, without the board
    bool _sf2Enabled = true, _sf2Window;
    int _sf2Page, _sf2RomFrames, _sf2DiskFrames;
    FolderFatDisk _sf2Disk;

    /// <summary>The window of the ROMs at &amp;4000 is open (hook at the end of ga_memory_manager).</summary>
    internal static bool Symbiface2RomWindowActive;

    /// <summary>A Symbiface II is plugged (option of the machine).</summary>
    public bool HasSymbiface2 => _settings.Symbiface2Folder != null;

    /// <summary>Folder of the PC that is the disk of the Symbiface II.</summary>
    public string Symbiface2Folder => _sf2Disk?.Root;

    /// <summary>What the disk of the Symbiface II wrote back into its folder, or why it could not (emulation thread).</summary>
    public event Action<string> Symbiface2Log;

    /// <summary>The ROMs of the board were written into their file (or could not be: message).</summary>
    public event Action<string> Symbiface2RomsSaved;

    /// <summary>A Symbiface II or a RSF3: ROMs of a board on &amp;DFxx, &amp;FD11, &amp;FD17.</summary>
    bool HasBoardRoms => HasSymbiface2 || HasRsf3;

    /// <summary>Start: the ROMs of the board (after the mapping of the ROMs of the CPC), its disk.</summary>
    void SetupSymbiface2(tNativeCPC* cpc)
    {
        if (!HasBoardRoms)
            return;
        if (_sf2Rom != null)
        {
            NativeMemory.Free(_sf2Rom);
            _sf2Rom = null;
        }
        _sf2Pages = HasRsf3 ? Rsf3Card.RomCount : 32;
        _sf2Rom = (byte*)NativeMemory.Alloc((nuint)(_sf2Pages * Native.ROM_SIZE));
        Span<byte> rom = new(_sf2Rom, _sf2Pages * Native.ROM_SIZE);
        rom.Fill(0xFF);
        if (HasRsf3)
        {
            if (!OpenRsf3())
            {
                NativeMemory.Free(_sf2Rom);
                _sf2Rom = null;
                return;
            }
        }
        else
        {
            _settings.Symbiface2Roms?.AsSpan(0, Math.Min(_settings.Symbiface2Roms.Length, Symbiface2RomSize)).CopyTo(rom);
            _sf2Saved = rom.ToArray();
        }
        for (int i = 0; i < 256; i++)
            _sf2Map[i] = cpc->memmap_ROM[i];
        _sf2Enabled = true;
        _sf2Window = false;
        Symbiface2RomWindowActive = false;
        ApplySymbiface2Roms();
    }

    /// <summary>Start: the disk (the folder of the PC as a FAT32 volume), before the IDE of the X-Mass is set up.</summary>
    FolderFatDisk OpenSymbiface2Disk()
    {
        _sf2Disk?.Dispose();
        _sf2Disk = null;
        if (!HasSymbiface2)
            return null;
        try
        {
            _sf2Disk = new FolderFatDisk(_settings.Symbiface2Folder, _settings.Symbiface2DiskSize);
            _sf2Disk.Log += line => Symbiface2Log?.Invoke(line);
            if (_sf2Disk.LeftOut > 0)
                Symbiface2Log?.Invoke(Lang.F("Symbiface2.LeftOut", _sf2Disk.LeftOut));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Symbiface2Log?.Invoke(Lang.F("Symbiface2.NoFolder", _settings.Symbiface2Folder, ex.Message));
            _sf2Disk = null;
        }
        return _sf2Disk;
    }

    /// <summary>Reset of the CPC: the ROMs of the board seen again, no window at &amp;4000.</summary>
    void ResetSymbiface2()
    {
        if (!HasBoardRoms || _sf2Rom == null || NativeCPC == null)
            return;
        _sf2Enabled = true;
        _sf2Window = false;
        Symbiface2RomWindowActive = false;
        ApplySymbiface2Roms();
    }

    /// <summary>The upper ROMs: those of the board that are seen, in place of the ROMs of the CPC of the same numbers.</summary>
    void ApplySymbiface2Roms()
    {
        tNativeCPC* cpc = NativeCPC;
        uint mask = _settings.Symbiface2RomSlots;
        bool keepAmsdos = HasRsf3 ? _settings.Rsf3KeepAmsdos : _settings.Symbiface2KeepAmsdos;
        for (int i = 0; i < 256; i++)
        {
            int slot = i & (_sf2Pages - 1);
            bool held = _rsf3 != null ? _rsf3.IsEnabled(slot) && slot < 127 : (mask >> slot & 1) != 0;
            bool seen = _sf2Enabled && held && !(slot == 7 && keepAmsdos);
            cpc->memmap_ROM[i] = seen ? _sf2Rom + slot * Native.ROM_SIZE : _sf2Map[i];
        }
        // the ROM selected now follows
        uint page = cpc->GateArray->upper_ROM;
        byte* rom = cpc->memmap_ROM[page & 255];
        if (rom == null)
        {
            if (cpc->CPCModel >= 8 && cpc->CartridgePagesCount > 0)
                rom = cpc->CartridgePages[(page & 31) % cpc->CartridgePagesCount];
            else
                rom = cpc->pbROMhi;
        }
        cpc->pbExpansionROM = rom;
        if ((cpc->GateArray->ROM_config & 8) == 0 && rom != null)
            (&cpc->membank_read_0)[3] = rom;
    }

    /// <summary>Hook at the end of ga_memory_manager: the ROM selected by &amp;DFxx at &amp;4000-&amp;7FFF.</summary>
    internal static void OnSymbiface2RomWindow(tNativeCPC* cpc)
    {
        CpcMachine m = _running;
        if (m == null || !m._sf2Window || m._sf2Rom == null)
            return;
        byte* page = m._sf2Rom + m._sf2Page * Native.ROM_SIZE;
        (&cpc->membank_read_0)[1] = page;
        (&cpc->membank_write_0)[1] = page;
    }

    /// <summary>Write to a port (hook in z80_OUT_handler, before the engine): ROM number, ROMs hidden, window closed.</summary>
    void Symbiface2Out(ushort port, byte value)
    {
        if (port >> 8 == 0xDF)
        {
            _sf2Page = value & (_sf2Pages - 1);
            if (_sf2Window)
                OnSymbiface2RomWindow(NativeCPC);
        }
        else if (port == 0xFD11)
        {
            _sf2Enabled = false;
            ApplySymbiface2Roms();
        }
        else if (port == 0xFD17 && _sf2Window)
        {
            _sf2Window = false;
            Symbiface2RomWindowActive = false;
            Native.ga_memory_manager(NativeCPC);
            SaveSymbiface2RomsIfModified();
        }
    }

    /// <summary>Read of a port (hook in z80_IN_handler): ROMs shown, window opened.</summary>
    void Symbiface2In(ushort port)
    {
        if (port == 0xFD11 && !_sf2Enabled)
        {
            _sf2Enabled = true;
            ApplySymbiface2Roms();
        }
        else if (port == 0xFD17 && !_sf2Window)
        {
            _sf2Window = true;
            Symbiface2RomWindowActive = true;
            _sf2RomFrames = 0;
            OnSymbiface2RomWindow(NativeCPC);
        }
    }

    /// <summary>Each frame: the ROMs written into their file 2 s after the window opened (then every 2 s while it is
    /// open), the disk written back into its folder after 1 s without writing.</summary>
    void TickSymbiface2()
    {
        if (!HasBoardRoms)
            return;
        TickRsf3();
        if (_sf2Window && ++_sf2RomFrames >= 100)
        {
            _sf2RomFrames = 0;
            SaveSymbiface2RomsIfModified();
        }
        if (_sf2Disk != null && _sf2Disk.Modified && ++_sf2DiskFrames >= 50)
            WriteBackSymbiface2();
    }

    /// <summary>The disk was written (an IDE sector): its writing back waits for 1 s of quiet.</summary>
    void Symbiface2DiskWritten() => _sf2DiskFrames = 0;

    /// <summary>What the CPC wrote on the disk, into the folder of the PC now.</summary>
    public void WriteBackSymbiface2()
    {
        _sf2DiskFrames = 0;
        if (_sf2Disk == null)
            return;
        try
        {
            _sf2Disk.WriteBack();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Symbiface2Log?.Invoke("Symbiface II: " + ex.Message);
        }
    }

    /// <summary>The ROMs of the board into their file, when they changed.</summary>
    public void SaveSymbiface2RomsIfModified()
    {
        if (_rsf3 != null)
        {
            _rsf3.RomsWritten();
            _rsf3.SaveRoms();
            return;
        }
        if (_sf2Rom == null || _sf2Saved == null)
            return;
        ReadOnlySpan<byte> rom = new(_sf2Rom, Symbiface2RomSize);
        if (rom.SequenceEqual(_sf2Saved))
            return;
        _sf2Saved = rom.ToArray();
        _settings.Symbiface2Roms = _sf2Saved;
        if (string.IsNullOrEmpty(_settings.Symbiface2RomPath))
            return;
        try
        {
            string temp = _settings.Symbiface2RomPath + ".tmp";
            File.WriteAllBytes(temp, _sf2Saved);
            File.Move(temp, _settings.Symbiface2RomPath, overwrite: true);
            Symbiface2RomsSaved?.Invoke(null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Symbiface2RomsSaved?.Invoke(Lang.F("Symbiface2.CannotSaveRoms", ex.Message));
        }
    }

    /// <summary>Stop of the machine: the ROMs and the disk written, the memory given back.</summary>
    void CloseSymbiface2()
    {
        SaveSymbiface2RomsIfModified();
        CloseRsf3();
        _sf2Disk?.Dispose();
        _sf2Disk = null;
        Symbiface2RomWindowActive = false;
        if (_sf2Rom != null)
        {
            NativeMemory.Free(_sf2Rom);
            _sf2Rom = null;
        }
    }

    /// <summary>The 32 ROMs of the board as they are now (for the settings: what is in each one).</summary>
    public byte[] Symbiface2Roms() => _sf2Rom == null ? null : new ReadOnlySpan<byte>(_sf2Rom, _sf2Pages * Native.ROM_SIZE).ToArray();
}
