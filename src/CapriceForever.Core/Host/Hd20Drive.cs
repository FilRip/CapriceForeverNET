// CapriceForever.Core - The Dobbertin HD20: a hard disc of 21 MB (614 cylinders, 4 heads, 17 sectors of 512 bytes)
// behind a SASI controller, driven by X-DDOS 2.10 (the ROM of the HD20) and FutureOS. Its disc is an image file:
// the sectors in order, ((cylinder x 4 + head) x 17 + sector) x 512 (HD20_01.IMG of TMTLOGIC: 21,377,024 bytes,
// its four CP/M drives E: to H: at the cylinders 0, 153, 306 and 459). After hd20.cpp of CPCSyntaxError.
//   &FBE0  data: the 6 bytes of the command, the bytes of the sectors, then the status byte
//   &FBE1  read: the phase of the bus (bit 0 REQ, bit 1 I/O, bit 2 C/D, bit 3 BSY): &0D command, &09 data out,
//          &0B data in, &0F status, 0 bus free
//   &FBE2  write: select (a command follows); read: 1, the HD20 is there (X-DDOS &EED2)
//   &FBE3, &FBE4  write: the controller back to bus free (start of X-DDOS)
// Commands: &00 test unit ready, &01 recalibrate, &03 request sense (4 bytes), &06 format track, &08 read, &0A write,
// &0B seek, &0C drive parameters (8 bytes follow). Their address: the head, then 2 bits of cylinder above 6 of
// sector, then the low 8 bits of the cylinder; then the number of sectors (0: 256). The status byte is 0, or 2 when
// the command failed (request sense then gives the reason). The writes go straight into the file.
using System;
using System.IO;

namespace CapriceForever.Core.Host;

public sealed class Hd20Drive : IDisposable
{
    public const int Cylinders = 614, Heads = 4, Sectors = 17, SectorSize = 512;
    /// <summary>Size of the image of a whole disc (21,377,024 bytes).</summary>
    public const long ImageSize = (long)Cylinders * Heads * Sectors * SectorSize;
    public const int FirstPort = 0xFBE0, LastPort = 0xFBE4;

    // the reasons given by request sense: the usual codes of the SASI controllers (Xebec)
    const int SenseNone = 0x00, SenseRead = 0x11, SenseBadCommand = 0x20, SenseBadAddress = 0x21;

    const int BusFree = 0, Command = 0x0D, DataOut = 0x09, DataIn = 0x0B, Status = 0x0F;

    readonly FileStream _file;
    readonly uint _sectorsOnDisc;
    readonly byte[] _cdb = new byte[6];
    int _cdbLength;
    byte[] _buffer = [];
    int _at;
    int _phase = BusFree;
    int _statusByte, _sense, _opcode, _count;
    uint _lba;

    /// <summary>Full path of the image.</summary>
    public string Path { get; }

    /// <summary>The image could only be opened for reading: the writes fail.</summary>
    public bool ReadOnly { get; }

    /// <summary>Frames since the last read or write of sectors (the light of the disc).</summary>
    public int Activity { get; set; }

    /// <summary>Opens an image (read and write, else read only). Throws when it is missing or shorter than a sector.</summary>
    public Hd20Drive(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        try
        {
            _file = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        }
        catch (UnauthorizedAccessException)
        {
            _file = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            ReadOnly = true;
        }
        if (_file.Length < SectorSize)
        {
            _file.Dispose();
            throw new InvalidDataException(Lang.F("Hd20.TooSmall", Path));
        }
        _sectorsOnDisc = (uint)(_file.Length / SectorSize);
    }

    /// <summary>A new image of a whole disc, its sectors filled with &amp;E5 (empty CP/M drives).</summary>
    public static void Create(string path)
    {
        string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        byte[] track = new byte[Sectors * SectorSize];
        Array.Fill(track, (byte)0xE5);
        using FileStream f = new(path, FileMode.Create, FileAccess.Write);
        for (int t = 0; t < Cylinders * Heads; t++)
            f.Write(track);
    }

    /// <summary>The ports of the HD20 (&amp;FBE0-&amp;FBE4).</summary>
    public static bool HandlesPort(ushort port) => port >= FirstPort && port <= LastPort;

    /// <summary>Reset of the CPC (or &amp;FBE3 / &amp;FBE4): the bus free.</summary>
    public void Reset()
    {
        _phase = BusFree;
        _cdbLength = 0;
        _buffer = [];
        _at = 0;
    }

