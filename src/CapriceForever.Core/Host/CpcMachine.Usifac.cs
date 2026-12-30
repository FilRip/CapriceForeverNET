// CapriceForever.Core - USIfAC II (ikonsgr), an option of the machine (Machine > Réglages): its ROM (built in, usually in
// slot 5) is served by the PIC of the board (UsifacBoard), which the engine calls for the reads of the CPU in that ROM
// and for the ports (hooks of tools/patches.py). Its USB key is a folder of the PC (Ch376Serial). The 765 FDC
// emulation of the board (|FDC: the DSK image chosen by |MG) puts the image in the drive A while it is on: the disk
// of the drive comes back after, the image is written again into its file when the CPC changes it.
using System;
using System.IO;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>A USIfAC II is plugged: the ports and the reads of its ROM go to it (hooks of tools/patches.py).</summary>
    internal static bool UsifacPortsActive;

    UsifacBoard _usifac;
    // the disk of the drive A while the image of the board is in it
    byte[] _usifacSavedDisk;
    string _usifacSavedName;
    bool _usifacSavedReadOnly, _usifacSavedModified, _usifacSavedPresent;
    DiskOriginal _usifacSavedOriginal;                // what the disk of the drive A is compared with
    string _usifacImage;                                // file of the image in the drive A, null: none

    /// <summary>The USIfAC II, null when there is none.</summary>
    public UsifacBoard Usifac => _usifac;

    /// <summary>Folder of the PC used as the USB key of the USIfAC II, null when there is none.</summary>
    public string UsifacFolder => _usifac?.Root;

    /// <summary>
    /// The USIfAC II (option of the machine) works when one of the upper ROMs is its ROM (first RSX name " USIFA"): the
    /// engine sends it the reads of the CPU in that slot.
    /// </summary>
    void SetupUsifac()
    {
        tNativeCPC* cpc = NativeCPC;
        RestoreUsifacDisk();
        _usifac?.Dispose();
        _usifac = null;
        UsifacPortsActive = false;
        Native.UsifacRomData = null;
        if (_settings.UsifacFolder == null)
            return;
        for (int i = 1; i < Native.NB_UPPER_ROMS && _usifac == null; i++)
        {
            byte* rom = cpc->memmap_ROM[i];
            if (rom != null && UsifacBoard.IsUsifacRom(new ReadOnlySpan<byte>(rom, Native.ROM_SIZE).ToArray()))
            {
                _usifac = new UsifacBoard(_settings.UsifacFolder, i, _settings.UsifacWifi, _settings.UsifacBluetooth);
                Native.UsifacRomData = rom;
            }
        }
        if (_usifac == null)
            return;
        _usifac.FdcChanged += UsifacFdcChanged;
        UsifacPortsActive = true;
    }

    /// <summary>
    /// Button of the board (Entrées > Changer de disquette de la USIfAC II): the next image chosen by |MG, |MG2, |MG3,
    /// |MG4 (after the 4th: the 1st) goes in the drive A when the FDC emulation is on. Returns the slot and its name,
    /// (0, null) when there is no other image (or no USIfAC II).
    /// </summary>
    public (int Slot, string Name) PressUsifacButton()
    {
        int slot = _usifac?.PressImageButton() ?? 0;
        return slot == 0 ? (0, null) : (slot, _usifac.ImageName);
    }

    /// <summary>Reset of the CPC: that of the board too (its reset button), which keeps the USB key, the images and the folder.</summary>
    void ResetUsifac()
    {
        _usifac?.Reset(false);
    }

    void DisposeUsifac()
    {
        RestoreUsifacDisk();
        _usifac?.Dispose();
        _usifac = null;
        UsifacPortsActive = false;
        Native.UsifacRomData = null;
    }

    /// <summary>Write to a port (hook in z80_OUT_handler): the value as the CPC gets it (ROM select in direct mode).</summary>
    internal static uint OnUsifacOut(ushort port, uint value)
    {
        CpcMachine m = _running;
        if (m?._usifac == null)
            return value;
        return m._usifac.Out(port, (byte)value);
    }

    /// <summary>Read of a port (hook in z80_IN_handler).</summary>
    internal static void OnUsifacIn(ushort port, byte* value, byte* update)
    {
        CpcMachine m = _running;
        if (m?._usifac == null || !m._usifac.In(port, out byte b))
            return;
        *value &= b;
        (*update)++;
    }

    /// <summary>Read of the CPU in the ROM of the board (hook in read_mem).</summary>
    internal static byte OnUsifacRead(uint address)
    {
        CpcMachine m = _running;
        return m?._usifac == null ? (byte)0xFF : m._usifac.ReadRom((int)address);
    }

    // ------------------------------------------------------------------ 765 FDC emulation
    void UsifacFdcChanged()
    {
        SaveUsifacImage();
        string path = _usifac.FdcEnabled ? _usifac.ImagePath() : null;
        if (path == null || !Ch376Serial.IsDskImage(path))
        {
            RestoreUsifacDisk();
            return;
        }
        if (_usifacImage == null)
        {
            // the disk of the drive A, to put back after
            _usifacSavedPresent = IsDiskInserted(DiskDrive.A);
            if (_usifacSavedPresent)
            {
                _usifacSavedDisk = GetDiskImage(DiskDrive.A, saved: false);
                _usifacSavedOriginal = _diskOriginal[(int)DiskDrive.A];
                _usifacSavedName = GetDiskName(DiskDrive.A);
                _usifacSavedReadOnly = IsDiskWriteProtected(DiskDrive.A);
                _usifacSavedModified = IsDiskModified(DiskDrive.A);
            }
        }
        try
        {
            InsertDiskCore(DiskDrive.A, File.ReadAllBytes(path), "USIfAC: " + Path.GetFileName(path), false);
            _usifacImage = path;
        }
        catch (Exception)
        {
            RestoreUsifacDisk();
        }
    }

    /// <summary>The image of the board written again into its file when the CPC changed it.</summary>
    void SaveUsifacImage()
    {
        if (_usifacImage == null || !IsDiskInserted(DiskDrive.A) || !IsDiskModified(DiskDrive.A))
            return;
        try
        {
            File.WriteAllBytes(_usifacImage, GetDiskImage(DiskDrive.A));
            GetDrive(DiskDrive.A)->altered = 0;
        }
        catch (Exception)
        {
        }
    }

    /// <summary>The disk of the drive A back in place of the image of the board.</summary>
    void RestoreUsifacDisk()
    {
        if (_usifacImage == null)
            return;
        SaveUsifacImage();
        _usifacImage = null;
        if (_usifacSavedPresent && _usifacSavedDisk != null)
        {
            _diskCarry = _usifacSavedOriginal;
            InsertDiskCore(DiskDrive.A, _usifacSavedDisk, _usifacSavedName, _usifacSavedReadOnly);
            if (_usifacSavedModified)
                GetDrive(DiskDrive.A)->altered = 1;
        }
        else
            EjectDiskCore(DiskDrive.A);
        _usifacSavedDisk = null;
        _usifacSavedPresent = false;
    }

    /// <summary>At each frame: the image of the board written again when the CPC changed it.</summary>
    void TickUsifac()
    {
        _usifac?.Tick();
        if (_usifacImage != null && FrameCount % 25 == 0)
            SaveUsifacImage();
    }
}
