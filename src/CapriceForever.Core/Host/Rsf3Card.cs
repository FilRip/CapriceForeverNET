// CapriceForever.Core - The RSF3 / Symbiface 3 of TMTlogic as the CPC sees it through &FD40-&FD4F: the ARM of the board
// (here this class) gets a function number on &FD41 and its parameters in buffers (OUT &FD41,n with n from 0 to 7
// empties the buffer written on &FD42+n), answers 0 (done) or 2 (error, F72,4 gives its number) on &FD41 and leaves its
// answer in the buffer read on &FD42 (on &FD43 for the sectors, on &FD49 for the Wi-Fi). Done after the manual of the
// board (functions 20 mouse, 47-49 files, 51-55 sectors of the USB stick, 62-67 ROMs and RAM, 70-72 system,
// 90 Wi-Fi, 100-111 clock, 125 measures); the audio, the TFT, the FTP and TMTNET answer as a board without them.
//   USB stick: a folder of the PC (a FAT32 volume for the sectors, FolderFatDisk; its files for the functions 47-49);
//   SD card: another folder, with the ROM table CPC/ROMTABLE/BANKnnn/ROMnnn.BIN (ROMnnn.TXT their names, BANKNAME.TXT)
//   loaded at the start, as the board does; ROMs changed by the CPC are written back into it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed unsafe class Rsf3Card : IDisposable
{
    public const int RomCount = 128;
    public const int RomSize = 16384;
    const int RamSize = 2 * 1024 * 1024;

    // the 8 buffers (ports &FD42-&FD49): what the CPC wrote, what it reads
    readonly List<byte>[] _write = [.. Enumerable.Range(0, 8).Select(_ => new List<byte>())];
    readonly byte[][] _read = new byte[8][];
    readonly int[] _readAt = new int[8];
    byte _status, _echo;
    int _error;

    readonly byte* _roms;
    readonly bool[] _enabled = new bool[RomCount];
    readonly byte[] _array = new byte[0x10000];         // the work array of the ROM functions
    readonly byte[][] _saved = new byte[RomCount][];     // the ROMs as last written into the ROM table
    bool _romsTouched;
    readonly byte[] _cubeMemory = new byte[256];
    readonly byte[] _rtcRegisters = new byte[256];
    readonly byte[] _iniBits = new byte[32];
    TimeSpan _clockOffset;
    string _rtcUser = "";
    int _bank;
    bool _sf2Enabled = true, _amdrum;

    readonly string _usb, _sd;
    readonly FolderFatDisk _usbDisk;
    bool _usbProtected;
    readonly Rsf3Network _net;

    // files (functions 47-49)
    string _readPath = "", _writePath = "";
    FileStream _loading, _saving;
    List<string> _dir;
    int _dirAt;

    // mouse (function 20): moves since the last reading, buttons
    int _mouseDx, _mouseDy, _mouseWheel;
    byte _mouseButtons;

    /// <summary>The ROMs seen by the CPC changed (F62,3, F62,11, a ROM put in an empty place): seen so at the next reset.</summary>
    public event Action RomsChanged;

    /// <summary>F72,0: the reset line of the CPC.</summary>
    public event Action ResetRequested;

    /// <summary>What the board did that the user may want to know (ROMs written, errors of the folders).</summary>
    public event Action<string> Log;

    /// <summary>Reads a byte of the extended RAM of the board (0 to 2 MB), for F72,14 and F62,13.</summary>
    public Func<int, byte> ReadRam { get; init; }

    /// <summary>Writes a byte of the extended RAM of the board.</summary>
    public Action<int, byte> WriteRam { get; init; }

    /// <summary>The ROM <paramref name="n"/> is seen by the CPC (a ROM loaded, not disabled).</summary>
    public bool IsEnabled(int n) => n >= 0 && n < RomCount && _enabled[n];

    /// <summary>The compatibility with the Symbiface II (its mouse, clock and ROM ports) is on (F72,23).</summary>
    public bool Sf2Enabled => _sf2Enabled;

    /// <summary>The USB stick as a disk (for the writing back of its folder).</summary>
    public FolderFatDisk UsbDisk => _usbDisk;

    /// <summary>
    /// The board: its ROMs in <paramref name="roms"/> (128 x 16 KB, owned by the machine), its USB stick and SD card
    /// in two folders of the PC, the network of the PC when <paramref name="online"/> (by the card
    /// <paramref name="networkCard"/>, null for the one of the system).
    /// </summary>
    public Rsf3Card(byte* roms, string usbFolder, string sdFolder, long usbSize, bool online, string networkCard = null)
    {
        _roms = roms;
        _usb = Path.GetFullPath(usbFolder);
        _sd = Path.GetFullPath(sdFolder);
        Directory.CreateDirectory(_usb);
        Directory.CreateDirectory(_sd);
        _usbDisk = new FolderFatDisk(_usb, usbSize, "RSF3 USB");
        _usbDisk.Log += line => Log?.Invoke(line.Replace("Symbiface II", "RSF3"));
        _net = new Rsf3Network { Online = online, Card = networkCard };
        _bank = ReadStartupBank();
        LoadBank(_bank);
    }

    // ------------------------------------------------------------------ ports

    /// <summary>OUT on &amp;FD40-&amp;FD4F.</summary>
    public void Out(ushort port, byte value)
    {
        switch (port)
        {
            case 0xFD41:
                if (value < 8)
                {
                    _write[value].Clear();
                    _readAt[value] = 0;
                }
                else
                    Run(value);
                break;
            case >= 0xFD42 and <= 0xFD49:
                _write[port - 0xFD42].Add(value);
                break;
            case 0xFD4F:
                _echo = value;
                break;
        }
    }

    /// <summary>IN on &amp;FD40-&amp;FD4F.</summary>
    public byte In(ushort port)
    {
        switch (port)
        {
            case 0xFD41:
                return _status;
            case 0xFD42 or 0xFD43 or 0xFD44 or 0xFD49:
                return Next(port - 0xFD42);
            case >= 0xFD45 and <= 0xFD48:
                return _net.Read(port - 0xFD45);
            case 0xFD4E:
                return _net.Status();
            case 0xFD4F:
                return _echo;
            default:
                return 0;
        }
    }

    byte Next(int buffer)
    {
        byte[] b = _read[buffer];
        if (b == null || _readAt[buffer] >= b.Length)
            return 0;
        return b[_readAt[buffer]++];
    }

    /// <summary>The answer of a function, read from the start of a buffer.</summary>
    void Answer(int buffer, IEnumerable<byte> bytes)
    {
        _read[buffer] = bytes as byte[] ?? bytes.ToArray();
        _readAt[buffer] = 0;
    }

    void Answer(IEnumerable<byte> bytes) => Answer(0, bytes);

    static byte[] Text(string s, bool zero = true) => zero ? [.. Encoding.Latin1.GetBytes(s), 0] : Encoding.Latin1.GetBytes(s);

    void Fail(int error)
    {
        _error = error;
        _status = 2;
    }

    /// <summary>The bytes written in a buffer after its first ones.</summary>
    static string StringAt(List<byte> b, int from) =>
        from >= b.Count ? "" : Encoding.Latin1.GetString([.. b.Skip(from).TakeWhile(c => c != 0)]);

    static byte At(List<byte> b, int i) => i < b.Count ? b[i] : (byte)0;

    // ------------------------------------------------------------------ functions

    void Run(byte function)
    {
        _status = 0;
        List<byte> p = _write[0];
        try
        {
            switch (function)
            {
                case 20:
                    Mouse();
                    break;
                case 21:
                    Answer(Text("--"));
                    break;
                case >= 40 and <= 42:
                    Answer([]);                                // audio: nothing to do without its chip
                    break;
                case 47:
                    Files(p);
                    break;
                case 48:
                    ReadFileData();
                    break;
                case 49:
                    WriteFileData(p);
                    break;
                case 51:
                    ReadSectors();
                    break;
                case 52:
                    _usbProtected = At(_write[2], 0) != 0xAA;
                    break;
                case 53:
                    WriteSectors();
                    break;
                case 54:
                    Answer(Text("--"));
                    break;
                case 55:
                    UsbInfo();
                    break;
                case 56:
                    Fail(19);                                  // DSK images and second FAT: not here
                    break;
                case 60:
                    if (At(p, 0) == 4)
                        Answer([0]);                           // FTP not active
                    else
                        Fail(44);
                    break;
                case 62:
                    Roms(p);
                    break;
                case 63:
                    RomFromCpc(p);
                    break;
                case 64:
                    RomFromFile(p);
                    break;
                case 65:
                    Fail(31);                                  // download: offline
                    break;
                case 66:
                    RomFromArray(p);
                    break;
                case 67:
                    Ram(p);
                    break;
                case 70:
                    Answer(Text("RSF3_CPC_20261023.hex\r\n", false));
                    break;
                case 71:
                    Answer(Text("System: Tmtlogic Symbiface RSF3\r\rRSF3v1\r\rMPU:    DUALCORE 480 Mhz\rRAM:    2MB\rROM:    2MB\r"
                        + "WIFI:   ATWINC1500\rAUDIO: VS1053\rTFT:    ILI9341 320x240\r(Caprice Forever)\r\n", false));
                    break;
                case 72:
                    System(p);
                    break;
                case 79:
                    Answer([(byte)(_mouseButtons & 7)]);
                    break;
                case 80:
                    break;                                     // buzzer
                case 90:
                    Wifi(_write[7]);
                    break;
                case 91:
                    Answer([0, 0, 0]);
                    break;
                case 100:
                    SetTime(At(p, 0), At(p, 1), At(p, 2));
                    break;
                case 101:
                    {
                        DateTime t = Now;
                        Answer([(byte)t.Hour, (byte)t.Minute, (byte)t.Second]);
                        break;
                    }
                case 102:
                    _clockOffset = TimeSpan.Zero;
                    break;
                case 103:
                    {
                        DateTime t = Now;
                        Answer([Bcd(t.Hour), Bcd(t.Minute), Bcd(t.Second)]);
                        break;
                    }
                case 104:
                    {
                        DateTime t = Now;
                        Answer([Bcd(t.Day), Bcd(t.Month), Bcd(t.Year % 100), (byte)t.DayOfWeek]);
                        break;
                    }
                case 105:
                    Rtc(p);
                    break;
                case 110:
                    SetDate(At(p, 0), At(p, 1), At(p, 2));
                    break;
                case 111:
                    {
                        DateTime t = Now;
                        Answer([(byte)t.Day, (byte)t.Month, (byte)(t.Year % 100), (byte)t.DayOfWeek]);
                        break;
                    }
                case 125:
                    Answer(Text("5000\r3100\r0350\r\n", false));
                    break;
                case >= 200 and <= 210:
                    break;                                     // OLED, LEDs: nothing to show
                default:
                    Fail(20);
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Fail(1);
            Log?.Invoke("RSF3: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------ mouse

    /// <summary>The mouse of the PC moved (in pixels of the CPC screen).</summary>
    public void MouseMoved(int dx, int dy)
    {
        _mouseDx += dx;
        _mouseDy += dy;
    }

    /// <summary>The buttons of the mouse (bit 0 left, 1 right... as F20: bit 0 is the button 0).</summary>
    public void MouseButtons(byte buttons) => _mouseButtons = buttons;

    /// <summary>The wheel turned.</summary>
    public void MouseWheel(int steps) => _mouseWheel += steps;

    void Mouse()
    {
        static sbyte Take(ref int v)
        {
            int d = Math.Clamp(v, -100, 100);
            v -= d;
            return (sbyte)d;
        }
        sbyte x = Take(ref _mouseDx), y = Take(ref _mouseDy), w = Take(ref _mouseWheel);
        Answer([(byte)x, (byte)y, _mouseButtons, (byte)w]);
    }

    // ------------------------------------------------------------------ clock

    DateTime Now => DateTime.Now + _clockOffset;

    static byte Bcd(int v) => (byte)(v / 10 << 4 | v % 10);

    static int FromBcd(byte b) => (b >> 4) * 10 + (b & 15);

    void SetTime(int h, int m, int s)
    {
        DateTime n = Now;
        try
        {
            _clockOffset += new DateTime(n.Year, n.Month, n.Day, h, m, s) - n;
        }
        catch (ArgumentOutOfRangeException)
        {
            Fail(25);
        }
    }

    void SetDate(int d, int m, int y)
    {
        DateTime n = Now;
        try
        {
            _clockOffset += new DateTime(2000 + y, m, d, n.Hour, n.Minute, n.Second) - n;
        }
        catch (ArgumentOutOfRangeException)
        {
            Fail(25);
        }
    }

    void Rtc(List<byte> p)
    {
        switch (At(p, 0))
        {
            case 0:
                for (int i = 2, r = At(p, 1); i < p.Count && r < 251; i++, r++)
                    _rtcRegisters[r] = p[i];
                break;
            case 1:
                Answer(_rtcRegisters.Skip(At(p, 1)).Take(Math.Max(1, (int)At(p, 2))).ToArray());
                break;
            case 2:
                SetDate(FromBcd(At(p, 1)), FromBcd(At(p, 2)), FromBcd(At(p, 3)));
                break;
            case 3:
                SetTime(FromBcd(At(p, 1)), FromBcd(At(p, 2)), FromBcd(At(p, 3)));
                break;
            case 4:
                _rtcUser = StringAt(p, 1);
                break;
            case 5:
                Answer(Text(_rtcUser));
                break;
            case 7:
                Answer([0, 0]);
                break;
            default:
                Fail(25);
                break;
        }
    }

    // ------------------------------------------------------------------ system

    static readonly string[] Errors =
    [
        "Succeeded", "Disk IO error", "Assertion failed", "The physical drive cannot work", "Could not find the file",
        "File not found", "Invalid path name", "Access denied directory full", "Access denied", "Invalid file/directory",
        "Write protected", "Invalid logical drive", "The volume has no work area", "No valid FAT volume", "The f_mkfs() aborted",
        "Time out", "Rejected according sharing policy", "LFN could not be allocated", "Number of open files", "Invalid parameter",
        "Unknow at commando", "Syntax error", "Usb busy", "Invalid at command", "Usb already installed", "Parameter error",
        "AT not in uppercase", "ARM flash error", "Invalid input", "Wrong SE mode", "Out of range", "Wifi offline",
        "Wifi_resonse_error", "Wifi stream error", "Wifi socket error", "Wifi socket is already open", "Wifi RxBuffer overflow",
        "Datastream CRC error", "Wifi socket closed", "Tmtnet invalid userID", "Wifi no ssid found", "Tmtnet password fault",
        "Tmtnet offline", "Map not empty", "FTP error",
    ];

    /// <summary>An error text as the board gives it: 34 characters, LF, CR.</summary>
    static byte[] ErrorText(int n) => Text((n >= 0 && n < Errors.Length ? Errors[n] : "").PadRight(34)[..34] + "\n\r", false);

    void System(List<byte> p)
    {
        switch (At(p, 0))
        {
            case 0:
                if (At(p, 1) == 123)
                    ResetRequested?.Invoke();
                else
                    Fail(28);
                break;
            case 1 or 2 or 3 or 6 or 7 or 10 or 18 or 21:
                if (At(p, 0) == 21)
                    _amdrum = At(p, 1) != 0;
                break;
            case 4:
                {
                    int e = Math.Max(_error, _net.Error);
                    _error = 0;
                    _net.Error = 0;
                    Answer([(byte)e, .. ErrorText(e)]);
                    break;
                }
            case 5:
                Answer(ErrorText(Math.Max(_error, _net.Error)));
                break;
            case 11:
                Answer(Text("Caprice Forever RSF3\r\n", false).Append((byte)0));
                break;
            case 12:
                if (At(p, 1) < _iniBits.Length)
                    _iniBits[At(p, 1)] = At(p, 2);
                break;
            case 13:
                Answer([At(p, 1) < _iniBits.Length ? _iniBits[At(p, 1)] : (byte)0]);
                break;
            case 14 or 15:
                {
                    int address = At(p, 1) << 24 | At(p, 2) << 16 | At(p, 3) << 8 | At(p, 4);
                    if (address < 0 || address >= RomCount * RomSize + RamSize)
                    {
                        Fail(30);
                        break;
                    }
                    if (At(p, 0) == 14)
                        Answer([address < RomCount * RomSize ? _roms[address] : ReadRam?.Invoke(address - RomCount * RomSize) ?? 0]);
                    else if (address < RomCount * RomSize)
                    {
                        _roms[address] = At(p, 5);
                        _romsTouched = true;
                    }
                    else
                        WriteRam?.Invoke(address - RomCount * RomSize, At(p, 5));
                    break;
                }
            case 16:
                Answer(ErrorText(At(p, 1)));
                break;
            case 19:
                Fail(31);
                break;
            case 20:
                Answer(Text("20261023", false));
                break;
            case 22:
                Answer([(byte)(_enabled[7] ? 1 : 0), (byte)(_sf2Enabled ? 1 : 0), 0, (byte)(_amdrum ? 1 : 0), 0, 0]);
                break;
            case 23:
                _sf2Enabled = At(p, 1) != 0;
                break;
            case 24:
                Answer(BitConverter.GetBytes(Random.Shared.Next()));
                break;
            default:
                Fail(19);
                break;
        }
    }

    // ------------------------------------------------------------------ RAM

    void Ram(List<byte> p)
    {
        switch (At(p, 0))
        {
            case 0:
                break;                         // the RAM is switched on or off in the settings of the machine
            case 1:
                for (int i = 2, a = At(p, 1); i < p.Count && a < 256; i++, a++)
                    _cubeMemory[a] = p[i];
                break;
            case 2:
                Answer(_cubeMemory.Skip(At(p, 1)).ToArray());
                break;
            case 3:
                Answer((byte[])_cubeMemory.Clone());
                break;
            default:
                Fail(19);
                break;
        }
    }

    // ------------------------------------------------------------------ ROMs

    string RomTable => Path.Combine(_sd, "CPC", "ROMTABLE");

    string BankFolder(int bank) => Path.Combine(RomTable, $"BANK{bank:D3}");

    string RomFile(int bank, int rom, string ext = "BIN") => Path.Combine(BankFolder(bank), $"ROM{rom:D3}.{ext}");

    int ReadStartupBank()
    {
        try
        {
            string f = Path.Combine(RomTable, "STARTBANK.TXT");
            if (File.Exists(f) && int.TryParse(File.ReadAllText(f).Trim(), out int b))
                return Math.Clamp(b, 0, 255);
        }
        catch (IOException)
        {
        }
        return 0;
    }

    /// <summary>The ROMs of a bank of the ROM table into the memory of the board (the others empty); those loaded are seen.</summary>
    void LoadBank(int bank)
    {
        new Span<byte>(_roms, RomCount * RomSize).Fill(0xFF);
        for (int n = 0; n < RomCount; n++)
        {
            _enabled[n] = false;
            string f = RomFile(bank, n);
            if (File.Exists(f))
            {
                byte[] data = WithoutHeader(File.ReadAllBytes(f));
                data.AsSpan(0, Math.Min(data.Length, RomSize)).CopyTo(Rom(n));
                _enabled[n] = n < 127;
            }
            _saved[n] = Rom(n).ToArray();
        }
    }

    Span<byte> Rom(int n) => new(_roms + n * RomSize, RomSize);

    /// <summary>A ROM file without its AMSDOS header (128 bytes whose checksum is right).</summary>
    static byte[] WithoutHeader(byte[] data)
    {
        if (data.Length >= 128 + 1)
        {
            int sum = 0;
            for (int i = 0; i < 67; i++)
                sum += data[i];
            if ((sum & 0xFFFF) == (data[67] | data[68] << 8) && sum != 0)
                return data[128..];
        }
        return data;
    }

    void SetEnabled(int n, bool on)
    {
        if (n is < 0 or >= RomCount)
            return;
        _enabled[n] = on;
        RomsChanged?.Invoke();
    }

    void Roms(List<byte> p)
    {
        int rom = At(p, 1);
        switch (At(p, 0))
        {
            case 0:
                if (rom >= RomCount)
                {
                    Fail(19);
                    break;
                }
                Answer([(byte)(_enabled[rom] ? 1 : 0)]);
                break;
            case 1:
                Answer([.. Enumerable.Range(0, RomCount).Where(i => _enabled[i]).Select(i => (byte)i), 255]);
                break;
            case 2:
                Answer(Enumerable.Range(0, RomCount).Select(i => _roms[i * RomSize]).ToArray());
                break;
            case 3:
                if (rom >= RomCount)
                {
                    Fail(19);
                    break;
                }
                SetEnabled(rom, At(p, 2) != 0);
                break;
            case 4:
                if (rom >= RomCount)
                {
                    Fail(19);
                    break;
                }
                _roms[rom * RomSize] = 0xFF;
                _romsTouched = true;
                break;
            case 5:
                if (rom >= RomCount)
                {
                    Fail(19);
                    break;
                }
                Rom(rom).Fill(At(p, 2));
                _romsTouched = true;
                break;
            case 6 or 7:
                {
                    int address = At(p, 2) << 8 | At(p, 3);
                    if (rom >= RomCount || address >= RomSize)
                    {
                        Fail(rom >= RomCount ? 19 : 30);
                        break;
                    }
                    if (At(p, 0) == 6)
                        Answer([_roms[rom * RomSize + address]]);
                    else
                    {
                        _roms[rom * RomSize + address] = At(p, 4);
                        _romsTouched = true;
                    }
                    break;
                }
            case 8:
                Array.Clear(_array);
                break;
            case 9:
                {
                    int address = At(p, 1) << 8 | At(p, 2);
                    Answer(_array.AsSpan(Math.Min(address, _array.Length)).ToArray());
                    break;
                }
            case 10:
                {
                    int address = At(p, 1) << 8 | At(p, 2);
                    for (int i = 3; i < p.Count && address < _array.Length; i++)
                        _array[address++] = p[i];
                    break;
                }
            case 11:
                for (int i = 0; i < 127; i++)
                    _enabled[i] = At(p, 1) != 0 && _roms[i * RomSize] != 0xFF;
                RomsChanged?.Invoke();
                break;
            case 12 or 15:
                {
                    int size = At(p, 0) == 15 ? At(p, 2) << 8 | At(p, 3) : RomSize;
                    string path = DevicePath(At(p, 1), StringAt(p, At(p, 0) == 15 ? 4 : 2), _writePath);
                    if (path == null)
                        break;
                    File.WriteAllBytes(path, _array.AsSpan(0, Math.Clamp(size == 0 ? RomSize : size, 1, _array.Length)).ToArray());
                    break;
                }
            case 13:
                {
                    int page = At(p, 1) & 127;
                    for (int i = 0; i < RomSize; i++)
                        WriteRam?.Invoke(page * RomSize + i, _array[i]);
                    break;
                }
            case 14:
                {
                    string path = DevicePath(At(p, 1), StringAt(p, 2), _readPath);
                    if (path == null)
                        break;
                    if (!File.Exists(path))
                    {
                        Fail(6);
                        break;
                    }
                    byte[] data = WithoutHeader(File.ReadAllBytes(path));
                    int n = Math.Min(data.Length, _array.Length);
                    Array.Clear(_array);
                    data.AsSpan(0, n).CopyTo(_array);
                    Answer([(byte)(n >> 8), (byte)n]);
                    break;
                }
            case 20:
                {
                    int bank = At(p, 1), n = At(p, 2);
                    if (n >= RomCount)
                    {
                        Fail(19);
                        break;
                    }
                    Directory.CreateDirectory(BankFolder(bank));
                    File.WriteAllBytes(RomFile(bank, n), _array.AsSpan(0, RomSize).ToArray());
                    break;
                }
            case 21:
                File.Delete(RomFile(At(p, 1), At(p, 2)));
                File.Delete(RomFile(At(p, 1), At(p, 2), "TXT"));
                break;
            case 22:
                Answer([.. Enumerable.Range(0, RomCount).Where(i => File.Exists(RomFile(At(p, 1), i))).Select(i => (byte)i), 255]);
                break;
            case 23:
                {
                    string f = RomFile(At(p, 1), At(p, 2));
                    Answer(Text(File.Exists(f) ? new FileInfo(f).Length.ToString(CultureInfo.InvariantCulture) : "0"));
                    break;
                }
            case 25:
                Directory.CreateDirectory(BankFolder(At(p, 1)));
                File.WriteAllText(RomFile(At(p, 1), At(p, 2), "TXT"), StringAt(p, 3), Encoding.Latin1);
                break;
            case 26:
                {
                    string f = RomFile(At(p, 1), At(p, 2), "TXT");
                    Answer(Text(File.Exists(f) ? File.ReadAllText(f, Encoding.Latin1).Trim() : ""));
                    break;
                }
            case 30:
                Directory.CreateDirectory(RomTable);
                File.WriteAllText(Path.Combine(RomTable, "STARTBANK.TXT"), At(p, 1).ToString(CultureInfo.InvariantCulture));
                break;
            case 31:
                Answer([(byte)ReadStartupBank()]);
                break;
            case 33:
                {
                    string f = Path.Combine(BankFolder(At(p, 1)), "BANKNAME.TXT");
                    Answer(Text(File.Exists(f) ? File.ReadAllText(f, Encoding.Latin1).Trim() : ""));
                    break;
                }
            case 34:
                Directory.CreateDirectory(BankFolder(At(p, 1)));
                File.WriteAllText(Path.Combine(BankFolder(At(p, 1)), "BANKNAME.TXT"), StringAt(p, 2), Encoding.Latin1);
                break;
            case 35:
                {
                    List<byte> banks = [];
                    if (Directory.Exists(RomTable))
                        foreach (string d in Directory.EnumerateDirectories(RomTable, "BANK*"))
                            if (int.TryParse(Path.GetFileName(d)[4..], out int b) && b < 255)
                                banks.Add((byte)b);
                    banks.Sort();
                    Answer([.. banks, 255]);
                    break;
                }
            case 36:
                if (Directory.Exists(BankFolder(At(p, 1))))
                    Directory.Delete(BankFolder(At(p, 1)), true);
                break;
            default:
                Fail(19);
                break;
        }
    }

    /// <summary>F63: a ROM sent by the CPC (header of AMSDOS taken away).</summary>
    void RomFromCpc(List<byte> p)
    {
        int rom = At(p, 0);
        if (rom >= RomCount)
        {
            Fail(19);
            return;
        }
        byte[] data = WithoutHeader([.. p.Skip(3)]);
        if (data.Length > RomSize)
        {
            Fail(30);
            return;
        }
        PutRom(rom, data);
    }

    /// <summary>F64: a ROM read from a file of the SD card or of the USB stick.</summary>
    void RomFromFile(List<byte> p)
    {
        int rom = At(p, 1);
        if (rom >= RomCount)
        {
            Fail(19);
            return;
        }
        string path = DevicePath(At(p, 0), StringAt(p, 3), _readPath);
        if (path == null)
            return;
        if (!File.Exists(path))
        {
            Fail(6);
            return;
        }
        PutRom(rom, WithoutHeader(File.ReadAllBytes(path)));
    }

    /// <summary>F66: the work array into a ROM.</summary>
    void RomFromArray(List<byte> p)
    {
        int rom = At(p, 0), size = At(p, 2) << 8 | At(p, 3);
        if (rom >= RomCount)
        {
            Fail(19);
            return;
        }
        PutRom(rom, _array.AsSpan(0, size is 0 or > RomSize ? RomSize : size).ToArray());
    }

    void PutRom(int rom, byte[] data)
    {
        Span<byte> r = Rom(rom);
        r.Fill(0xFF);
        data.AsSpan(0, Math.Min(data.Length, RomSize)).CopyTo(r);
        _romsTouched = true;
        if (rom < 127 && !_enabled[rom])
            SetEnabled(rom, true);
    }

    /// <summary>The ROMs changed since the last time (by the functions, or the window &amp;FD17), written into the
    /// bank of the ROM table; a ROM emptied (first byte &amp;FF) is taken out of it.</summary>
    public void SaveRoms(bool force = false)
    {
        if (!_romsTouched && !force)
            return;
        _romsTouched = false;
        for (int n = 0; n < RomCount; n++)
        {
            Span<byte> r = Rom(n);
            if (r.SequenceEqual(_saved[n]))
                continue;
            _saved[n] = r.ToArray();
            try
            {
                if (r[0] == 0xFF)
                {
                    File.Delete(RomFile(_bank, n));
                    Log?.Invoke($"RSF3: ROM {n} -");
                }
                else
                {
                    Directory.CreateDirectory(BankFolder(_bank));
                    File.WriteAllBytes(RomFile(_bank, n), _saved[n]);
                    Log?.Invoke($"RSF3: ROM {n} *");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log?.Invoke($"RSF3: ROM {n}: {ex.Message}");
            }
        }
    }

    /// <summary>The ROMs may have been written through the window of the Symbiface II (&amp;FD17).</summary>
    public void RomsWritten() => _romsTouched = true;

    // ------------------------------------------------------------------ files (functions 47-49)

    string Device(int device) => device switch
    {
        0 => _sd,
        1 => _usb,
        _ => null,
    };

    /// <summary>A path of a device (0 SD, 1 USB; 2 FTP: offline), from its read or write path; null (and an error)
    /// when it would leave the folder of the device.</summary>
    string DevicePath(int device, string name, string folder)
    {
        string root = Device(device);
        if (root == null)
        {
            Fail(device == 2 ? 44 : 11);
            return null;
        }
        string rel = (folder.Length > 0 ? folder + "/" : "") + name;
        string full = Path.GetFullPath(Path.Combine(root, rel.Replace('\\', '/').TrimStart('/')));
        if (!full.StartsWith(root, StringComparison.Ordinal))
        {
            Fail(6);
            return null;
        }
        return FindCase(full, root);
    }

    /// <summary>The file or folder whose name differs only by its case (the CPC writes in capitals).</summary>
    static string FindCase(string full, string root)
    {
        if (File.Exists(full) || Directory.Exists(full))
            return full;
        string dir = Path.GetDirectoryName(full);
        if (dir == null || !dir.StartsWith(root, StringComparison.Ordinal))
            return full;
        dir = FindCase(dir, root);
        if (Directory.Exists(dir))
        {
            string name = Path.GetFileName(full);
            string match = Directory.EnumerateFileSystemEntries(dir).FirstOrDefault(e => string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase));
            if (match != null)
                return match;
        }
        return Path.Combine(dir, Path.GetFileName(full));
    }

    void Files(List<byte> p)
    {
        switch (At(p, 0))
        {
            case 0:
                Answer([(byte)(_loading != null ? 1 : 0), (byte)(_saving != null ? 1 : 0)]);
                break;
            case 1:
                CloseFiles();
                break;
            case 3:
                {
                    string path = DevicePath(At(p, 1), StringAt(p, 2), _readPath);
                    if (path != null)
                        Directory.CreateDirectory(path);
                    break;
                }
            case 4:
                {
                    string path = DevicePath(At(p, 1), StringAt(p, 3), _readPath);
                    if (path == null)
                        break;
                    if (At(p, 2) == 1)
                    {
                        if (!Directory.Exists(path))
                            Fail(5);
                        else if (Directory.EnumerateFileSystemEntries(path).Any())
                            Fail(43);
                        else
                            Directory.Delete(path);
                    }
                    else if (!File.Exists(path))
                        Fail(5);
                    else
                        File.Delete(path);
                    break;
                }
            case 5:
                {
                    string path = Clean(StringAt(p, 2));
                    if (At(p, 1) is 0 or 2)
                        _readPath = path;
                    if (At(p, 1) is 1 or 2)
                        _writePath = path;
                    break;
                }
            case 6:
                Answer(Text(At(p, 1) == 1 ? _writePath : _readPath));
                break;
            case 7:
                {
                    string name = StringAt(p, 2).Trim();
                    ref string path = ref (At(p, 1) == 1 ? ref _writePath : ref _readPath);
                    if (name == "..")
                        path = path.Contains('/') ? path[..path.LastIndexOf('/')] : "";
                    else if (name.Length > 0)
                        path = Clean(path.Length > 0 ? path + "/" + name : name);
                    break;
                }
            case 10:
                {
                    CloseFiles();
                    string path = DevicePath(At(p, 1), StringAt(p, 2), _readPath);
                    if (path == null)
                        break;
                    if (!File.Exists(path))
                    {
                        Fail(4);
                        break;
                    }
                    _loading = File.OpenRead(path);
                    long size = _loading.Length;
                    Answer([(byte)(size >> 24), (byte)(size >> 16), (byte)(size >> 8), (byte)size]);
                    break;
                }
            case 11:
                {
                    _saving?.Dispose();
                    _saving = null;
                    string path = DevicePath(At(p, 1), StringAt(p, 4), _writePath);
                    if (path == null)
                        break;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    _saving = File.Create(path);
                    break;
                }
            case 12:
                _saving?.Dispose();
                _saving = null;
                break;
            case 20:
                {
                    string root = Device(At(p, 1));
                    if (root == null)
                    {
                        Fail(At(p, 1) == 2 ? 44 : 11);
                        break;
                    }
                    string dir = FindCase(Path.Combine(root, _readPath), root);
                    if (!Directory.Exists(dir))
                    {
                        Fail(6);
                        break;
                    }
                    _dir = [.. Directory.EnumerateDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase),
                        .. Directory.EnumerateFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)];
                    _dirAt = 0;
                    break;
                }
            case 21:
                {
                    if (_dir == null || _dirAt >= _dir.Count)
                    {
                        Answer([0]);
                        break;
                    }
                    string e = _dir[_dirAt++];
                    string name = Path.GetFileName(e) + (Directory.Exists(e) ? "/" : "");
                    if (At(p, 1) == 1)
                    {
                        FileSystemInfo info = Directory.Exists(e) ? new DirectoryInfo(e) : new FileInfo(e);
                        string size = info is FileInfo f ? (f.Length >= 1 << 20 ? $"{f.Length >> 20}MB" : f.Length >= 1024 ? $"{f.Length >> 10}KB" : $"{f.Length}B") : "<DIR>";
                        name = $"{name,-14} {size,7}  {info.LastWriteTime:yyyy-MM-dd}";
                    }
                    Answer(Text(name));
                    break;
                }
            case 22:
                Answer(Text(At(p, 1) switch { 0 => "RSF3 SD", 1 => "RSF3 USB", _ => "" }));
                break;
            case 23:
                {
                    string root = Device(At(p, 1));
                    long total = 0;
                    try
                    {
                        if (root != null)
                            total = new DriveInfo(Path.GetPathRoot(root)).TotalSize;
                    }
                    catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
                    {
                    }
                    Answer(Text($"{total >> 20}MB"));
                    break;
                }
            default:
                Fail(19);
                break;
        }
    }

    static string Clean(string path) => path.Replace('\\', '/').Trim().Trim('/');

    void ReadFileData()
    {
        if (_loading == null)
        {
            Answer([0, 0]);
            return;
        }
        byte[] data = new byte[512];
        int n = _loading.Read(data);
        if (n <= 0)
        {
            _loading.Dispose();
            _loading = null;
        }
        Answer([(byte)(Math.Max(n, 0) >> 8), (byte)Math.Max(n, 0), .. data.AsSpan(0, Math.Max(n, 0))]);
    }

    void WriteFileData(List<byte> p)
    {
        if (_saving == null)
        {
            Fail(9);
            return;
        }
        int n = Math.Min(p.Count, 512);
        _saving.Write([.. p.Take(n)]);
        Answer([(byte)(n >> 8), (byte)n]);
    }

    void CloseFiles()
    {
        _loading?.Dispose();
        _loading = null;
        _saving?.Dispose();
        _saving = null;
        _dir = null;
    }

    // ------------------------------------------------------------------ sectors of the USB stick (functions 51-55)

    void ReadSectors()
    {
        List<byte> p = _write[1];
        uint lba = (uint)(At(p, 0) << 24 | At(p, 1) << 16 | At(p, 2) << 8 | At(p, 3));
        int count = Math.Clamp((int)At(p, 4), 1, 32);
        if ((long)(lba + count) * 512 > _usbDisk.Length)
        {
            Fail(1);
            return;
        }
        byte[] data = new byte[count * 512 + 1];
        _usbDisk.Read((long)lba * 512, data.AsSpan(0, count * 512));
        data[^1] = 0x1A;
        Answer(1, data);
    }

    void WriteSectors()
    {
        List<byte> p = _write[2];
        uint lba = (uint)(At(p, 0) << 24 | At(p, 1) << 16 | At(p, 2) << 8 | At(p, 3));
        int count = Math.Clamp((int)At(p, 4), 1, 32);
        if (_usbProtected)
        {
            Fail(10);
            return;
        }
        if (p.Count < 5 + count * 512 || (long)(lba + count) * 512 > _usbDisk.Length)
        {
            Fail(p.Count < 5 + count * 512 ? 25 : 1);
            return;
        }
        byte[] data = [.. p.Skip(5).Take(count * 512)];
        _usbDisk.Write((long)lba * 512, data);
        _usbWritten = 0;
    }

    int _usbWritten = int.MaxValue;

    void UsbInfo()
    {
        uint sectors = (uint)(_usbDisk.Length / 512);
        Answer([1, 0, (byte)(sectors >> 24), (byte)(sectors >> 16), (byte)(sectors >> 8), (byte)sectors, 2, 0, 0, 0, .. Text("RSF3 USB")]);
    }

    // ------------------------------------------------------------------ Wi-Fi (function 90, buffer 7)

    void Wifi(List<byte> p)
    {
        switch (At(p, 0))
        {
            case 4:
                {
                    string host = StringAt(p, 1);
                    if (!_net.Lookup(host, ip => Answer(7, ip ?? [0, 0, 0, 0])))
                        Fail(_net.Error);
                    break;
                }
            case 5:
                {
                    byte[] ip = [At(p, 1), At(p, 2), At(p, 3), At(p, 4)];
                    int port = At(p, 5) << 8 | At(p, 6);
                    if (!_net.Connect(At(p, 7), ip, port))
                        Fail(_net.Error);
                    break;
                }
            case 8:
                if (!_net.Send(At(p, 1), [.. p.Skip(2)]))
                    Fail(_net.Error);
                break;
            case 10:
                _net.Close(At(p, 1));
                break;
            case 11:
                {
                    (byte[] ip, byte[] mac) = _net.CardAddress();
                    Answer(7, [.. mac, .. ip, 255, 255, 255, 0, ip[0], ip[1], ip[2], 1, 8, 8, 8, 8, 0, 0, 0, 0]);
                    break;
                }
            case 13:
                Answer(7, [_net.FreeChannel()]);
                break;
            case 16:
                Answer(7, [(byte)(_net.ChannelState(At(p, 1)) == 0 ? 1 : 0)]);
                break;
            case 17:
                {
                    byte state = _net.ChannelState(At(p, 1));
                    Answer(7, [state, (byte)(state == 0 ? 1 : 0)]);
                    break;
                }
            case 18:
                {
                    int n = Math.Min(_net.Available(At(p, 1)), 0xFFFF);
                    Answer(7, [(byte)(n >> 8), (byte)n]);
                    break;
                }
            default:
                Fail(_net.Online ? 34 : 31);
                break;
        }
    }

    // ------------------------------------------------------------------ time

    /// <summary>Each frame: the USB stick written back into its folder after 1 s without writing, the ROMs changed into the ROM table.</summary>
    public void Tick()
    {
        if (_usbWritten < int.MaxValue && ++_usbWritten >= 50 && _usbDisk.Modified)
        {
            _usbWritten = int.MaxValue;
            try
            {
                _usbDisk.WriteBack();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Log?.Invoke("RSF3: " + ex.Message);
            }
        }
        if (_romsTouched)
            SaveRoms();
    }

    public void Dispose()
    {
        SaveRoms();
        CloseFiles();
        _usbDisk.Dispose();
        _net.Dispose();
    }
}
