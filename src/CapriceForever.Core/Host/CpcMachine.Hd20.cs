// CapriceForever.Core - The Dobbertin HD20 (option of the machine, Réglages de la machine > Stockage): its SASI
// controller on the ports &FBE0-&FBE4 (Hd20Drive.cs), its disc an image file. The ROM X-DDOS 2.10 (in an upper ROM)
// drives it. With a Symbiface 3 and no HD20 chosen, the image HD20\HD20_01.IMG of its USB stick is used, as the
// HD20 mode of the real board.
using System;
using System.IO;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    internal static bool Hd20PortsActive;
    Hd20Drive _hd20;
    int _hd20Hold;

    /// <summary>The HD20 of the machine (null: none).</summary>
    public Hd20Drive Hd20 => _hd20;

    public bool HasHd20 => _hd20 != null;

    /// <summary>Activity of the HD20 (for the status bar): 0 none, 1 reading, 2 writing.</summary>
    public int Hd20Activity { get; private set; }

    /// <summary>Why the image of the HD20 could not be opened (null: no error).</summary>
    public string Hd20Error { get; private set; }

    void SetupHd20()
    {
        _hd20?.Dispose();
        _hd20 = null;
        Hd20Error = null;
        if (_settings.Hd20Path != null)
        {
            try
            {
                _hd20 = new Hd20Drive(_settings.Hd20Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Hd20Error = ex.Message;
            }
        }
        Hd20PortsActive = _hd20 != null;
    }

    /// <summary>Reset of the CPC: the controller back to bus free.</summary>
    void ResetHd20() => _hd20?.Reset();

    /// <summary>Every frame: the light of the disc kept half a second after an access (the status bar).</summary>
    void TickHd20()
    {
        if (_hd20 == null)
            return;
        if (_hd20.Activity != 0)
        {
            Hd20Activity = _hd20.Activity == 2 || (Hd20Activity == 2 && _hd20Hold > 0) ? 2 : 1;
            _hd20.Activity = 0;
            _hd20Hold = 25;
        }
        else if (_hd20Hold > 0 && --_hd20Hold == 0)
            Hd20Activity = 0;
    }

    void DisposeHd20()
    {
        _hd20?.Dispose();
        _hd20 = null;
        Hd20PortsActive = false;
    }

    /// <summary>Write to a port (hook in z80_OUT_handler).</summary>
    internal static void OnHd20Out(ushort port, byte value)
    {
        if (Hd20Drive.HandlesPort(port))
            _running?._hd20?.Out(port, value);
    }

    /// <summary>Read of a port (hook in z80_IN_handler).</summary>
    internal static void OnHd20In(ushort port, byte* value, byte* update)
    {
        if (!Hd20Drive.HandlesPort(port) || _running?._hd20 is not Hd20Drive drive)
            return;
        *value &= drive.In(port);
        (*update)++;
    }

    /// <summary>The image of the HD20 of a Symbiface 3 (HD20\HD20_01.IMG on its USB stick), null when absent.</summary>
    public static string Rsf3Hd20Image(string usbFolder)
    {
        if (string.IsNullOrEmpty(usbFolder))
            return null;
        string path = Path.Combine(usbFolder, "HD20", "HD20_01.IMG");
        if (File.Exists(path))
            return path;
        // the case of the names of the stick (a Linux file system)
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(usbFolder))
                if (string.Equals(Path.GetFileName(dir), "HD20", StringComparison.OrdinalIgnoreCase))
                    foreach (string file in Directory.EnumerateFiles(dir))
                        if (string.Equals(Path.GetFileName(file), "HD20_01.IMG", StringComparison.OrdinalIgnoreCase))
                            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return null;
    }
}
