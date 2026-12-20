// Le Hacker (Duchet Computers) / Hackit (Siren Software): a sideways ROM (foreground, like BASIC) with an on/off
// switch and a red button that resets the CPC. Switched on, its ROM answers as upper ROM 0 in place of BASIC: at
// the reset the firmware starts it instead of BASIC, and the RAM (a reset does not clear it on a real CPC: only the
// firmware puts its own variables back) still holds the program that was running, to look at, change or save.
// Its BASIC command selects ROM 1: no ROM there, the BASIC of the CPC answers (pbROMhi).
// Here: the red button (End key) switches the Hacker on and resets the CPC with its RAM; a reset of the user
// (F5...) switches it off, BASIC is back. The ROM is a file of the user, not built into the emulator.
using System.Runtime.InteropServices;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    byte* _hackerRom;           // the ROM of the Hacker while it is switched on
    byte* _rom0BeforeHacker;    // upper ROM 0 before (BASIC, or the X-Mem)
    bool _hackerOn;

    /// <summary>Le Hacker is connected (its ROM was given).</summary>
    public bool HasHacker => _settings.HackerROM != null;

    /// <summary>Le Hacker is switched on (its ROM in place of BASIC, until a reset of the user).</summary>
    public bool HackerOn => _hackerOn;

    /// <summary>The red button of Le Hacker: the CPC restarts on the Hacker, its RAM kept.</summary>
    public uint PressHackerButton() => HasHacker ? Guarded(PressHackerButtonCore) : 0;

    uint PressHackerButtonCore()
    {
        RewindClear();       // its buffers change: the states kept no longer fit
        tNativeCPC* cpc = NativeCPC;
        if (cpc == null)
            return 0;
        if (_hackerRom == null)
        {
            _hackerRom = (byte*)NativeMemory.AllocZeroed((nuint)Native.ROM_SIZE);
            Copy(_settings.HackerROM, _hackerRom);
        }
        if (!_hackerOn)
        {
            _rom0BeforeHacker = cpc->memmap_ROM[0];
            cpc->memmap_ROM[0] = _hackerRom;
            _hackerOn = true;
        }
        // the reset of the engine clears the RAM: what it held is put back
        int size = (int)cpc->ram_size * 1024;
        byte[] ram = new byte[size];
        Marshal.Copy((nint)cpc->pbRAM, ram, 0, size);
        uint err = ResetMachine();
        Marshal.Copy(ram, 0, (nint)cpc->pbRAM, size);
        cpc->pbExpansionROM = cpc->memmap_ROM[0];
        return err;
    }

    /// <summary>Le Hacker switched off: upper ROM 0 is BASIC again.</summary>
    void HackerOff()
    {
        RewindClear();       // its buffers change: the states kept no longer fit
        if (!_hackerOn)
            return;
        _hackerOn = false;
        tNativeCPC* cpc = NativeCPC;
        if (cpc != null && cpc->memmap_ROM[0] == _hackerRom)
            cpc->memmap_ROM[0] = _rom0BeforeHacker;
    }

    void FreeHacker()
    {
        HackerOff();
        if (_hackerRom != null)
        {
            NativeMemory.Free(_hackerRom);
            _hackerRom = null;
        }
    }
}
