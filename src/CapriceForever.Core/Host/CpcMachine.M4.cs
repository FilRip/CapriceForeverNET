// CapriceForever.Core - M4 Board (Duke, www.spinpoint.org), an option of the machine (Machine > Réglages): its ROM
// (M4ROM, put by the user in the list of the ROMs, usually in slot 6) talks to the board by the ports: the bytes of a
// command are written to &FE00 (DATAPORT; byte 0: size, bytes 1-2: command, then the data), a write to &FC00
// (ACKPORT) runs it. The board answers in its own ROM, which it can write: the response at the address given at &FF02
// of the ROM (&E800: byte 0 size, bytes 1-2 command, data from byte 3), the configuration kept until a power cycle at
// the address given at &FF04 (&F400, written by C_CONFIG). Its micro SD card is a folder of the PC (M4SdCard), its
// network that of the PC (M4Network): the table of the sockets (sock_info, address given at &FF06) is written at each
// frame and each command.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    // commands (m4cmds.i of the ROM)
    const ushort M4Open = 0x4301, M4Read = 0x4302, M4Write = 0x4303, M4Close = 0x4304, M4Seek = 0x4305, M4ReadDir = 0x4306,
        M4Eof = 0x4307, M4Cd = 0x4308, M4Free = 0x4309, M4Ftell = 0x430A, M4ReadSector = 0x430B, M4WriteSector = 0x430C,
        M4EraseFile = 0x430E,
        M4Rename = 0x430F, M4MakeDir = 0x4310, M4Fsize = 0x4311, M4Read2 = 0x4312, M4GetPath = 0x4313, M4Fstat = 0x4316,
        M4SnaFlat = 0x4317, M4RomsOff = 0x4318, M4Write2 = 0x431B, M4Off = 0x4322, M4RomsUpdate = 0x432B, M4HttpGet = 0x4320, M4SetNetwork = 0x4321, M4NetStat = 0x4323, M4Time = 0x4324,
        M4DirSetArgs = 0x4325, M4Version = 0x4326, M4Upgrade = 0x4327, M4CopyFile = 0x432A, M4NetRssi = 0x4337,
        M4GetNetwork = 0x433B, M4DskExtract = 0x4330, M4HttpGetMem = 0x4328, M4CopyBuf = 0x4329,
        M4NetSocket = 0x4331, M4NetConnect = 0x4332, M4NetClose = 0x4333, M4NetSend = 0x4334, M4NetRecv = 0x4335,
        M4NetHostIp = 0x4336, M4NetBind = 0x4338, M4NetListen = 0x4339, M4NetAccept = 0x433A, M4WifiPower = 0x433C,
        M4CtrBoot = 0x432E, M4CtrUpload = 0x432F, M4RomCopy = 0x43FC, M4RomWrite = 0x43FD, M4Config = 0x43FE;

    const int M4CartridgeMax = 512 * 1024;           // |CTRUP: 256 KB, 512 KB with the romboard set to 16 ROMs

    const int M4ResponseMax = 0xC00;                // &E800-&F3FF

    /// <summary>An M4 Board is plugged: the writes to the ports are looked at by the engine (hook of tools/patches.py).</summary>
    internal static bool M4PortsActive;

    int _m4Slot = -1;                               // slot of the M4 ROM (-1: no M4 Board)
    M4SdCard _m4Sd;                                 // its micro SD card
    M4Network _m4Net;                               // its network
    byte[] _m4RomImage;                             // the ROM as loaded (the board writes into its copy)
    readonly List<byte> _m4Command = [];            // bytes written to DATAPORT since the last command
    string _m4CartridgeRequest;                     // |CTR: the cartridge to start (taken by the window)
    bool _m4SnaRomPending;                          // |SNA: the upper ROM of the snapshot to select at its start
    byte* _m4RomData;                               // the M4 ROM (its place in the upper ROMs, also when switched off)
    bool _m4Off;                                    // |M4ROMOFF: the M4 ROM off until the next power on
    int _m4RomsOffExcept = -1;                      // |ROMSOFF: the ROMs off but this one (255: none), -1: not asked
    bool _m4ResetRequest;                           // |M4ROMOFF, |ROMSOFF: the CPC to reset (at the end of the frame)
    bool _m4SoftReset;                              // reset asked by the board: its state is kept

    const int M4RomSlots = 32, M4RomConfigHeader = 32, M4RomConfigEntry = 33;

    /// <summary>Slot of the ROM of the M4 Board, -1 when there is none.</summary>
    public int M4RomSlot => _m4Slot;

    /// <summary>Commands run by the M4 Board since the start (tests, monitoring).</summary>
    public int M4Commands { get; private set; }

    /// <summary>Folder of the PC used as the micro SD card of the M4 Board, null when there is no M4 Board.</summary>
    public string M4Folder => _m4Sd?.Root;

    /// <summary>
    /// The M4 Board (option of the machine) works when one of the upper ROMs is the M4 ROM (its first RSX name is
    /// "M4 BOARD"); its slot is kept, with a copy of the ROM to restore it at the next reset (the configuration of the
    /// board is lost).
    /// </summary>
    void SetupM4()
    {
        tNativeCPC* cpc = NativeCPC;
        _m4Slot = -1;
        _m4RomImage = null;
        _m4Sd?.Dispose();
        _m4Sd = null;
        _m4Net?.Dispose();
        _m4Net = null;
        M4PortsActive = false;
        if (_settings.M4Folder == null)
            return;
        for (int i = 1; i < Native.NB_UPPER_ROMS && _m4Slot < 0; i++)
        {
            byte* rom = cpc->memmap_ROM[i];
            if (rom != null && IsM4Rom(rom))
                _m4Slot = i;
        }
        if (_m4Slot >= 0)
        {
            _m4RomData = cpc->memmap_ROM[_m4Slot];
            _m4RomImage = new ReadOnlySpan<byte>(_m4RomData, Native.ROM_SIZE).ToArray();
        }
        M4PortsActive = _m4Slot >= 0;
        _m4Command.Clear();
        if (_m4Slot < 0)
            return;
        _m4Sd = new M4SdCard(_settings.M4Folder);
        _m4Net = new M4Network(_settings.M4Network);
        _m4Off = false;
        _m4RomsOffExcept = -1;
        CreateM4RomFiles();
        ApplyM4Roms();
    }

    /// <summary>The ROM of the M4 Board: a background ROM (type 1) whose name (first RSX name) is "M4 BOARD".</summary>
    public static bool IsM4Rom(byte[] rom)
    {
        if (rom == null || rom.Length < Native.ROM_SIZE)
            return false;
        fixed (byte* p = rom)
            return IsM4Rom(p);
    }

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
        _m4SnaRomPending = false;
        _m4Sd?.Reset();
        _m4Net?.Reset();
        if (_m4Slot < 0 || _m4RomImage == null)
            return;
        // a power on (not a reset asked by the board): the M4 ROM as loaded, its ROMs all on
        if (!_m4SoftReset)
        {
            _m4RomImage.AsSpan().CopyTo(new Span<byte>(_m4RomData, Native.ROM_SIZE));
            _m4Off = false;
            _m4RomsOffExcept = -1;
        }
        ApplyM4Roms();
    }

    // ------------------------------------------------------------------ ROMs of the board
    // The ROMs flashed in the board (|ROMUP, |ROMSET, |ROMUPD) are kept on its SD card as the real board does:
    // m4/romslots.bin (32 ROMs of 16 KB) and m4/romconfig.bin (32 bytes, then for each slot its flag, 0 off, 1 on,
    // 2 uploaded and to flash by |ROMUPD, and its name, 32 bytes). They take the place of the ROMs of the machine in
    // their slots (not the M4 ROM). |M4ROMOFF switches the M4 ROM off, |ROMSOFF all the ROMs but one (and the 7,
    // AMSDOS of the CPC), until the next power on (Réinitialiser).

    string M4RomSlotsFile => Path.Combine(_m4Sd.Root, "m4", "romslots.bin");
    string M4RomConfigFile => Path.Combine(_m4Sd.Root, "m4", "romconfig.bin");

    /// <summary>The files of the ROMs of the board, made empty if they are not there (|ROMUP opens them).</summary>
    void CreateM4RomFiles()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(M4RomSlotsFile));
            if (!File.Exists(M4RomSlotsFile))
                File.WriteAllBytes(M4RomSlotsFile, new byte[M4RomSlots * Native.ROM_SIZE]);
            if (!File.Exists(M4RomConfigFile))
                File.WriteAllBytes(M4RomConfigFile, new byte[M4RomConfigHeader + M4RomSlots * M4RomConfigEntry]);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>The flags of the ROMs of the board (32), from m4/romconfig.bin.</summary>
    byte[] ReadM4RomFlags()
    {
        byte[] flags = new byte[M4RomSlots];
        try
        {
            byte[] config = File.ReadAllBytes(M4RomConfigFile);
            for (int i = 0; i < M4RomSlots; i++)
            {
                int o = M4RomConfigHeader + i * M4RomConfigEntry;
                if (o < config.Length)
                    flags[i] = config[o];
            }
        }
        catch (Exception)
        {
        }
        return flags;
    }

    /// <summary>
    /// The upper ROMs: those of the machine, those flashed in the board (flag 1) in their place, the M4 ROM, and what
    /// |M4ROMOFF and |ROMSOFF switched off.
    /// </summary>
    void ApplyM4Roms()
    {
        tNativeCPC* cpc = NativeCPC;
        if (_m4Slot < 0 || XMemFlash != null)
            return;
        byte* upper = _context + Native.CONTEXT_OFFSET_UPPERROM;
        byte[][] roms = _settings.UpperROMs ?? new byte[Native.NB_UPPER_ROMS][];
        byte[] flags = ReadM4RomFlags();
        byte[] slots = null;
        try
        {
            if (flags.Any(f => f == 1))
                slots = File.ReadAllBytes(M4RomSlotsFile);
        }
        catch (Exception)
        {
        }
        for (int i = 1; i < Native.NB_UPPER_ROMS; i++)
        {
            if (i == _m4Slot)
            {
                cpc->memmap_ROM[i] = _m4Off ? null : _m4RomData;
                continue;
            }
            byte* place = upper + i * Native.ROM_SIZE;
            if (i < M4RomSlots && flags[i] == 1 && slots != null && slots.Length >= (i + 1) * Native.ROM_SIZE)
            {
                new ReadOnlySpan<byte>(slots, i * Native.ROM_SIZE, Native.ROM_SIZE).CopyTo(new Span<byte>(place, Native.ROM_SIZE));
                cpc->memmap_ROM[i] = place;
            }
            else if (i < roms.Length && roms[i] != null)
            {
                Copy(roms[i], place);
                cpc->memmap_ROM[i] = place;
            }
            else
                cpc->memmap_ROM[i] = null;
            // |ROMSOFF: all off but one, and the AMSDOS of the CPC (not a ROM of the board)
            if (_m4RomsOffExcept >= 0 && i != _m4RomsOffExcept && i != 7)
                cpc->memmap_ROM[i] = null;
        }
        if (_m4RomsOffExcept >= 0 && _m4RomsOffExcept != _m4Slot)
            cpc->memmap_ROM[_m4Slot] = null;
    }

    /// <summary>|ROMUPD: the ROMs uploaded (flag 2) flashed (flag 1), in their slots at once.</summary>
    void UpdateM4Roms()
    {
        try
        {
            byte[] config = File.ReadAllBytes(M4RomConfigFile);
            for (int i = 0; i < M4RomSlots; i++)
            {
                int o = M4RomConfigHeader + i * M4RomConfigEntry;
                if (o < config.Length && config[o] == 2)
                    config[o] = 1;
            }
            File.WriteAllBytes(M4RomConfigFile, config);
        }
        catch (Exception)
        {
        }
        ApplyM4Roms();
    }

    /// <summary>Write to a port (hook in z80_OUT_handler): DATAPORT (&amp;FExx) adds a byte, ACKPORT (&amp;FCxx) runs the command.</summary>
    internal static void OnM4Out(ushort port, byte value)
    {
        CpcMachine m = _running;
        if (m == null || m._m4Slot < 0)
            return;
        // |SNA: the jump into the snapshot (its first instruction sets the ROMs of the gate array)
        if (m._m4SnaRomPending && (port & 0xC000) == 0x4000 && (value & 0xC0) == 0x80)
        {
            m._m4SnaRomPending = false;
            m.StartM4Sna();
        }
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

    /// <summary>
    /// |CTR asked to start the cartridge flashed by |CTRUP: its file (in the folder m4 of the SD card), given once
    /// (the window inserts it as a cartridge: the machine restarts on it); null when nothing is asked.
    /// </summary>
    public string TakeM4CartridgeRequest() => Interlocked.Exchange(ref _m4CartridgeRequest, null);

    /// <summary>|CTRUP: a cartridge of the SD card (.CPR or plain binary) copied into the "flash" of the board.</summary>
    string M4UploadCartridge(string name)
    {
        string file = _m4Sd.FindFile(name);
        if (file == null)
            return $"{name} not found.\r\n";
        try
        {
            byte[] data = File.ReadAllBytes(file);
            if (data.Length > M4CartridgeMax)
                return "Cartridge too big (max. 512KB).\r\n";
            byte[][] pages = Cartridge.Read(data);
            Directory.CreateDirectory(Path.GetDirectoryName(_m4Sd.CartridgeFile));
            File.WriteAllBytes(_m4Sd.CartridgeFile, data);
            return $"Cartridge uploaded ({pages.Length * 16}KB). |CTR to start it.\r\n";
        }
        catch (Exception ex)
        {
            return ex.Message + "\r\n";
        }
    }

    /// <summary>The M4 Board closed (end of the machine): its files and sockets.</summary>
    void CloseM4()
    {
        _m4Sd?.Dispose();
        _m4Sd = null;
        _m4Net?.Dispose();
        _m4Net = null;
    }

    /// <summary>At each frame: the table of the sockets in the ROM (connections and receptions run in the background).</summary>
    void TickM4()
    {
        if (_m4Net != null && _m4Slot >= 0)
            WriteM4Sockets();
        // |M4ROMOFF, |ROMSOFF: the reset of the CPC, the state of the board kept
        if (_m4ResetRequest)
        {
            _m4ResetRequest = false;
            _m4SoftReset = true;
            ResetMachine();
            _m4SoftReset = false;
        }
    }

    void WriteM4Sockets()
    {
        int address = M4TableAddress(6);
        byte[] table = _m4Net.SocketTable();
        for (int i = 0; i < table.Length; i++)
            M4RomPoke(address + i, table[i]);
    }

    /// <summary>
    /// |SNA: the jump of the ROM into the snapshot (sna_jumper, &amp;FFF0: OUT (C),C to the gate array, POP AF, LD SP,
    /// LD BC, EI or DI, JP) finished at once, when its OUT is made: the rest of the jump is read from the M4 ROM, which
    /// may no more be there when the snapshot has the upper ROM enabled. The upper ROM of the snapshot is then
    /// selected (the M4 ROM was selected until there): a snapshot taken in a ROM (BASIC...) goes on in it.
    /// </summary>
    void StartM4Sna()
    {
        tZ80* z = NativeCPC->Z80;
        const int jumper = 0xFFF0;
        if (M4RomPeek(jumper + 3) == 0x31 && M4RomPeek(jumper + 6) == 0x01 && M4RomPeek(jumper + 10) == 0xC3)
        {
            z->Regs.AF.UShort.l = (ushort)(M4RomPeek(jumper + 13) | M4RomPeek(jumper + 14) << 8);
            z->Regs.SP.UShort.l = (ushort)(M4RomPeek(jumper + 4) | M4RomPeek(jumper + 5) << 8);
            z->Regs.BC.UShort.l = (ushort)(M4RomPeek(jumper + 7) | M4RomPeek(jumper + 8) << 8);
            byte interrupts = M4RomPeek(jumper + 9) == 0xFB ? (byte)1 : (byte)0;
            z->Regs.IFF1 = interrupts;
            z->Regs.IFF2 = interrupts;
            z->Regs.PC.UShort.l = (ushort)(M4RomPeek(jumper + 11) | M4RomPeek(jumper + 12) << 8);
        }
        SelectM4SnaRom();
    }

    /// <summary>
    /// The upper ROM of the snapshot loaded by |SNA (byte &amp;55 of its header, kept by the ROM at snamem, address
    /// given at &amp;FF0E), selected as by an OUT on &amp;DFxx (the gate array then uses it).
    /// </summary>
    void SelectM4SnaRom()
    {
        tNativeCPC* cpc = NativeCPC;
        uint rom = M4RomPeek(M4TableAddress(0x0E) + 0x55);
        tGateArray* ga = cpc->GateArray;
        if (cpc->CPCModel >= 8)
        {
            uint page = rom == 7 ? 3u : rom >= 128 ? rom & 31 : 1u;
            ga->upper_ROM = page;
            if (cpc->memmap_ROM[rom & 31] != null && rom < 32)
                cpc->pbExpansionROM = cpc->memmap_ROM[rom];
            else if (cpc->CartridgePagesCount > 0)
                cpc->pbExpansionROM = cpc->CartridgePages[page % cpc->CartridgePagesCount];
        }
        else
        {
            ga->upper_ROM = rom;
            cpc->pbExpansionROM = rom < 32 && cpc->memmap_ROM[rom] != null ? cpc->memmap_ROM[rom] : cpc->pbROMhi;
        }
    }

    // ------------------------------------------------------------------ the ROM of the board
    byte* M4Rom => _m4RomData;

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

    /// <summary>
    /// A text of the data (ASCII, up to its 0). |SNA sends 3 bytes more than its name, taken in the memory after it:
    /// a name ends also at a control character or a quote (never in a file name).
    /// </summary>
    static string M4String(byte[] data, int start)
    {
        if (start < 0 || start >= data.Length)
            return "";
        int end = Array.IndexOf(data, (byte)0, start);
        string text = Encoding.ASCII.GetString(data, start, (end < 0 ? data.Length : end) - start);
        int stop = text.IndexOfAny(['"', .. Enumerable.Range(1, 31).Select(c => (char)c)]);
        return stop < 0 ? text : text[..stop];
    }

    /// <summary>The result of a change: 0, or 1 and the error to show.</summary>
    void M4Result(ushort command, string error)
    {
        if (error == null)
            M4Respond(command, [0]);
        else
            M4RespondText(command, error + "\r\n", 1);
    }

    // ------------------------------------------------------------------ commands
    void RunM4Command()
    {
        List<byte> c = _m4Command;
        if (c.Count < 3 || _m4Sd == null)
            return;
        M4Commands++;
        ushort command = (ushort)(c[1] | c[2] << 8);
        // the data: all the bytes after the command (the size in byte 0 is not always given: 0 from some writes)
        byte[] data = c.GetRange(3, c.Count - 3).ToArray();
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
                    // |SNA writes its jump into the snapshot (15 bytes at sna_jumper, &FFF0)
                    _m4SnaRomPending = address == 0xFFF0 && length == 15;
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
                {
                    // mode (FatFs), name: number of the file, result
                    (byte fd, byte result) = data.Length > 0 ? _m4Sd.Open(data[0], M4String(data, 1)) : ((byte)0xFF, M4SdCard.FrNoFile);
                    M4Respond(command, [fd, result]);
                    break;
                }
            case M4Close:
                // 255 when the file is not open (the ROM counts these at the start, its second shows "M4 Board v2.0.6")
                M4Respond(command, [data.Length > 0 ? _m4Sd.Close(data[0]) : (byte)0xFF]);
                break;
            case M4Read:
                {
                    // file, size: result, the bytes
                    byte[] bytes = data.Length >= 3 ? _m4Sd.Read(data[0], Math.Min(data[1] | data[2] << 8, 0x800)) : null;
                    M4Respond(command, bytes == null ? [M4SdCard.FrDiskErr] : [M4SdCard.FrOk, .. bytes]);
                    break;
                }
            case M4Read2:
                {
                    // file, size: result (20: end of the file reached), size read (2), 2 bytes, the bytes
                    byte[] bytes = data.Length >= 3 ? _m4Sd.Read(data[0], Math.Min(data[1] | data[2] << 8, 0x800)) : null;
                    bytes ??= [];
                    bool end = bytes.Length < (data.Length >= 3 ? data[1] | data[2] << 8 : 1) || _m4Sd.AtEnd(data.Length > 0 ? data[0] : 0);
                    M4Respond(command, [(byte)(end ? 20 : 0), (byte)bytes.Length, (byte)(bytes.Length >> 8), 0, 0, .. bytes]);
                    break;
                }
            case M4Write:
                // file, the bytes
                M4Respond(command, [data.Length > 0 ? _m4Sd.Write(data[0], data.AsSpan(1)) : M4SdCard.FrDiskErr]);
                break;
            case M4Write2:
                {
                    // file, size (2), the bytes
                    int length = data.Length >= 3 ? Math.Min(data[1] | data[2] << 8, data.Length - 3) : 0;
                    M4Respond(command, [data.Length >= 3 ? _m4Sd.Write(data[0], data.AsSpan(3, length)) : M4SdCard.FrDiskErr]);
                    break;
                }
            case M4Seek:
                // file, offset (4)
                M4Respond(command, [data.Length >= 5 ? _m4Sd.Seek(data[0], (long)(uint)(data[1] | data[2] << 8 | data[3] << 16 | data[4] << 24)) : M4SdCard.FrDiskErr]);
                break;
            case M4Eof:
                M4Respond(command, [(byte)(_m4Sd.AtEnd(data.Length > 0 ? data[0] : 1) ? 1 : 0)]);
                break;
            case M4Ftell:
            case M4Fsize:
                {
                    long value = command == M4Ftell ? _m4Sd.Tell(data.Length > 0 ? data[0] : 1) : _m4Sd.Size(data.Length > 0 ? data[0] : 1);
                    M4Respond(command, [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)]);
                    break;
                }
            case M4DirSetArgs:
                // a folder or a mask (|DIR,"*.BAS"), or nothing
                _m4Sd.SetDirectoryArguments(M4String(data, 0));
                M4Respond(command, [0]);
                break;
            case M4ReadDir:
                {
                    // an entry; at the end, no data. A byte given: the length of the names (|LS)
                    byte[] entry = _m4Sd.ReadDirectory(data.Length > 0 ? data[0] : null);
                    M4Respond(command, entry ?? []);
                    break;
                }
            case M4GetPath:
                M4RespondText(command, _m4Sd.CurrentPath);
                break;
            case M4Free:
                M4RespondText(command, _m4Sd.FreeText());
                break;
            case M4Cd:
                M4Respond(command, [(byte)(_m4Sd.ChangeDirectory(M4String(data, 0)) ? 0 : 0xFF)]);
                break;
            case M4EraseFile:
                M4Result(command, _m4Sd.Erase(M4String(data, 0)));
                break;
            case M4MakeDir:
                M4Result(command, _m4Sd.MakeDirectory(M4String(data, 0)));
                break;
            case M4Rename:
            case M4CopyFile:
                {
                    // two names, one after the other
                    string first = M4String(data, 0);
                    string second = M4String(data, Array.IndexOf(data, (byte)0) + 1);
                    M4Result(command, command == M4Rename ? _m4Sd.Rename(first, second) : _m4Sd.Copy(first, second));
                    break;
                }
            case M4Fstat:
                {
                    // result, 22 bytes (date, size, attributes: not given), the long name
                    string name = _m4Sd.LongName(M4String(data, 0));
                    if (name == null)
                        M4RespondText(command, "File not found.\r\n", M4SdCard.FrNoFile);
                    else
                        M4Respond(command, [M4SdCard.FrOk, .. new byte[22], .. Encoding.ASCII.GetBytes(name), 0]);
                    break;
                }
            case M4ReadSector:
                {
                    // track, sector, drive (not used): result, the 512 bytes (of the DSK entered by |CD)
                    byte[] sector = data.Length >= 2 ? _m4Sd.ReadSector(data[0], data[1]) : null;
                    M4Respond(command, sector == null ? [1, .. new byte[512]] : [0, .. sector]);
                    break;
                }
            case M4WriteSector:
                // track, sector, drive (not used), the 512 bytes
                M4Respond(command, [(byte)(data.Length >= 3 && _m4Sd.WriteSector(data[0], data[1], data[3..]) ? 0 : 1)]);
                break;
            case M4SnaFlat:
                // |SNA of a compressed snapshot: the file becomes its flat memory, its size in KB
                M4Respond(command, [_m4Sd.FlattenSnapshot(data.Length > 0 ? data[0] : 0)]);
                break;
            case M4RomsUpdate:
                UpdateM4Roms();
                M4Respond(command, [0]);
                break;
            case M4Off:
                // |M4ROMOFF: the M4 ROM off, the CPC reset (the ROM does not wait for an answer)
                _m4Off = true;
                _m4ResetRequest = true;
                M4Respond(command, [0]);
                break;
            case M4RomsOff:
                // |ROMSOFF[,rom,reset]: all the ROMs off but one (255: none), reset (1) or not (0)
                _m4RomsOffExcept = data.Length > 0 ? data[0] : 255;
                if (data.Length < 2 || data[1] != 0)
                    _m4ResetRequest = true;
                else
                    ApplyM4Roms();
                M4Respond(command, [0]);
                break;
            case M4CtrUpload:
                M4RespondText(command, M4UploadCartridge(M4String(data, 0)));
                break;
            case M4CtrBoot:
                // the cartridge flashed: started by the window (the machine restarts on it)
                if (File.Exists(_m4Sd.CartridgeFile))
                    _m4CartridgeRequest = _m4Sd.CartridgeFile;
                M4Respond(command, [0]);
                break;
            case M4DskExtract:
                {
                    // two names (the image, the folder): a line by call, 0 while there are more
                    string first = M4String(data, 0);
                    string second = M4String(data, Array.IndexOf(data, (byte)0) + 1);
                    (byte status, string text) = _m4Sd.ExtractNext(first, second);
                    M4RespondText(command, text, status);
                    break;
                }
            case M4Version:
                M4RespondText(command, "Caprice Forever M4 emulation (SD card: folder of the PC, network of the PC)\r\n");
                break;
            case M4Time:
                M4RespondText(command, DateTime.Now.ToString("HH:mm:ss yyyy-MM-dd") + "\r\n");
                break;
            case M4NetStat:
                M4Respond(command, _m4Net.NetStat());
                break;
            case M4NetRssi:
                // signal strength (31: no network)
                M4Respond(command, [50]);
                break;
            case M4GetNetwork:
                M4Respond(command, _m4Net.GetNetwork());
                break;
            case M4SetNetwork:
            case M4WifiPower:
                // the network is that of the PC: nothing to set
                M4Respond(command, [0]);
                break;
            case M4Upgrade:
                M4RespondText(command, "No firmware upgrade in the emulator.\r\n");
                break;
            case M4HttpGet:
                M4RespondText(command, _m4Net.HttpGet(M4String(data, 0), _m4Sd.CurrentFolder));
                break;
            case M4HttpGetMem:
                {
                    // size (2), url: size downloaded (kept for C_COPYBUF)
                    int got = data.Length >= 2 ? _m4Net.HttpGetMem(M4String(data, 2), data[0] | data[1] << 8) : 0;
                    M4Respond(command, [(byte)got, (byte)(got >> 8)]);
                    break;
                }
            case M4CopyBuf:
                // offset (2), size (2): the bytes
                M4Respond(command, data.Length >= 4 ? _m4Net.CopyBuffer(data[0] | data[1] << 8, data[2] | data[3] << 8) : []);
                break;
            case M4NetSocket:
                M4Respond(command, [data.Length >= 2 ? _m4Net.NewSocket(data[1]) : (byte)0xFF]);
                break;
            case M4NetConnect:
                M4Respond(command, [data.Length > 0 ? _m4Net.Connect(data[0], data) : (byte)0xFF]);
                break;
            case M4NetClose:
                M4Respond(command, [data.Length > 0 ? _m4Net.Close(data[0]) : (byte)0xFF]);
                break;
            case M4NetSend:
                {
                    // socket, size (2), the bytes
                    int length = data.Length >= 3 ? Math.Min(data[1] | data[2] << 8, data.Length - 3) : 0;
                    M4Respond(command, [data.Length >= 3 ? _m4Net.Send(data[0], data.AsSpan(3, length)) : (byte)0xFF]);
                    break;
                }
            case M4NetRecv:
                M4Respond(command, data.Length >= 3 ? _m4Net.Receive(data[0], data[1] | data[2] << 8) : [0xFF]);
                break;
            case M4NetHostIp:
                M4Respond(command, [_m4Net.LookUp(M4String(data, 0))]);
                break;
            case M4NetBind:
                M4Respond(command, [data.Length > 0 ? _m4Net.Bind(data[0], data) : (byte)0xFF]);
                break;
            case M4NetListen:
                M4Respond(command, [data.Length > 0 ? _m4Net.Listen(data[0]) : (byte)0xFF]);
                break;
            case M4NetAccept:
                M4Respond(command, [data.Length > 0 ? _m4Net.Accept(data[0]) : (byte)0xFF]);
                break;
            default:
                M4Respond(command, [0xFF]);
                break;
        }
        if (_m4Net != null)
            WriteM4Sockets();
    }
}
