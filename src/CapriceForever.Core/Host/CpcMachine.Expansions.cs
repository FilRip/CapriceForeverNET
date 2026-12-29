// CapriceForever.Core - X-Mem, X-Mass and Albireo, the parts of TEmulator.cpp around the engine:
//   X-Mem   (USE_XMEM)    : 512 Ko of flash (32 ROMs) + 512 Ko of RAM; the flash file is written again when the CPC
//                           programs the flash (TEmulator::LoadXMEMROM, SaveXMEMROM, UpdateXMEMROM);
//   X-Mass  (USE_XMASS)   : IDE interface; the sectors are read and written in the image file (TEmulator::Execute);
//   Albireo (USE_ALBIREO) : USB interface (CH376); the USB key is a folder of the PC (AlbireoHost).
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    // ------------------------------------------------------------------ X-Mem
    /// <summary>The flash of the X-Mem (512 Ko in the context of the engine), null without X-Mem.</summary>
    byte* XMemFlash => NativeCPC != null && NativeCPC->UseXMEM != 0 ? NativeCPC->pbXMEMROM : null;

    /// <summary>X-Mem present.</summary>
    public bool HasXMem => XMemFlash != null;

    int _xmemDirtyFrames;

    /// <summary>The flash was written and saved in its file (or the saving failed: message).</summary>
    public event Action<string> XMemSaved;

    /// <summary>TEmulator::Start (USE_XMEM): flash content, chip identity (Winbond or SST), writable.</summary>
    void SetupXMem(tNativeCPC* cpc)
    {
        if (_settings.XMemRom == null)
            return;
        cpc->pbXMEMROM = _context + Native.CONTEXT_OFFSET_XMEMROM;
        Span<byte> flash = new(cpc->pbXMEMROM, Native.XMEM_ROM_SIZE);
        flash.Fill(0xFF);
        _settings.XMemRom.AsSpan(0, Math.Min(_settings.XMemRom.Length, Native.XMEM_ROM_SIZE)).CopyTo(flash);
        cpc->XMEM_writable = 1;
        cpc->XMEM_SST = (byte)(_settings.XMemSST ? 1 : 0);
        cpc->XMEM_modified = 0;
        // identity of the chip, read by the programs that write the flash
        cpc->pbXMEMID = _context + Native.CONTEXT_OFFSET_XMEMID;
        cpc->pbXMEMID[0] = (byte)(_settings.XMemSST ? 0xBF : 0xDA);
        cpc->pbXMEMID[1] = (byte)(_settings.XMemSST ? 0xB7 : 0x46);
    }

    /// <summary>The flash changed: saved after 2 s without change (and at the reset, at the stop of the machine).</summary>
    void TickXMem()
    {
        TickXMass();
        TickSymbiface2();
        if (XMemFlash == null || NativeCPC->XMEM_modified == 0)
        {
            _xmemDirtyFrames = 0;
            return;
        }
        if (++_xmemDirtyFrames >= 100)
            SaveXMemIfModified();
    }

    /// <summary>TEmulator::UpdateXMEMROM: the modified flash written in its file (without asking, as in quiet mode).</summary>
    public void SaveXMemIfModified()
    {
        byte* flash = XMemFlash;
        if (flash == null || NativeCPC->XMEM_modified == 0)
            return;
        NativeCPC->XMEM_modified = 0;
        _xmemDirtyFrames = 0;
        if (string.IsNullOrEmpty(_settings.XMemPath))
            return;
        try
        {
            byte[] data = new ReadOnlySpan<byte>(flash, Native.XMEM_ROM_SIZE).ToArray();
            string temp = _settings.XMemPath + ".tmp";
            File.WriteAllBytes(temp, data);
            File.Move(temp, _settings.XMemPath, overwrite: true);
            _settings.XMemRom = data;
            XMemSaved?.Invoke(null);
        }
        catch (Exception ex)
        {
            XMemSaved?.Invoke(Lang.F("Expansions.XMemCannotSave", ex.Message));
        }
    }

    // ------------------------------------------------------------------ X-Mass
    FileStream _xmass;
    byte* _ideCache;

    /// <summary>Size of the image of the X-Mass (sectors of 512 bytes) and its geometry, as reported to the CPC.</summary>
    public static (uint Cylinders, uint Heads, uint Sectors) XMassGeometry(long size)
    {
        long sectors = size / Native.IDE_DOM_512M_SECTOR_SIZE;
        if (sectors == (long)Native.IDE_DOM_128M_NB_CYLINDERS * Native.IDE_DOM_128M_NB_HEADS * Native.IDE_DOM_128M_NB_SECTORS)
            return (Native.IDE_DOM_128M_NB_CYLINDERS, Native.IDE_DOM_128M_NB_HEADS, Native.IDE_DOM_128M_NB_SECTORS);
        if (sectors == (long)Native.IDE_DOM_512M_NB_CYLINDERS * Native.IDE_DOM_512M_NB_HEADS * Native.IDE_DOM_512M_NB_SECTORS)
            return (Native.IDE_DOM_512M_NB_CYLINDERS, Native.IDE_DOM_512M_NB_HEADS, Native.IDE_DOM_512M_NB_SECTORS);
        // another size: 16 heads, 63 sectors per track
        return ((uint)Math.Clamp(sectors / (16 * 63), 1, 65535), 16, 63);
    }

    /// <summary>TEmulator::Start (USE_XMASS): the disk image, its size, the sector buffer of the IDE.</summary>
    void SetupXMass(tNativeCPC* cpc)
    {
        if (_settings.XMassPath == null && _settings.Symbiface2Folder == null)
            return;
        tIDE* ide = cpc->IDE;
        ide->sector_size = (uint)Native.IDE_DOM_512M_SECTOR_SIZE;
        ide->nb_sectors = 0;
        // Symbiface II: its disk is a folder of the PC
        if (_settings.Symbiface2Folder != null)
        {
            FolderFatDisk disk = OpenSymbiface2Disk();
            if (disk != null)
            {
                ide->nb_sectors = (uint)(disk.Length / ide->sector_size);
                (ide->nb_cylinders, ide->nb_heads, ide->nb_sectors_per_cylinder) = XMassGeometry(disk.Length);
            }
            _ideCache = (byte*)NativeMemory.AllocZeroed(ide->sector_size);
            ide->cacheP = _ideCache;
            ide->end_cacheP = _ideCache + ide->sector_size;
            return;
        }
        try
        {
            _xmass = new FileStream(_settings.XMassPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            ide->nb_sectors = (uint)Math.Min(_xmass.Length / ide->sector_size, uint.MaxValue);
            (uint c, uint h, uint s) = XMassGeometry(_xmass.Length);
            ide->nb_cylinders = c;
            ide->nb_heads = h;
            ide->nb_sectors_per_cylinder = s;
        }
        catch (Exception)
        {
            _xmass = null;
        }       // no image: every access ends in error, as in the original
        _ideCache = (byte*)NativeMemory.AllocZeroed(ide->sector_size);
        ide->cacheP = _ideCache;
        ide->end_cacheP = _ideCache + ide->sector_size;
    }

    /// <summary>X-Mass present.</summary>
    public bool HasXMass => NativeCPC != null && NativeCPC->UseXMass != 0;

    /// <summary>Activity of the X-Mass (for the status bar): 0 none, 1 reading, 2 writing (IDEDisplayRead / Write).</summary>
    public int XMassActivity { get; private set; }

    /// <summary>TFormMain: the icon of the X-Mass shown some frames after each access (DisplayIDERead / Write).</summary>
    void TickXMass()
    {
        if (!HasXMass)
            return;
        tIDE* ide = NativeCPC->IDE;
        // kept half a second, so that the status bar (refreshed twice per second) shows it
        if (ide->display_write_frames > 0)
        {
            ide->display_write_frames--;
            XMassActivity = 2;
            _xmassHold = 25;
        }
        else if (ide->display_read_frames > 0)
        {
            ide->display_read_frames--;
            if (_xmassHold == 0 || XMassActivity != 2)
                XMassActivity = 1;
            _xmassHold = Math.Max(_xmassHold, 25);
        }
        else if (_xmassHold > 0 && --_xmassHold == 0)
            XMassActivity = 0;
    }

    int _xmassHold;

    /// <summary>TEmulator::Execute (USE_XMASS): the sector asked by the engine read or written in the image.</summary>
    void ServiceIde(tNativeCPC* cpc)
    {
        tIDE* ide = cpc->IDE;
        if (_sf2Disk != null)
        {
            ServiceSymbiface2Ide(cpc, ide);
            return;
        }
        if (_xmass == null)
        {
            Native.Engine_IDESetError(cpc);
            return;
        }
        try
        {
            Span<byte> buffer = new(ide->cacheP, (int)ide->sector_size);
            if (ide->read_count != 0)
            {
                _xmass.Position = ide->read_address;
                if (_xmass.Read(buffer) == buffer.Length)
                    Native.Engine_IDEResumeReadOperation(cpc);
                else
                    Native.Engine_IDESetError(cpc);
            }
            else if (ide->write_count != 0)
            {
                _xmass.Position = ide->write_address;
                _xmass.Write(buffer);
                Native.Engine_IDEResumeWriteOperation(cpc);
            }
        }
        catch (Exception)
        {
            Native.Engine_IDESetError(cpc);
        }
    }

    /// <summary>The sector asked by the engine read or written on the disk of the Symbiface II (its folder).</summary>
    void ServiceSymbiface2Ide(tNativeCPC* cpc, tIDE* ide)
    {
        Span<byte> buffer = new(ide->cacheP, (int)ide->sector_size);
        try
        {
            if (ide->read_count != 0)
            {
                if (ide->read_address + buffer.Length > _sf2Disk.Length)
                {
                    Native.Engine_IDESetError(cpc);
                    return;
                }
                _sf2Disk.Read(ide->read_address, buffer);
                Native.Engine_IDEResumeReadOperation(cpc);
            }
            else if (ide->write_count != 0)
            {
                if (ide->write_address + buffer.Length > _sf2Disk.Length)
                {
                    Native.Engine_IDESetError(cpc);
                    return;
                }
                _sf2Disk.Write(ide->write_address, buffer);
                Symbiface2DiskWritten();
                Native.Engine_IDEResumeWriteOperation(cpc);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Native.Engine_IDESetError(cpc);
        }
    }

    // ------------------------------------------------------------------ Albireo
    AlbireoHost _albireo;

    /// <summary>Albireo present.</summary>
    public bool HasAlbireo => _albireo != null;
    public bool HasM4 => _m4Sd != null;

    /// <summary>Folder of the PC seen as the USB key of the Albireo.</summary>
    public string AlbireoFolder => _albireo?.Root;

    void SetupAlbireo()
    {
        _albireo?.Dispose();
        _albireo = null;
        if (_settings.AlbireoFolder == null)
            return;
        _albireo = new AlbireoHost(_settings.AlbireoFolder);
        _albireo.Log += line => AlbireoLog?.Invoke(line);
    }

    /// <summary>Operations of the Albireo, line by line, while <see cref="AlbireoMonitor"/> is on (emulation thread).</summary>
    public event Action<string> AlbireoLog;

    /// <summary>Monitoring of the Albireo (TFormAlbireo): the commands of the CPC and the operations on the files.</summary>
    public bool AlbireoMonitor
    {
        get => NativeCPC != null && NativeCPC->albireo_event_capture != 0;
        set
        {
            if (NativeCPC == null)
                return;
            NativeCPC->albireo_event_capture = value ? 1u : 0u;
            if (_albireo != null)
                _albireo.Monitor = value;
            ClearAlbireoSignals(NativeCPC->Albireo);
        }
    }

    /// <summary>Monitoring of every command and byte of the CPC, not only the operations on the files.</summary>
    public bool AlbireoVerbose
    {
        get => _albireo?.Verbose == true;
        set
        {
            if (_albireo != null)
                _albireo.Verbose = value;
        }
    }

    /// <summary>After each run of the engine: X-Mass sector, Albireo operation, monitoring.</summary>
    void ServiceExpansions()
    {
        tNativeCPC* cpc = NativeCPC;
        if (cpc->UseXMass != 0 && cpc->IDE->connected != 0 && Native.Engine_IDEIsFileOperationRequested(cpc) != 0)
            ServiceIde(cpc);
        if (_albireo == null)
            return;
        tAlbireo* albireo = cpc->Albireo;
        if (cpc->albireo_event_capture != 0 && albireo->signal_updated != 0)
        {
            _albireo.Signals(albireo);
            ClearAlbireoSignals(albireo);
        }
        if (albireo->connected != 0 && albireo->ch376_busy != 0)
            _albireo.Execute(albireo);
    }

    /// <summary>TEmulator::SetAlbireoModified(false).</summary>
    static void ClearAlbireoSignals(tAlbireo* a)
    {
        a->signal_updated = 0;
        a->signal_read_status = 0;
        a->signal_read_data = 0;
        a->signal_read_data_finished = 0;
        a->signal_write_command = 0;
        a->signal_write_data = 0;
        a->signal_write_data_finished = 0;
        a->signal_finish_operation = 0;
    }

    void CloseExpansions()
    {
        _xmass?.Dispose();
        _xmass = null;
        CloseSymbiface2();
        if (_ideCache != null)
        {
            NativeMemory.Free(_ideCache);
            _ideCache = null;
        }
        _albireo?.Dispose();
        _albireo = null;
    }
}
