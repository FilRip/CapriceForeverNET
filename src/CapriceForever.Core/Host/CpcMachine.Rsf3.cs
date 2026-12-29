// CapriceForever.Core - The RSF3 / Symbiface 3 (TMTlogic) in the machine: its ARM (Rsf3Card) on &FD40-&FD4F, its 128
// ROMs on &DFxx (the code of the ROMs of the Symbiface II, CpcMachine.Symbiface2.cs, with 128 pages), its 2 MB of RAM
// (the extended expansion, port &78xx-&7Fxx, its blocks 4-7 being the blocks 0-3 again), its compatibility with the
// Symbiface II (mouse &FD10, clock &FD14-&FD15, ROMs &FD11 and &FD17), its USB mouse (the mouse of the PC).
using System;
using System.IO;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    Rsf3Card _rsf3;
    bool _rsf3Reset;
    int _rsf3MouseX = -1, _rsf3MouseY = -1;

    /// <summary>A RSF3 is plugged (option of the machine).</summary>
    public bool HasRsf3 => _settings.Rsf3UsbFolder != null;

    /// <summary>What the RSF3 did (ROMs written, files of its USB stick written back) or why it could not.</summary>
    public event Action<string> Rsf3Log;

    /// <summary>Start (from SetupSymbiface2, its 128 ROMs allocated): the board, its ROM table loaded into them.</summary>
    bool OpenRsf3()
    {
        _rsf3?.Dispose();
        _rsf3 = null;
        try
        {
            tNativeCPC* cpc = NativeCPC;
            _rsf3 = new Rsf3Card(_sf2Rom, _settings.Rsf3UsbFolder, _settings.Rsf3SdFolder, _settings.Rsf3UsbDiskSize, _settings.Rsf3Network, _settings.Rsf3NetworkCard)
            {
                // its RAM: the extended expansion, after the 64 KB of the CPC
                ReadRam = a => _settings.Rsf3Ram && a >= 0 && a < 2 * 1024 * 1024 ? NativeCPC->pbRAM[65536 + a] : (byte)0,
                WriteRam = (a, v) =>
                {
                    if (_settings.Rsf3Ram && a >= 0 && a < 2 * 1024 * 1024)
                        NativeCPC->pbRAM[65536 + a] = v;
                },
            };
            _rsf3.Log += line => Rsf3Log?.Invoke(line);
            // a ROM switched on or off is seen or no longer seen from the next reset (the firmware looks at the ROMs
            // then; switching off now the ROM that runs, as |ROMSET from that ROM, would make the CPC run into nothing)
            _rsf3.ResetRequested += () => _rsf3Reset = true;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Rsf3Log?.Invoke(Lang.F("Rsf3.NoFolder", ex.Message));
            _rsf3 = null;
            return false;
        }
    }

    /// <summary>Each frame: the board (USB stick written back, ROMs saved), the reset asked by F72,0.</summary>
    void TickRsf3()
    {
        if (_rsf3 == null)
            return;
        _rsf3.Tick();
        if (_rsf3Reset)
        {
            _rsf3Reset = false;
            Reset();
        }
    }

    /// <summary>Stop of the machine: ROMs and USB stick written, network closed.</summary>
    void CloseRsf3()
    {
        _rsf3?.Dispose();
        _rsf3 = null;
    }

    /// <summary>The mouse of the PC moved (pixels of the CPC screen): the moves for the USB mouse of the RSF3.</summary>
    void Rsf3MouseMove(int x, int y)
    {
        if (_rsf3 == null)
            return;
        if (_rsf3MouseX >= 0)
            _rsf3.MouseMoved(x - _rsf3MouseX, y - _rsf3MouseY);
        _rsf3MouseX = x;
        _rsf3MouseY = y;
    }

    /// <summary>The mouse left the screen: the next move starts from where it comes back.</summary>
    void Rsf3MouseLeave() => _rsf3MouseX = _rsf3MouseY = -1;

    /// <summary>A button of the mouse of the PC: bit 0 left, bit 1 middle, bit 2 right (as F79).</summary>
    void Rsf3MouseButton(CpcMouseButton button, bool pressed)
    {
        if (_rsf3 == null)
            return;
        int bit = button switch
        {
            CpcMouseButton.Middle => 2,
            CpcMouseButton.Right => 4,
            _ => 1,
        };
        _rsf3Buttons = (byte)(pressed ? _rsf3Buttons | bit : _rsf3Buttons & ~bit);
        _rsf3.MouseButtons(_rsf3Buttons);
    }

    byte _rsf3Buttons;
}
