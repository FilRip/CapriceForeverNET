// CapriceForever.Core - M4 Board (Duke, www.spinpoint.org): its ROM (M4ROM, usually in slot 6) talks to the board
// by the ports: the bytes of a command are written to &FE00 (DATAPORT; byte 0: size, bytes 1-2: command, then the
// data), a write to &FC00 (ACKPORT) runs it. The board answers in its own ROM, which it can write: the response at
// the address given at &FF02 of the ROM (&E800: byte 0 size, bytes 1-2 command, data from byte 3), the configuration
// kept until a power cycle at the address given at &FF04 (&F400, written by C_CONFIG).
// Step 1: the ROM starts (its configuration, the writes into the ROM); no SD card nor network yet: the commands of
// files answer "not found" / end of directory.
using System;
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    // commands (m4cmds.i of the ROM)
    const ushort M4Open = 0x4301, M4Read = 0x4302, M4Write = 0x4303, M4Close = 0x4304, M4Seek = 0x4305, M4ReadDir = 0x4306,
        M4Eof = 0x4307, M4Cd = 0x4308, M4Free = 0x4309, M4Ftell = 0x430A, M4ReadSector = 0x430B, M4EraseFile = 0x430E,
        M4Rename = 0x430F, M4MakeDir = 0x4310, M4Fsize = 0x4311, M4Read2 = 0x4312, M4GetPath = 0x4313, M4Fstat = 0x4316,
        M4Write2 = 0x431B, M4HttpGet = 0x4320, M4SetNetwork = 0x4321, M4NetStat = 0x4323, M4Time = 0x4324,
        M4DirSetArgs = 0x4325, M4Version = 0x4326, M4Upgrade = 0x4327, M4CopyFile = 0x432A, M4NetRssi = 0x4337,
        M4GetNetwork = 0x433B, M4RomCopy = 0x43FC, M4RomWrite = 0x43FD, M4Config = 0x43FE;

    const int M4ResponseMax = 0xC00;                // &E800-&F3FF

    /// <summary>An M4 Board is plugged: the writes to the ports are looked at by the engine (hook of tools/patches.py).</summary>
    internal static bool M4PortsActive;

    int _m4Slot = -1;                               // slot of the M4 ROM (-1: no M4 Board)
    byte[] _m4RomImage;                             // the ROM as loaded (the board writes into its copy)
    readonly List<byte> _m4Command = [];            // bytes written to DATAPORT since the last command

    /// <summary>Slot of the ROM of the M4 Board, -1 when there is none.</summary>
    public int M4RomSlot => _m4Slot;

    /// <summary>Commands run by the M4 Board since the start (tests, monitoring).</summary>
    public int M4Commands { get; private set; }

    /// <summary>
    /// The M4 Board is there when one of the upper ROMs is the M4 ROM (its first RSX name is "M4 BOARD"); its slot is
    /// kept, with a copy of the ROM to restore it at the next reset (the configuration of the board is lost).
    /// </summary>
    void SetupM4()
    {
        tNativeCPC* cpc = NativeCPC;
        _m4Slot = -1;
        _m4RomImage = null;
        for (int i = 1; i < Native.NB_UPPER_ROMS && _m4Slot < 0; i++)
        {
            byte* rom = cpc->memmap_ROM[i];
            if (rom != null && IsM4Rom(rom))
                _m4Slot = i;
        }
        if (_m4Slot >= 0)
            _m4RomImage = new ReadOnlySpan<byte>(cpc->memmap_ROM[_m4Slot], Native.ROM_SIZE).ToArray();
        M4PortsActive = _m4Slot >= 0;
        _m4Command.Clear();
    }

    /// <summary>A background ROM (type 1) whose name (first RSX name) is "M4 BOARD".</summary>
    static bool IsM4Rom(byte* rom)
    {
        if (rom[0] != 1)
            return false;
        int names = (rom[4] | rom[5] << 8) - 0xC000;
        if (names < 0 || names > Native.ROM_SIZE - 8)
            return false;
        const string name = "M4 BOARD";
        for (int i = 0; i < name.Length; i++)
            if ((rom[names + i] & 0x7F) != name[i])
                return false;
        return (rom[names + name.Length - 1] & 0x80) != 0;
    }

    /// <summary>Reset of the CPC: the ROM of the board as loaded (its configuration is that of a power on).</summary>
    void ResetM4()
    {
        _m4Command.Clear();
        if (_m4Slot < 0 || _m4RomImage == null || NativeCPC->memmap_ROM[_m4Slot] == null)
            return;
        _m4RomImage.AsSpan().CopyTo(new Span<byte>(NativeCPC->memmap_ROM[_m4Slot], Native.ROM_SIZE));
    }

    /// <summary>Write to a port (hook in z80_OUT_handler): DATAPORT (&amp;FExx) adds a byte, ACKPORT (&amp;FCxx) runs the command.</summary>
    internal static void OnM4Out(ushort port, byte value)
    {
        CpcMachine m = _running;
        if (m == null || m._m4Slot < 0)
            return;
        switch (port >> 8)
        {
            case 0xFE:
                // the ports &FE80-&FE81 are those of the Albireo
                if (m.NativeCPC->UseAlbireo != 0 && (port & 0xFE) == 0x80)
                    return;
                if (m._m4Command.Count < 0x1000)
                    m._m4Command.Add(value);
                break;
            case 0xFC:
                m.RunM4Command();
                m._m4Command.Clear();
                break;
        }
    }

    // ------------------------------------------------------------------ the ROM of the board
    byte* M4Rom => NativeCPC->memmap_ROM[_m4Slot];

    /// <summary>Address (in the ROM, &amp;C000-&amp;FFFF) given by the table of the ROM at &amp;FF00 + <paramref name="entry"/>.</summary>
    int M4TableAddress(int entry)
    {
        byte* rom = M4Rom;
        return rom[0x3F00 + entry] | rom[0x3F01 + entry] << 8;
    }

    void M4RomPoke(int address, byte value)
    {
        int offset = address - 0xC000;
        if (offset >= 0 && offset < Native.ROM_SIZE)
            M4Rom[offset] = value;
    }

    byte M4RomPeek(int address)
    {
        int offset = address - 0xC000;
        return offset >= 0 && offset < Native.ROM_SIZE ? M4Rom[offset] : (byte)0xFF;
    }

    /// <summary>The response of a command, in the ROM: size, command, data.</summary>
    void M4Respond(ushort command, ReadOnlySpan<byte> data)
    {
        int length = Math.Min(data.Length, M4ResponseMax - 3);
        int address = M4TableAddress(2);
        M4RomPoke(address, (byte)Math.Min(2 + length, 255));
        M4RomPoke(address + 1, (byte)command);
        M4RomPoke(address + 2, (byte)(command >> 8));
        for (int i = 0; i < length; i++)
            M4RomPoke(address + 3 + i, data[i]);
    }

    /// <summary>A response made of a byte then a text (zero terminated).</summary>
    void M4RespondText(ushort command, string text, int first = -1)
    {
        List<byte> data = [];
        if (first >= 0)
            data.Add((byte)first);
        data.AddRange(Encoding.ASCII.GetBytes(text));
        data.Add(0);
        M4Respond(command, [.. data]);
    }

    // ------------------------------------------------------------------ commands
    void RunM4Command()
    {
        List<byte> c = _m4Command;
        if (c.Count < 3)
            return;
        M4Commands++;
        ushort command = (ushort)(c[1] | c[2] << 8);
        // the data: after the command, as many bytes as given by the size (byte 0; some writes give 0 there)
        int size = c[0] >= 2 && c[0] + 1 <= c.Count ? c[0] - 2 : c.Count - 3;
        byte[] data = c.GetRange(3, size).ToArray();
        switch (command)
        {
            case M4Config:
                // data[0]: offset in the configuration, then the bytes
                if (data.Length > 0)
                {
                    int config = M4TableAddress(4);
                    for (int i = 1; i < data.Length; i++)
                        M4RomPoke(config + data[0] + i - 1, data[i]);
                }
                break;
            case M4RomWrite:
                // address (2), size (2), ROM (0: the M4 ROM, 255: the NMI ROM, not there), then the bytes
                if (data.Length >= 5 && data[4] != 255)
                {
                    int address = data[0] | data[1] << 8;
                    int length = Math.Min(data[2] | data[3] << 8, data.Length - 5);
                    if (address < 0xC000)
                        address += 0xC000;
                    for (int i = 0; i < length; i++)
                        M4RomPoke(address + i, data[5 + i]);
                }
                break;
            case M4RomCopy:
                // destination (2), source ROM (1), source (2), destination ROM (1), size (2): inside the M4 ROM
                if (data.Length >= 8)
                {
                    int dest = data[0] | data[1] << 8;
                    int src = data[3] | data[4] << 8;
                    int length = data[6] | data[7] << 8;
                    byte[] bytes = new byte[length];
                    for (int i = 0; i < length; i++)
                        bytes[i] = M4RomPeek(src + i);
                    for (int i = 0; i < length; i++)
                        M4RomPoke(dest + i, bytes[i]);
                }
                break;
            case M4Open:
                // no SD card yet: fd 255, FR_NO_FILE
                M4Respond(command, [0xFF, 4]);
                break;
            case M4Close:
                // no file open: 255 (the ROM counts these at the start, its second shows "M4 Board v2.0.6")
                M4Respond(command, [0xFF]);
                break;
            case M4Read:
            case M4Read2:
                // error, nothing read (READ2: result 20 = end of file, size 0)
                M4Respond(command, command == M4Read ? [1] : [20, 0, 0]);
                break;
            case M4Write:
            case M4Write2:
            case M4Seek:
                M4Respond(command, [1]);
                break;
            case M4Eof:
                M4Respond(command, [1]);
                break;
            case M4Ftell:
            case M4Fsize:
                M4Respond(command, [0, 0, 0, 0]);
                break;
            case M4ReadDir:
                // end of the directory: no data
                M4Respond(command, []);
                break;
            case M4DirSetArgs:
                M4Respond(command, [0]);
                break;
            case M4GetPath:
                M4RespondText(command, "/");
                break;
            case M4Free:
                M4RespondText(command, "\r\n0K free\r\n");
                break;
            case M4Cd:
                M4Respond(command, [0xFF]);
                break;
            case M4Version:
                M4RespondText(command, "Caprice Forever M4 emulation (no SD card)\r\n");
                break;
            case M4Time:
                M4RespondText(command, DateTime.Now.ToString("HH:mm:ss yyyy-MM-dd") + "\r\n");
                break;
            case M4NetStat:
                {
                    // a text, then the status: 0 idle (no network)
                    List<byte> text = [.. Encoding.ASCII.GetBytes("WiFi off\r\n"), 0, 0];
                    M4Respond(command, [.. text]);
                    break;
                }
            case M4NetRssi:
                M4Respond(command, [31]);
                break;
            case M4EraseFile:
            case M4Rename:
            case M4MakeDir:
            case M4CopyFile:
            case M4Fstat:
            case M4ReadSector:
                M4RespondText(command, "No SD card.\r\n", 1);
                break;
            case M4HttpGet:
            case M4SetNetwork:
            case M4Upgrade:
            case M4GetNetwork:
                M4RespondText(command, "No network.\r\n");
                break;
            default:
                M4Respond(command, [0xFF]);
                break;
        }
    }
}
