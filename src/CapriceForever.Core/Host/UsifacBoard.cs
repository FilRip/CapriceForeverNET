// CapriceForever.Core - USIfAC II (Universal Serial Interface for Amstrad CPC II, John Konstantopoulos "ikonsgr"): the
// PIC 18F47Q10 of the board, after its program in Great Cow BASIC (firmware 7g, 18f47q10_7g_optimize_dsk.gcb).
// The board has no EPROM: the PIC answers the reads of its upper ROM (usually 5) from tables of its flash (the ROM,
// and pieces of code it serves at some addresses: games, help, terminal...), and, in direct mode, the reads of the
// ROM 7 (AMSDOS or ParaDOS, from its own copies) where it puts its own code at the entries of the cassette vectors.
// The Z80 talks to the PIC by the ports &FBD0-&FBDF and &FBC0-&FBC6; the bytes written to &FBD0 go to the serial port,
// where the CH376 module (USB key) is, whose answers fill the receive buffer of the PIC (Ch376Serial: a folder of the
// PC), and the ESP8266 WiFi module (Esp8266Wifi: the network of the PC) or the HC-05 Bluetooth module (Hc05Bluetooth:
// a serial port of the PC, a TCP link), when there is one. They are told apart by the speed of the serial port: 1 Mbps
// (and 9600 bps, before |USB raises it) for the CH376, the others for the module. The 765 FDC emulation of the PIC (DSK images of the USB key) is done by the drive A of the emulator: the image
// is put in it while the emulation is on (CpcMachine.Usifac.cs). Not emulated: the |464 mode (AMSDOS and FDC of a
// CPC 464), the serial cable to a PC (the Bluetooth module linked to a serial port of the PC does that).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed class UsifacBoard : IDisposable
{
    const int BufferSize = 2900;
    const int BaseAddr = 0x129;                         // last byte of the terminal function
    const int RomStartAddr = 0xD30;
    const int EepromSize = 1024;

    // entries of the cassette vectors in the ROM 7 of direct mode: the code the PIC serves from there
    static readonly (int Entry, byte Selection, int Length, string Table)[] CodeEntries =
    [
        (RomStartAddr, 0, 28, "START_CODE"),
        (0xD4C, 1, 767, "CAS_OPEN"),
        (0xD58, 2, 274, "CAS_DIRECT"),
        (0xD4F, 3, 44, "CAS_IN_CLOSE"),
        (0xD64, 10, 71, "CAS_OUT_CLOSE"),
        (0xD61, 6, 188, "CAS_OUT_OPEN"),
        (0xD6D, 7, 737, "CAS_OUT_DIRECT"),
        (0xD70, 11, 44, "CAS_CATALOGUE"),
        (0xD55, 4, 172, "CAS_IN_CHAR"),
        (0xD6A, 13, 361, "CAS_OUT_CHAR"),
        (0xD5E, 12, 62, "CAS_EOF"),
    ];

    // addresses of the ROM (from base_addr) after whose read the PIC serves another table: offset, table, size
    static readonly (int Offset, byte Select, int Length)[] TableTriggers =
    [
        (24, 10, 0x37), (0, 2, 0x2C), (3, 3, 0x4B), (6, 1, 0x46), (9, 4, 0x37), (12, 6, 12305),
        (15, 5, 0x35), (18, 8, 0x19), (21, 9, 0x0E), (27, 11, 0x2D), (30, 12, 0x0E),
    ];

    static Dictionary<string, byte[]> _tables;
    static byte[] _rom, _amsdos, _parados;

    readonly Ch376Serial _ch376;
    readonly IUsifacSerialModule _module;
    readonly string _eepromFile;
    readonly byte[] _eeprom = new byte[EepromSize];

    // variables of the PIC program (same names, the arrays from 1 as in GCB)
    readonly byte[] _buffer = new byte[BufferSize + 1];
    int _nextIn = 1, _nextOut = 1;
    readonly byte[] _usbFileName = new byte[14];
    readonly byte[][] _imgName = [new byte[14], new byte[14], new byte[14], new byte[14]];
    readonly byte[] _usbPath = new byte[41];
    readonly byte[] _jpRomTable = new byte[5];
    byte _imgPos = 1, _romPos = 1, _isEmpty = 1, _serSpeed, _romNumber, _realRom, _gameSelect, _codeSelection;
    byte _usbActive, _coldBoot, _expMode, _basicByte, _disableBoard;
    bool _fileTransfer, _transferMode, _romEnable, _fdcEnable, _codeExecution, _cpc464, _dosSel, _usbStick, _usbDskOpen;
    bool _loByte = true;
    int _codeLength, _dataPosition, _selRomAddress, _dataWord;
    int _eepromAddress;                                // data_word of INP(&FBD2)

    /// <summary>The 765 FDC emulation was switched on or off (the image is put in, or taken out of, the drive).</summary>
    public event Action FdcChanged;

    public string Root => _ch376.Root;

    /// <summary>Slot of the ROM (the ROM number of the board).</summary>
    public int RomSlot { get; }

    /// <summary>765 FDC emulation on (|FDC): the image of the USB key is in the drive.</summary>
    public bool FdcEnabled => _fdcEnable;

    /// <summary>Direct mode on: the CAT, LOAD, RUN, SAVE commands go to the USB key.</summary>
    public bool DirectMode => _romEnable;

    /// <summary>USB key on (|USB).</summary>
    public bool UsbEnabled => _usbStick;

    /// <summary>CH376 commands run since the start (tests, monitoring).</summary>
    public int Ch376Commands => _ch376.Commands;

    /// <summary>
    /// Board whose USB key is <paramref name="folder"/>, its ROM in <paramref name="romSlot"/>; with a WiFi module when
    /// <paramref name="wifi"/> is not null (the id of the network card of the PC, "" for that of the system), or a
    /// Bluetooth module when <paramref name="bluetooth"/> is not null (its link: "COM3", "host:port", ":port").
    /// </summary>
    public UsifacBoard(string folder, int romSlot, string wifi = null, string bluetooth = null)
    {
        LoadTables();
        RomSlot = romSlot;
        _ch376 = new Ch376Serial(folder, Receive);
        if (wifi != null)
            _module = new Esp8266Wifi(wifi, Receive);
        else if (bluetooth != null)
            _module = new Hc05Bluetooth(bluetooth, Receive);
        _eepromFile = Path.Combine(_ch376.Root, Ch376Serial.PrivateFolder, "eeprom.bin");
        _eeprom.AsSpan().Fill(0xFF);
        try
        {
            byte[] saved = File.ReadAllBytes(_eepromFile);
            saved.AsSpan(0, Math.Min(saved.Length, EepromSize)).CopyTo(_eeprom);
        }
        catch (Exception)
        {
            // a new board: AMSDOS emulation, USB key on at the start (the folder is the reason of the board)
            _eeprom[1022] = 0x40;
            _eeprom[1023] = 0x80 | 22;
        }
        // the ROM number of the board is the slot where its ROM is
        _eeprom[1022] = (byte)((_eeprom[1022] & 0xC0) | romSlot);
        SaveEeprom();
        Reset(true);
    }

    /// <summary>The module plugged beside the USB key (WiFi, Bluetooth), or null.</summary>
    public IUsifacSerialModule Module => _module;

    public void Dispose()
    {
        _ch376.Dispose();
        _module?.Dispose();
        SaveEeprom();
    }

    /// <summary>The ROM of the board (16 KB: its program, the EEPROM at &amp;FC00 is that of the PIC).</summary>
    public static byte[] Rom
    {
        get
        {
            LoadTables();
            return _rom;
        }
    }

    /// <summary>The ROM of the USIfAC II: a background ROM whose name (first RSX name) is " USIFA".</summary>
    public static bool IsUsifacRom(byte[] rom)
    {
        if (rom == null || rom.Length < Native.ROM_SIZE || rom[0] != 1)
            return false;
        int names = (rom[4] | rom[5] << 8) - 0xC000;
        if (names < 0 || names > Native.ROM_SIZE - 8)
            return false;
        const string name = " USIFA";
        for (int i = 0; i < name.Length; i++)
            if ((rom[names + i] & 0x7F) != name[i])
                return false;
        return (rom[names + name.Length - 1] & 0x80) != 0;
    }

    /// <summary>The tables of the flash of the PIC (Resources/Roms/USIFAC2PIC.bin: "USIFAC2T", count, name/offset/size).</summary>
    static void LoadTables()
    {
        if (_tables != null)
            return;
        byte[] data = MachineProfile.BuiltInRom("USIFAC2PIC");
        Dictionary<string, byte[]> tables = new(StringComparer.OrdinalIgnoreCase);
        int count = BitConverter.ToInt32(data, 8);
        for (int i = 0; i < count; i++)
        {
            int at = 12 + i * 24;
            string name = Encoding.ASCII.GetString(data, at, 16).TrimEnd('\0');
            int offset = BitConverter.ToInt32(data, at + 16), size = BitConverter.ToInt32(data, at + 20);
            tables[name] = data.AsSpan(offset, size).ToArray();
        }
        _rom = MachineProfile.BuiltInRom("ROMUSIFAC2");
        _amsdos = tables["AMSDOS"];
        _parados = tables["PARADOS"];
        _tables = tables;
    }

    /// <summary>readtable of GCB: the byte <paramref name="index"/> from 1 (0: the size of the table).</summary>
    static byte ReadTable(string table, int index) => ReadTable(_tables[table], index);

    static byte ReadTable(byte[] t, int index)
    {
        if (index == 0)
            return (byte)t.Length;
        return index >= 1 && index <= t.Length ? t[index - 1] : (byte)0xFF;
    }

    // ------------------------------------------------------------------ start of the PIC
    /// <summary>
    /// Start of the program of the PIC: <paramref name="powerOn"/> its RAM empty (power on), otherwise kept (reset button
    /// of the board, Réinitialiser): the images, the folder, the USB key stay.
    /// </summary>
    public void Reset(bool powerOn)
    {
        bool fdc = _fdcEnable;
        if (powerOn)
        {
            Array.Clear(_buffer);
            Array.Clear(_usbFileName);
            Array.Clear(_usbPath);
            foreach (byte[] img in _imgName)
                Array.Clear(img);
            Array.Clear(_jpRomTable);
            _usbActive = _coldBoot = _expMode = _basicByte = _disableBoard = 0;
            _usbStick = false;
            _romPos = 1;
            _imgPos = 1;
            _ch376.Reset();
        }
        _transferMode = false;
        _isEmpty = 1;
        _cpc464 = false;
        _gameSelect = 0;
        _fdcEnable = false;
        _usbDskOpen = false;
        if (_basicByte == 102)                          // 102: CPC 6128, not a power on
            _basicByte = 131;
        if (_expMode != 170)
            _expMode = 0;
        byte config = _eeprom[1022];
        _dosSel = (config & 0x40) != 0;                 // bit 6: 1 AMSDOS, 0 ParaDOS
        _romNumber = (byte)RomSlot;                     // config & 0x3F: the slot of the ROM
        if ((config & 0x80) != 0)                       // bit 7: back to the root at a reset
            Array.Clear(_usbPath, 1, 27);
        if (_coldBoot != 170)
        {
            foreach (byte[] img in _imgName)
                Array.Clear(img);
            _coldBoot = 170;
        }
        if (_usbActive == 100)
            _romEnable = true;
        else
        {
            _romEnable = false;
            _usbStick = false;
            _imgPos = 1;
            Array.Copy(_imgName[0], 1, _usbFileName, 1, 13);
        }
        _romPos = 1;
        _codeExecution = false;
        _fileTransfer = false;
        _dataPosition = 1;
        _realRom = _romNumber;
        _serSpeed = (byte)(_eeprom[1023] & 0x1F);
        if (_serSpeed is not (>= 10 and <= 23))
            _serSpeed = 21;
        _nextIn = _nextOut = 1;
        if (fdc)
            FdcChanged?.Invoke();
    }

    // ------------------------------------------------------------------ serial port
    /// <summary>A byte of the serial port (readUSART): into the receive buffer.</summary>
    void Receive(byte b)
    {
        _buffer[_nextIn] = b;
        if (++_nextIn > BufferSize)
            _nextIn = 1;
    }

    void Push(byte b)
    {
        // the reports of the PIC: next_in = (next_in + 1) % BUFFER_SIZE
        _buffer[_nextIn] = b;
        _nextIn = (_nextIn + 1) % BufferSize;
    }

    void PushString(string s)
    {
        foreach (char c in s)
            Push((byte)c);
    }

    void AddLine()
    {
        Push(13);
        Push(10);
    }

    byte NextOutByte()
    {
        byte b = _buffer[_nextOut];
        if (++_nextOut > BufferSize)
            _nextOut = 1;
        return b;
    }

    /// <summary>The serial port at the speed of the CH376 (1 Mbps, or 9600 bps: its speed at power on).</summary>
    bool UsbSpeed => _serSpeed is 22 or 12;

    /// <summary>Bauds of the serial port.</summary>
    int Baud => _serSpeed switch
    {
        10 => 300,
        11 => 2400,
        12 => 9600,
        13 => 19200,
        14 => 38400,
        15 => 57600,
        16 => 115200,
        17 => 230400,
        18 => 460800,
        19 => 576000,
        20 => 31250,
        21 => 921600,
        22 => 1000000,
        _ => 1065600,
    };

    /// <summary>At each frame (50 a second): the data received by the module, at the speed of the serial port.</summary>
    public void Tick()
    {
        if (_module != null && !UsbSpeed)
            _module.Tick(Math.Max(1, Baud / 10 / 50), Baud);
    }

    // ------------------------------------------------------------------ ports
    /// <summary>
    /// A write to a port: <paramref name="value"/> as it goes to the CPC (the PIC puts its ROM number on the bus when
    /// the ROM 7 is selected in direct mode).
    /// </summary>
    public byte Out(ushort port, byte value)
    {
        if ((port & 0x2000) == 0)
            return SelectRom(value);
        if (port >> 8 != 0xFB)
            return value;
        switch (port & 0xFF)
        {
            case 0xD0:                                  // OUT &FBD0: to the serial port
                if (UsbSpeed || _module == null)
                    _ch376.Write(value);
                else
                    _module.Write(value);
                break;
            case 0xD1:
                Control(value);
                break;
            case 0xD2:                                  // ROM number (kept in the EEPROM; the ROM stays in its slot)
                byte rom = (byte)(value & 0x3F);
                if (rom != 7 && rom > 0)
                    WriteEeprom(1022, (byte)((_eeprom[1022] & 0xC0) | rom));
                break;
            case 0xD3:                                  // addresses of the jumpblock routines
                _jpRomTable[_romPos] = value;
                if (++_romPos > 4)
                    _romPos = 1;
                break;
            case 0xD4:
                _basicByte = value;
                break;
            case 0xD5:                                  // name of an image (slot img_pos)
                if (_romPos == 1)
                {
                    Array.Clear(_usbFileName, 1, 13);
                    Array.Clear(_imgName[_imgPos - 1], 1, 13);
                }
                _usbFileName[_romPos] = value;
                _imgName[_imgPos - 1][_romPos] = value;
                if (_romPos < 13)
                    _romPos++;
                break;
            case 0xD6:                                  // a character added to the path
                while (_romPos < 40 && _usbPath[_romPos] != 0)
                    _romPos++;
                _usbPath[_romPos] = value;
                if (_romPos < 27)
                    _romPos++;
                break;
            case 0xD7:                                  // a byte into the receive buffer
                _buffer[_nextIn] = value;
                if (++_nextIn > BufferSize)
                    _nextIn = 1;
                break;
            case 0xD9:
                _romPos = value;
                break;
            case 0xDA:
                if (_romPos < _usbPath.Length)
                    _usbPath[_romPos] = value;
                break;
            case 0xDB:
                _nextOut = value;
                break;
            case 0xDC:
                _buffer[2000] = value;
                break;
            case 0xDD:                                  // name of a file
                if (_romPos == 1)
                    Array.Clear(_usbFileName, 1, 13);
                _usbFileName[_romPos] = value;
                if (_romPos < 13)
                    _romPos++;
                break;
            case 0xDE:
                _nextIn = value;
                break;
            case 0xDF:
                _expMode = value;
                break;
            case 0x63:
                _nextOut = 2800;
                break;
        }
        _romPos = Math.Clamp(_romPos, (byte)0, (byte)40);
        return value;
    }

    /// <summary>OUT &amp;DFxx (selection of an upper ROM), seen by the PIC.</summary>
    byte SelectRom(byte value)
    {
        if (_disableBoard == 100)
            return value;
        if (value == 7 && (_romEnable || _cpc464))
        {
            // direct mode, |464: the ROM of the board takes the place of AMSDOS (its own copy of AMSDOS or ParaDOS)
            _realRom = 0;
            return _romNumber == 7 ? value : (byte)RomSlot;
        }
        _realRom = _romNumber;
        return value;
    }

    /// <summary>OUT &amp;FBD1: the commands of the PIC.</summary>
    void Control(byte value)
    {
        switch (value)
        {
            case 0:                                     // reset of the interface
                Reset(false);
                break;
            case 1:
                _nextIn = _nextOut = 1;
                break;
            case 2:
                _fileTransfer = true;
                _transferMode = false;
                _nextIn = _nextOut = 1;
                break;
            case 3:
                _fileTransfer = false;
                _nextIn = _nextOut = 1;
                break;
            case 29:
                _fileTransfer = true;
                _transferMode = true;
                _nextIn = _nextOut = 1;
                break;
            case 4:
                _romEnable = false;
                _realRom = _romNumber;
                _codeExecution = false;
                _fileTransfer = false;
                break;
            case 5:
                _romEnable = true;
                SetFdc(false);
                _realRom = _romNumber;
                _codeExecution = false;
                _dataPosition = 1;
                if (_usbStick)
                    _usbActive = 100;
                break;
            case 6:
                if (_fdcEnable)
                {
                    SetFdc(false);
                    _romEnable = true;
                }
                else
                {
                    _romEnable = false;
                    SetFdc(true);
                }
                break;
            case 7:
                SetFdc(false);
                break;
            case 8:
                _usbDskOpen = false;
                _usbStick = false;
                _usbActive = 0;
                break;
            case 9:
                _realRom = _romNumber;
                break;
            case >= 10 and <= 23:
                SetSpeed(value);
                break;
            case 30:
                Report();
                break;
            case 31:
                ImageSlotReport();
                break;
            case 40:
                _isEmpty = 0;
                break;
            case 41:
                _isEmpty = 1;
                break;
            case 50:                                    // |464: AMSDOS or ParaDOS of the board, FDC emulation
                _cpc464 = true;
                _usbDskOpen = false;
                _romEnable = false;
                SetFdc(true);
                break;
            case 51:
                _usbDskOpen = false;
                if (_usbStick)
                {
                    _usbStick = false;
                    _usbActive = 0;
                }
                else
                {
                    _usbStick = true;
                    _usbActive = 100;
                }
                break;
            case 52:
                _usbDskOpen = false;
                break;
            case 53:
                Array.Clear(_usbPath, 1, 27);
                _romPos = 1;
                break;
            case 54:
                _usbDskOpen = false;
                _romEnable = false;
                break;
            case 55:
                Array.Clear(_usbFileName, 1, 13);
                _romPos = 1;
                break;
            case 60:                                    // write into the EEPROM from the receive buffer
                int size = Math.Min(_buffer[_nextOut] + 256 * _buffer[Math.Min(_nextOut + 1, BufferSize)], 1021);
                _nextOut += 2;
                for (int a = 0; a < size; a++)
                {
                    WriteEeprom(a, _buffer[_nextOut]);
                    if (++_nextOut > BufferSize)
                        _nextOut = 1;
                }
                SaveEeprom();
                break;
            case 61:
                _eepromAddress = 0;
                break;
            case 70:
                int n = 1;
                while (n < 14 && _imgName[0][n] > 31)
                {
                    _usbFileName[n] = _imgName[0][n];
                    n++;
                }
                _usbDskOpen = false;
                if (n > 1)
                    Array.Clear(_usbFileName, n, 14 - n);
                SelectImage(1);
                break;
            case 71:
            case 72:
            case 73:
                SelectImage((byte)(value - 69));
                break;
            case 80:
                _dosSel = true;
                WriteEeprom(1022, (byte)((_eeprom[1022] & 0xBF) | 0x40));
                if (_usbStick)
                    _usbActive = 100;
                break;
            case 81:
                _dosSel = false;
                WriteEeprom(1022, (byte)(_eeprom[1022] & 0xBF));
                if (_usbStick)
                    _usbActive = 100;
                break;
            case 90:
                _usbActive = 100;
                break;
            case 91:
                _usbActive = 0;
                break;
            case 92:                                    // USB key on at the start
                SaveSetting(1023, 128);
                break;
            case 93:
                SaveSetting(1023, 0);
                break;
            case 65:                                    // back to the root at a reset
                SaveSetting(1022, 0);
                break;
            case 66:
                SaveSetting(1022, 128);
                break;
            case 100:
                _disableBoard = 100;
                break;
            case 101:
                _disableBoard = 10;
                break;
        }
    }

    /// <summary>
    /// Button of the board (change_img of the PIC): the next image slot that has a name (after 4: the 1), whose name
    /// becomes that of the image of the FDC emulation. Returns the slot, 0 when no other slot has an image.
    /// </summary>
    public int PressImageButton()
    {
        byte start = _imgPos;
        byte slot = _imgPos;
        while (true)
        {
            slot = slot < 4 ? (byte)(slot + 1) : (byte)1;
            if (slot == start)
                return 0;
            byte[] img = _imgName[slot - 1];
            if (img[1] <= 31)
                continue;
            int n = 1;
            while (n < 14 && img[n] > 31)
            {
                _usbFileName[n] = img[n];
                n++;
            }
            Array.Clear(_usbFileName, n, 14 - n);
            _usbDskOpen = false;
            SelectImage(slot);
            return slot;
        }
    }

    /// <summary>Image slot 1-4 (OUT &amp;FBD1,70-73, the button of the board): the image of the FDC emulation changes.</summary>
    void SelectImage(byte slot)
    {
        _imgPos = slot;
        if (_fdcEnable)
            FdcChanged?.Invoke();
    }

    void SetFdc(bool on)
    {
        if (_fdcEnable == on)
            return;
        _fdcEnable = on;
        FdcChanged?.Invoke();
    }

    void SetSpeed(byte code)
    {
        if (code != _serSpeed && (code != 12 || !_usbStick))
            WriteEeprom(1023, (byte)((_eeprom[1023] & 0xE0) + code));
        _serSpeed = code;
    }

    void SaveSetting(int address, byte bit7)
    {
        WriteEeprom(address, (byte)((_eeprom[address] & 0x7F) + bit7));
    }

    void WriteEeprom(int address, byte value)
    {
        if (_eeprom[address] == value)
            return;
        _eeprom[address] = value;
        if (address >= 1022)
            SaveEeprom();
    }

    void SaveEeprom()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_eepromFile));
            File.WriteAllBytes(_eepromFile, _eeprom);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>A read of a port of the board: false when the port is not one of the board.</summary>
    public bool In(ushort port, out byte value)
    {
        value = 0xFF;
        if (port >> 8 != 0xFB)
            return false;
        switch (port & 0xFF)
        {
            case 0xD0:                                  // a byte of the receive buffer
                value = NextOutByte();
                return true;
            case 0xD1:                                  // a byte is there: 255, otherwise is_empty (1)
                value = _nextIn == _nextOut ? _isEmpty : (byte)255;
                return true;
            case 0xD2:                                  // the EEPROM, byte after byte
                value = _eeprom[_eepromAddress];
                if (_eepromAddress < 1022)
                    _eepromAddress++;
                return true;
            case 0xD3:                                  // a character of the path
                value = _usbPath[Math.Min((int)_romPos, 40)];
                if (_romPos < 27)
                    _romPos++;
                return true;
            case 0xD4:
                value = _usbFileName[Math.Min((int)_romPos, 13)];
                if (_romPos < 13)
                    _romPos++;
                return true;
            case 0xD5:
                value = _imgPos;
                return true;
            case 0xD6:
                value = _romPos;
                return true;
            case 0xD7:
                value = _buffer[2000];
                return true;
            case 0xD8:
                value = _romNumber;
                return true;
            case 0xD9:                                  // direct mode
                value = (byte)(_romEnable ? 1 : 0);
                return true;
            case 0xDA:                                  // MC BOOT
                value = _loByte ? _jpRomTable[1] : _jpRomTable[2];
                _loByte = !_loByte;
                return true;
            case 0xDB:                                  // MC START
                value = _loByte ? _jpRomTable[3] : _jpRomTable[4];
                _loByte = !_loByte;
                return true;
            case 0xDC:
                value = _basicByte;
                return true;
            case 0xDD:
                value = _serSpeed;
                return true;
            case 0xDE:                                  // USB key on
                value = (byte)(_usbStick ? 1 : 0);
                return true;
            case 0xDF:                                  // FDC emulation on
                value = (byte)(_fdcEnable ? 1 : 0);
                return true;
            case 0xC4:                                  // USB key on (start code)
                value = (byte)(_usbStick ? 1 : 0);
                return true;
            case 0xC0:                                  // SNA: backwards in the buffer
                value = _buffer[Math.Clamp(_nextOut, 0, BufferSize)];
                _nextOut--;
                return true;
            case 0xC1:                                  // SNA
                value = _buffer[Math.Clamp(_nextIn, 0, BufferSize)];
                _nextIn++;
                return true;
            case 0xC2:                                  // |FDC: is the image a DSK?
                _nextIn = _nextOut = 1;
                _usbDskOpen = ImagePath() is string path && Ch376Serial.IsDskImage(path);
                value = (byte)(_usbDskOpen ? 1 : 0);
                return true;
            case 0xC3:
                value = _expMode;
                return true;
            case 0xC6:                                  // USB key on at the start
                value = (byte)(_eeprom[1023] & 0x80);
                return true;
        }
        return false;
    }

    /// <summary>|STAT (OUT &amp;FBD1,30): the state of the board into the receive buffer.</summary>
    void Report()
    {
        string speed = _serSpeed switch
        {
            22 => "1000000",
            21 => "921600",
            10 => "300",
            11 => "2400",
            12 => "9600",
            13 => "19200",
            14 => "38400",
            15 => "57600",
            16 => "115200",
            17 => "230400",
            18 => "460800",
            19 => "576000",
            20 => "31250",
            _ => "1065600",
        };
        PushString("Serial Port Speed:" + speed);
        AddLine();
        PushString("Interface Rom Number:" + _romNumber + " (Rev.7g)");
        AddLine();
        PushString("Direct Mode:" + (_romEnable ? "ON (Ret" : "OFF (Ret") + "2Root Dir:");
        YesNo(1022);
        PushString("765 FDC Emulation:" + (_fdcEnable ? "ON" : "OFF"));
        AddLine();
        PushString("USB Device Enabled:" + (_usbStick ? "ON" : "OFF") + " (Auto:");
        YesNo(1023);
        PushString("DOS Emulation:" + (_dosSel ? "AMSDOS" : "PARADOS"));
        AddLine();
        Push(0);
    }

    void YesNo(int address)
    {
        PushString((_eeprom[address] & 0x80) != 0 ? "Yes)" : "No)");
        AddLine();
    }

    /// <summary>|SMG (OUT &amp;FBD1,31): the 4 image slots into the receive buffer.</summary>
    void ImageSlotReport()
    {
        for (int slot = 1; slot <= 4; slot++)
        {
            PushString("Image Slot " + slot + ":");
            byte[] img = _imgName[slot - 1];
            if (img[1] > 31)
                for (int i = 1; i < 14 && img[i] > 31; i++)
                    Push(img[i]);
            else
                PushString("Empty");
            AddLine();
        }
        PushString("Current Selected:");
        Push((byte)(_imgPos + 48));
        AddLine();
        Push(0);
    }

    // ------------------------------------------------------------------ images
    /// <summary>The current folder of the board (usb_path: "/DIR1/DIR2/"...): its names.</summary>
    string[] PathNames()
    {
        StringBuilder sb = new();
        for (int i = 1; i < _usbPath.Length && _usbPath[i] != 0; i++)
            sb.Append((char)_usbPath[i]);
        return sb.ToString().Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>File of the PC of the image of the FDC emulation (the name of the current slot, in the folder of the board).</summary>
    public string ImagePath()
    {
        StringBuilder sb = new();
        for (int i = 1; i < 14 && _usbFileName[i] > 31; i++)
            sb.Append((char)_usbFileName[i]);
        return sb.Length == 0 ? null : _ch376.Resolve(PathNames(), sb.ToString());
    }

    /// <summary>Name of the image of the FDC emulation (as the CPC gave it).</summary>
    public string ImageName
    {
        get
        {
            StringBuilder sb = new();
            for (int i = 1; i < 14 && _usbFileName[i] > 31; i++)
                sb.Append((char)_usbFileName[i]);
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------ ROM
    /// <summary>
    /// A read of the CPU in the ROM of the board (ROM_READ_CODE of the PIC): <paramref name="address"/> from &amp;C000. The
    /// PIC follows the reads: some addresses switch the table it serves (pieces of code, games...).
    /// </summary>
    public byte ReadRom(int address)
    {
        if (_disableBoard == 100)
            return 0xFF;
        int cpcAddress = address & 0x3FFF;
        if (_cpc464)
            return DosTable(cpcAddress + 1);
        if (_codeExecution)
        {
            _dataPosition = cpcAddress - _selRomAddress;
            if (_dataPosition < 0 || _dataPosition > _codeLength)
                return DosTable(cpcAddress);
            string code = _codeSelection switch
            {
                0 => "START_CODE",
                1 => "CAS_OPEN",
                2 => "CAS_DIRECT",
                6 => "CAS_OUT_OPEN",
                7 => "CAS_OUT_DIRECT",
                3 => "CAS_IN_CLOSE",
                10 => "CAS_OUT_CLOSE",
                4 => "CAS_IN_CHAR",
                12 => "CAS_EOF",
                13 => "CAS_OUT_CHAR",
                11 => "CAS_CATALOGUE",
                _ => null,
            };
            if (_codeSelection == 9)
            {
                _codeExecution = false;
                return 201;
            }
            if (code != null)
            {
                if (_dataPosition == _codeLength)
                    _codeExecution = false;
                return ReadTable(code, _dataPosition);
            }
        }
        if (_realRom == _romNumber)
            return RsxRom(cpcAddress);
        _selRomAddress = cpcAddress - 1;
        foreach ((int entry, byte selection, int length, string table) in CodeEntries)
            if (cpcAddress == entry)
            {
                _codeExecution = true;
                _codeSelection = selection;
                _codeLength = length;
                return ReadTable(table, 1);
            }
        if (_romEnable)
        {
            if (cpcAddress is 0x015 or 0x018 or 0x01B)  // |TAPE...: RET
                return 201;
            if (cpcAddress == 0x2AC)
            {
                _codeExecution = true;
                _codeSelection = 9;
                _codeLength = 2;
                return 63;
            }
        }
        return DosTable(cpcAddress + 1);
    }

    byte DosTable(int index) => ReadTable(_dosSel ? _amsdos : _parados, index);

    /// <summary>The ROM of the board, with the tables served after a read of some addresses.</summary>
    byte RsxRom(int cpcAddress)
    {
        _dataWord = cpcAddress + 1;
        string table;
        switch (_gameSelect)
        {
            case 0:
                if (cpcAddress >= BaseAddr && cpcAddress <= BaseAddr + 30)
                    foreach ((int offset, byte select, int length) in TableTriggers)
                        if (cpcAddress == BaseAddr + offset)
                        {
                            _gameSelect = select;
                            _codeLength = length;
                        }
                if (cpcAddress >= 0x3C00)               // EEPROM
                    return _eeprom[cpcAddress & 0x3FF];
                return ReadTable(_rom, _dataWord);
            case 6:
                if (_dataWord == _codeLength)
                    _gameSelect = 7;
                return ReadTable("GORILLA1", _dataWord);
            case 7:
                if (_dataWord == 0x37)
                    _gameSelect = 0;
                return ReadTable("GORILLA2", _dataWord);
            case 10: table = "RSX_COMMAND_TABLE"; break;
            case 1: table = "GALAGA"; break;
            case 2: table = "TERMINAL"; break;
            case 3: table = "HELP_TABLE"; break;
            case 4: table = "PACMAN"; break;
            case 5: table = "SET_WIFI"; break;
            case 8: table = "FORMAT_DISK"; break;
            case 11: table = "COMM_TABLE"; break;
            case 9: table = "GET_IMAGE"; break;
            case 12: table = "FORMAT_IMAGE"; break;
            default:
                return ReadTable(_rom, _dataWord);
        }
        if (_dataWord == _codeLength)
            _gameSelect = 0;
        return ReadTable(table, _dataWord);
    }
}
