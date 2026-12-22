// CapriceForever.Core - CH376 USB host module on a serial port (that of the USIfAC II): the USB key is a folder of the PC.
// The host sends &57 &AB, the command, its parameters; the CH376 answers by the serial port, the status of an operation
// (interrupt) being sent by itself when the operation ends (USB_INT_SUCCESS &14, USB_INT_DISK_READ &1D...). Files and
// folders are seen with 8.3 names in upper case ("LONGNA~1.DSK" for a longer name of the PC); the CPC can not go out
// of the folder. The files of the emulator for the board (its EEPROM) are in a folder ".usifac" that is not listed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed class Ch376Serial : IDisposable
{
    /// <summary>Folder of the USB key with the files of the emulator for the board (not seen by the CPC).</summary>
    public const string PrivateFolder = ".usifac";

    // statuses (interrupts) and answers
    const byte IntSuccess = 0x14, IntConnect = 0x15, IntDiskRead = 0x1D, IntDiskWrite = 0x1E, IntDiskErr = 0x1F;
    const byte ErrOpenDir = 0x41, ErrMissFile = 0x42, ErrFoundName = 0x43, RetSuccess = 0x51, RetAbort = 0x5F;
    const int Chunk = 255, Sector = 512;

    readonly Action<byte> _send;
    readonly List<byte> _command = [];
    int _sync;                                        // 0: wait &57, 1: wait &AB, 2: command and its parameters
    byte _status = IntSuccess;

    string _folder;                                   // current folder (full path)
    FileStream _file;                                 // open file
    string _fileName = "";                            // SET_FILE_NAME
    readonly List<(string Short, FileSystemInfo Info)> _enum = [];
    int _enumIndex;
    byte[] _data = [];                                // for RD_USB_DATA0
    long _readLeft, _writeLeft;
    int _writeExpected = -1;                          // WR_REQ_DATA: bytes still awaited
    readonly List<byte> _written = [];

    public string Root { get; }

    /// <summary>Commands run since the start.</summary>
    public int Commands { get; private set; }

    public Ch376Serial(string root, Action<byte> send)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        try
        {
            Directory.CreateDirectory(Root);
        }
        catch (Exception)
        {
        }
        _send = send;
        _folder = Root;
    }

    public void Dispose() => CloseFile();

    /// <summary>Reset of the module (power on).</summary>
    public void Reset()
    {
        CloseFile();
        _folder = Root;
        _sync = 0;
        _command.Clear();
        _writeExpected = -1;
        _readLeft = _writeLeft = 0;
        _data = [];
    }

    void CloseFile()
    {
        _file?.Dispose();
        _file = null;
    }

    /// <summary>A DSK image (header "MV - CPC" or "EXTENDED").</summary>
    public static bool IsDskImage(string path)
    {
        try
        {
            using FileStream f = File.OpenRead(path);
            byte[] head = new byte[8];
            if (f.Read(head, 0, 8) != 8)
                return false;
            string s = Encoding.ASCII.GetString(head);
            return s == "MV - CPC" || s == "EXTENDED";
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ bytes of the serial port
    /// <summary>A byte sent by the host.</summary>
    public void Write(byte b)
    {
        if (_writeExpected > 0)
        {
            // data of WR_REQ_DATA
            _written.Add(b);
            if (--_writeExpected == 0)
                WriteData();
            return;
        }
        switch (_sync)
        {
            case 0:
                if (b == 0x57)
                    _sync = 1;
                return;
            case 1:
                _sync = b == 0xAB ? 2 : b == 0x57 ? 1 : 0;
                _command.Clear();
                return;
        }
        // a name not ended (the CPC leaves a SET_FILE_NAME begun): &57 &AB starts the next command
        if (b == 0xAB && _command.Count >= 2 && _command[0] == 0x2F && _command[^1] == 0x57)
        {
            _command.Clear();
            return;
        }
        _command.Add(b);
        if (Complete())
        {
            _sync = 0;
            Commands++;
            Execute();
        }
    }

    /// <summary>The command and all its parameters are there.</summary>
    bool Complete()
    {
        int n = _command.Count - 1;
        return _command[0] switch
        {
            0x06 or 0x0A or 0x15 or 0x36 or 0x37 or 0x4B or 0x4C => n >= 1,
            0x02 or 0x0B or 0x3A or 0x3C => n >= 2,
            0x0C => n >= 1,
            0x0D => n >= 5,
            0x39 or 0x4A => n >= 4,
            0x54 or 0x56 => n >= 5,
            0x2C => n >= 1 && n >= 1 + _command[1],
            0x2E => n >= 2 && n >= 2 + _command[2],
            0x2F => n >= 1 && _command[^1] == 0,
            _ => true,
        };
    }

    void Send(byte b) => _send(b);

    void Interrupt(byte status)
    {
        _status = status;
        Send(status);
    }

    void Execute()
    {
        byte cmd = _command[0];
        switch (cmd)
        {
            case 0x01:                                  // GET_IC_VER
                Send(0x43);
                break;
            case 0x02:                                  // SET_BAUDRATE
                Send(RetSuccess);
                break;
            case 0x05:                                  // RESET_ALL
                CloseFile();
                _folder = Root;
                break;
            case 0x06:                                  // CHECK_EXIST
                Send((byte)~_command[1]);
                break;
            case 0x0A:                                  // READ_VAR8
                Send(0);
                break;
            case 0x0C:                                  // GET_FILE_SIZE
                long size = _file?.Length ?? 0;
                for (int i = 0; i < 4; i++)
                    Send((byte)(size >> (8 * i)));
                break;
            case 0x0D:                                  // SET_FILE_SIZE
                if (_file != null)
                    _file.SetLength((uint)(_command[2] | _command[3] << 8 | _command[4] << 16 | _command[5] << 24));
                break;
            case 0x15:                                  // SET_USB_MODE
                Send(RetSuccess);
                if (_command[1] is 6 or 7)
                    Interrupt(IntConnect);
                break;
            case 0x22:                                  // GET_STATUS
                Send(_status);
                break;
            case 0x27:                                  // RD_USB_DATA0
            case 0x28:
                Send((byte)_data.Length);
                foreach (byte b in _data)
                    Send(b);
                _data = [];
                break;
            case 0x2C:                                  // WR_HOST_DATA
            case 0x2E:                                  // WR_OFS_DATA
                break;
            case 0x2D:                                  // WR_REQ_DATA
                int n = (int)Math.Min(Math.Min(_writeLeft, Chunk), Sector - (_file?.Position ?? 0) % Sector);
                Send((byte)n);
                _written.Clear();
                _writeExpected = n;
                if (n == 0)
                    _writeExpected = -1;
                break;
            case 0x2F:                                  // SET_FILE_NAME
                _fileName = Encoding.ASCII.GetString(_command.Skip(1).Take(_command.Count - 2).ToArray());
                break;
            case 0x30:                                  // DISK_CONNECT
            case 0x31:                                  // DISK_MOUNT
            case 0x3E:                                  // DISK_CAPACITY
                _data = cmd == 0x31 ? Encoding.ASCII.GetBytes("\0\0\0\0\0\0\0\0CAPRICE USIFAC KEY      1.00".PadRight(36)) : [0, 0, 0x40, 0];
                Interrupt(IntSuccess);
                break;
            case 0x3F:                                  // DISK_QUERY
                _data = [0, 0, 0x40, 0, 0, 0, 0x3C, 0, 0x0C];
                Interrupt(IntSuccess);
                break;
            case 0x32:
                Interrupt(FileOpen());
                break;
            case 0x33:                                  // FILE_ENUM_GO
                Interrupt(NextEntry());
                break;
            case 0x34:
                Interrupt(FileCreate());
                break;
            case 0x35:
                Interrupt(FileErase());
                break;
            case 0x36:                                  // FILE_CLOSE
                CloseFile();
                Interrupt(IntSuccess);
                break;
            case 0x37:                                  // DIR_INFO_READ
                _data = _file != null ? DirInfo(ShortNameOf(_file.Name), new FileInfo(_file.Name)) : new byte[32];
                Interrupt(IntSuccess);
                break;
            case 0x38:                                  // DIR_INFO_SAVE
                Interrupt(IntSuccess);
                break;
            case 0x39:                                  // BYTE_LOCATE
                uint offset = (uint)(_command[1] | _command[2] << 8 | _command[3] << 16 | _command[4] << 24);
                if (_file != null)
                    _file.Position = offset == 0xFFFFFFFF ? _file.Length : Math.Min(offset, _file.Length);
                _data = [0, 0, 0, 0];
                Interrupt(_file != null ? IntSuccess : IntDiskErr);
                break;
            case 0x3A:                                  // BYTE_READ
                if (_file == null)
                {
                    Interrupt(IntDiskErr);
                    break;
                }
                _readLeft = Math.Min(_command[1] | _command[2] << 8, _file.Length - _file.Position);
                Interrupt(ReadChunk());
                break;
            case 0x3B:                                  // BYTE_RD_GO
                Interrupt(ReadChunk());
                break;
            case 0x3C:                                  // BYTE_WRITE
                if (_file == null)
                {
                    Interrupt(IntDiskErr);
                    break;
                }
                _writeLeft = _command[1] | _command[2] << 8;
                Interrupt(_writeLeft > 0 ? IntDiskWrite : IntSuccess);
                break;
            case 0x3D:                                  // BYTE_WR_GO
                Interrupt(_writeLeft > 0 && _file != null ? IntDiskWrite : IntSuccess);
                break;
            case 0x40:
                Interrupt(DirCreate());
                break;
            case 0x4A:                                  // SEC_LOCATE
            case 0x4B:                                  // SEC_READ
            case 0x4C:                                  // SEC_WRITE
            case 0x54:                                  // DISK_READ
            case 0x56:                                  // DISK_WRITE
                Interrupt(IntDiskErr);
                break;
            case 0x50:
                Send(RetAbort);
                break;
        }
    }

    // ------------------------------------------------------------------ reading and writing
    /// <summary>The next piece of BYTE_READ for RD_USB_DATA0 (at most 255 bytes, not over a sector).</summary>
    byte ReadChunk()
    {
        if (_file == null || _readLeft <= 0)
        {
            _readLeft = 0;
            return IntSuccess;
        }
        int n = (int)Math.Min(Math.Min(_readLeft, Chunk), Sector - _file.Position % Sector);
        byte[] data = new byte[n];
        int read = _file.Read(data, 0, n);
        if (read <= 0)
        {
            _readLeft = 0;
            return IntSuccess;
        }
        _data = read == n ? data : data[..read];
        _readLeft -= read;
        return IntDiskRead;
    }

    void WriteData()
    {
        _writeExpected = -1;
        if (_file == null)
            return;
        try
        {
            _file.Write(_written.ToArray());
            _file.Flush();
        }
        catch (Exception)
        {
        }
        _writeLeft -= _written.Count;
        _written.Clear();
    }

    // ------------------------------------------------------------------ names and folders
    static bool IsShortName(string name)
    {
        int dot = name.LastIndexOf('.');
        string body = dot < 0 ? name : name[..dot], ext = dot < 0 ? "" : name[(dot + 1)..];
        return body.Length is >= 1 and <= 8 && ext.Length <= 3 && name.Count(c => c == '.') <= 1
               && name.All(c => c > ' ' && c < 127 && "\"*+,/:;<=>?[\\]|".IndexOf(c) < 0);
    }

    bool IsRoot(string folder) =>
        string.Equals(Path.TrimEndingDirectorySeparator(folder), Root, StringComparison.Ordinal);

    /// <summary>The entries of a folder with the 8.3 names the CPC sees ("." and ".." first in a sub-folder).</summary>
    List<(string Short, FileSystemInfo Info)> Entries(string folder, bool dots = true)
    {
        List<(string, FileSystemInfo)> list = [];
        DirectoryInfo dir;
        try
        {
            dir = new DirectoryInfo(folder);
            if (!dir.Exists)
                return list;
            if (dots && !IsRoot(folder))
            {
                list.Add((".", dir));
                list.Add(("..", dir.Parent ?? dir));
            }
            List<FileSystemInfo> all =
            [
                .. dir.EnumerateFileSystemInfos()
                    .Where(e => !e.Name.StartsWith('.') && (e.Attributes & (FileAttributes.System | FileAttributes.Hidden)) == 0)
                    .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
            ];
            HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
            foreach (FileSystemInfo e in all.Where(e => IsShortName(e.Name)))
                used.Add(e.Name.ToUpperInvariant());
            foreach (FileSystemInfo e in all)
            {
                string name = IsShortName(e.Name) ? e.Name.ToUpperInvariant() : LongToShort(e.Name, used);
                if (name != null)
                    list.Add((name, e));
            }
        }
        catch (Exception)
        {
        }
        return list;
    }

    static string LongToShort(string longName, HashSet<string> used)
    {
        static string Clean(string s) => new(s.ToUpperInvariant().Where(c => c > ' ' && c < 127 && "\"*+,./:;<=>?[\\]|".IndexOf(c) < 0).ToArray());
        int dot = longName.LastIndexOf('.');
        string body = Clean(dot > 0 ? longName[..dot] : longName), ext = dot > 0 ? Clean(longName[(dot + 1)..]) : "";
        if (body.Length == 0)
            body = "FILE";
        if (ext.Length > 3)
            ext = ext[..3];
        for (int n = 1; n < 1000; n++)
        {
            string tail = "~" + n;
            string candidate = body[..Math.Min(body.Length, 8 - tail.Length)] + tail + (ext.Length > 0 ? "." + ext : "");
            if (used.Add(candidate))
                return candidate;
        }
        return null;
    }

    string ShortNameOf(string path)
    {
        string folder = Path.GetDirectoryName(path) ?? Root;
        foreach ((string s, FileSystemInfo info) in Entries(folder, false))
            if (string.Equals(info.FullName, path, StringComparison.Ordinal))
                return s;
        return Path.GetFileName(path).ToUpperInvariant();
    }

    /// <summary>The entry named <paramref name="name"/> by the CPC in <paramref name="folder"/>, or null.</summary>
    FileSystemInfo Find(string folder, string name)
    {
        foreach ((string s, FileSystemInfo info) in Entries(folder, false))
            if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase) || string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase))
                return info;
        return null;
    }

    /// <summary>A path of the PC for folders and a name given by the CPC (the image of the FDC emulation), or null.</summary>
    public string Resolve(IEnumerable<string> folders, string name)
    {
        string folder = Root;
        foreach (string f in folders)
        {
            if (f == ".")
                continue;
            if (f == "..")
            {
                if (!IsRoot(folder))
                    folder = Path.GetDirectoryName(folder) ?? Root;
                continue;
            }
            if (Find(folder, f) is not DirectoryInfo d)
                return null;
            folder = d.FullName;
        }
        return Find(folder, name) is FileInfo file ? file.FullName : null;
    }

    /// <summary>The folder where a name goes ("/" from the root) and the last name.</summary>
    (string Folder, string Name) Split(string name)
    {
        string folder = _folder;
        if (name.StartsWith('/') || name.StartsWith('\\'))
        {
            folder = Root;
            name = name[1..];
        }
        string[] parts = name.Split('/', '\\');
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (parts[i].Length == 0)
                continue;
            if (Find(folder, parts[i]) is not DirectoryInfo d)
                return (null, parts[^1]);
            folder = d.FullName;
        }
        return (folder, parts[^1]);
    }

    /// <summary>FAT_DIR_INFO of an entry (32 bytes: name, extension, attributes... size).</summary>
    static byte[] DirInfo(string shortName, FileSystemInfo info)
    {
        byte[] d = new byte[32];
        string body = shortName, ext = "";
        int dot = shortName.LastIndexOf('.');
        if (dot > 0)
        {
            body = shortName[..dot];
            ext = shortName[(dot + 1)..];
        }
        Encoding.ASCII.GetBytes(body.PadRight(8)[..8] + ext.PadRight(3)[..3]).CopyTo(d, 0);
        bool dir = info is DirectoryInfo;
        d[11] = (byte)(dir ? 0x10 : 0x20);
        DateTime t = info.Exists ? info.LastWriteTime : DateTime.Now;
        ushort time = (ushort)(t.Hour << 11 | t.Minute << 5 | t.Second / 2);
        ushort date = (ushort)(Math.Max(0, t.Year - 1980) << 9 | t.Month << 5 | t.Day);
        d[22] = (byte)time;
        d[23] = (byte)(time >> 8);
        d[24] = (byte)date;
        d[25] = (byte)(date >> 8);
        uint size = dir ? 0 : (uint)Math.Min(((FileInfo)info).Length, uint.MaxValue);
        BitConverter.GetBytes(size).CopyTo(d, 28);
        return d;
    }

    // ------------------------------------------------------------------ operations
    /// <summary>FILE_OPEN: a file, a folder (which becomes the current one) or, with "*", the first entry of a list.</summary>
    byte FileOpen()
    {
        CloseFile();
        string name = _fileName.Trim();
        if (name == "/" || name == "\\")
        {
            _folder = Root;
            return ErrOpenDir;
        }
        (string folder, string last) = Split(name);
        if (folder == null)
            return ErrMissFile;
        if (last.Contains('*'))
        {
            string prefix = last[..last.IndexOf('*')];
            _enum.Clear();
            foreach ((string s, FileSystemInfo info) in Entries(folder))
                if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    _enum.Add((s, info));
            _enumIndex = 0;
            _folder = folder;
            return NextEntry();
        }
        if (last.Length == 0 || last == ".")
        {
            _folder = folder;
            return ErrOpenDir;
        }
        if (last == "..")
        {
            _folder = IsRoot(folder) ? Root : Path.GetDirectoryName(folder) ?? Root;
            return ErrOpenDir;
        }
        switch (Find(folder, last))
        {
            case DirectoryInfo d:
                _folder = d.FullName;
                return ErrOpenDir;
            case FileInfo f:
                try
                {
                    _file = new FileStream(f.FullName, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                }
                catch (Exception)
                {
                    try
                    {
                        _file = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    }
                    catch (Exception)
                    {
                        return ErrMissFile;
                    }
                }
                _folder = folder;
                return IntSuccess;
        }
        return ErrMissFile;
    }

    /// <summary>FILE_ENUM_GO: the next entry of the list (its FAT_DIR_INFO for RD_USB_DATA0).</summary>
    byte NextEntry()
    {
        if (_enumIndex >= _enum.Count)
            return ErrMissFile;
        (string s, FileSystemInfo info) = _enum[_enumIndex++];
        _data = DirInfo(s, info);
        return IntDiskRead;
    }

    /// <summary>FILE_CREATE: a new empty file (an existing one is emptied), open.</summary>
    byte FileCreate()
    {
        CloseFile();
        (string folder, string last) = Split(_fileName.Trim());
        if (folder == null || last.Length == 0 || !IsShortName(last))
            return ErrMissFile;
        string path = Find(folder, last) is FileInfo existing ? existing.FullName : Path.Combine(folder, last.ToUpperInvariant());
        if (Directory.Exists(path))
            return ErrFoundName;
        try
        {
            _file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
        }
        catch (Exception)
        {
            return IntDiskErr;
        }
        _folder = folder;
        return IntSuccess;
    }

    /// <summary>FILE_ERASE: a file, or a folder (with what is in it).</summary>
    byte FileErase()
    {
        CloseFile();
        (string folder, string last) = Split(_fileName.Trim());
        if (folder == null)
            return ErrMissFile;
        try
        {
            switch (Find(folder, last))
            {
                case FileInfo f:
                    f.Delete();
                    return IntSuccess;
                case DirectoryInfo d:
                    d.Delete(true);
                    return IntSuccess;
            }
        }
        catch (Exception)
        {
            return IntDiskErr;
        }
        return ErrMissFile;
    }

    /// <summary>DIR_CREATE: a new folder (an existing one is opened), which becomes the current one.</summary>
    byte DirCreate()
    {
        CloseFile();
        (string folder, string last) = Split(_fileName.Trim());
        if (folder == null || last.Length == 0 || !IsShortName(last))
            return ErrMissFile;
        switch (Find(folder, last))
        {
            case DirectoryInfo d:
                _folder = d.FullName;
                return IntSuccess;
            case FileInfo:
                return ErrFoundName;
        }
        try
        {
            _folder = Directory.CreateDirectory(Path.Combine(folder, last.ToUpperInvariant())).FullName;
        }
        catch (Exception)
        {
            return IntDiskErr;
        }
        return IntSuccess;
    }
}