    public byte In(ushort port)
    {
        switch (port)
        {
            case 0xFBE0:
                if (_phase == DataIn)
                {
                    byte v = _at < _buffer.Length ? _buffer[_at++] : (byte)0;
                    if (_at >= _buffer.Length)
                    {
                        _buffer = [];
                        _at = 0;
                        _phase = Status;
                    }
                    return v;
                }
                if (_phase == Status)
                {
                    _phase = BusFree;
                    return (byte)_statusByte;
                }
                return 0xFF;
            case 0xFBE1:
                return (byte)_phase;
            case 0xFBE2:
                return 1;
            default:
                return 0xFF;
        }
    }

    public void Out(ushort port, byte value)
    {
        switch (port)
        {
            case 0xFBE0:
                if (_phase == Command)
                {
                    _cdb[_cdbLength++] = value;
                    if (_cdbLength == _cdb.Length)
                        Execute();
                }
                else if (_phase == DataOut)
                {
                    if (_at < _buffer.Length)
                        _buffer[_at++] = value;
                    if (_at >= _buffer.Length)
                    {
                        if (_opcode == 0x0A)
                            Finish(WriteSectors(_lba, _count, _buffer), ReadOnly ? SenseRead : SenseBadAddress);
                        else
                            Finish(true);                       // drive parameters: the image gives them already
                    }
                }
                return;
            case 0xFBE2:                                        // select: a new command
                _cdbLength = 0;
                _buffer = [];
                _at = 0;
                _phase = Command;
                return;
            case 0xFBE3:
            case 0xFBE4:
                Reset();
                return;
        }
    }

    /// <summary>The sector of the address of the command (false: head or sector out of the disc).</summary>
    bool Address(out uint lba)
    {
        int head = _cdb[1] & 0x1F;
        int sector = _cdb[2] & 0x3F;
        uint cylinder = (uint)(_cdb[2] & 0xC0) << 2 | _cdb[3];
        lba = (cylinder * Heads + (uint)head) * Sectors + (uint)sector;
        return head < Heads && sector < Sectors;
    }

    void Execute()
    {
        _opcode = _cdb[0];
        _count = _cdb[4] != 0 ? _cdb[4] : 256;
        _buffer = [];
        _at = 0;
        switch (_opcode)
        {
            case 0x00:                                          // test unit ready
            case 0x01:                                          // recalibrate
                Finish(true);
                return;
            case 0x0B:                                          // seek
                Finish(Address(out uint sought) && sought < _sectorsOnDisc, SenseBadAddress);
                return;
            case 0x03:                                          // request sense: the reason, then the address
                _buffer = [(byte)_sense, _cdb[1], _cdb[2], _cdb[3]];
                _sense = SenseNone;
                _statusByte = 0;
                _phase = DataIn;
                return;
            case 0x08:                                          // read
                if (!Address(out _lba))
                {
                    Finish(false, SenseBadAddress);
                    return;
                }
                _buffer = new byte[_count * SectorSize];
                if (!ReadSectors(_lba, _count, _buffer))
                {
                    Finish(false, _lba + (uint)_count > _sectorsOnDisc ? SenseBadAddress : SenseRead);
                    return;
                }
                _statusByte = 0;
                _phase = DataIn;
                return;
            case 0x0A:                                          // write: the bytes come next
                if (!Address(out _lba))
                {
                    Finish(false, SenseBadAddress);
                    return;
                }
                _buffer = new byte[_count * SectorSize];
                _phase = DataOut;
                return;
            case 0x0C:                                          // drive parameters: 8 bytes come next
                _buffer = new byte[8];
                _phase = DataOut;
                return;
            case 0x06:                                          // format track: its sectors filled with &E5
            {
                if (!Address(out uint track))
                {
                    Finish(false, SenseBadAddress);
                    return;
                }
                byte[] blank = new byte[Sectors * SectorSize];
                Array.Fill(blank, (byte)0xE5);
                Finish(WriteSectors(track - track % Sectors, Sectors, blank), SenseBadAddress);
                return;
            }
            default:
                Finish(false, SenseBadCommand);
                return;
        }
    }

    void Finish(bool ok, int senseCode = SenseNone)
    {
        _statusByte = ok ? 0 : 2;
        _sense = ok ? SenseNone : senseCode;
        _buffer = [];
        _at = 0;
        _phase = Status;
    }

    bool ReadSectors(uint first, int n, byte[] to)
    {
        if (first + (uint)n > _sectorsOnDisc)
            return false;
        try
        {
            _file.Position = (long)first * SectorSize;
            _file.ReadExactly(to, 0, n * SectorSize);
            Activity = 1;
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    bool WriteSectors(uint first, int n, byte[] from)
    {
        if (ReadOnly || first + (uint)n > _sectorsOnDisc)
            return false;
        try
        {
            _file.Position = (long)first * SectorSize;
            _file.Write(from, 0, n * SectorSize);
            _file.Flush();
            Activity = 2;
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public void Dispose() => _file.Dispose();
}
