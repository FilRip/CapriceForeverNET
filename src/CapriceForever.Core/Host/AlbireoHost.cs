// CapriceForever.Core - Albireo: the USB key of the CH376 is a folder of the PC.
// Port of TEmulator::ExecuteAlbireo, PrepareAlbireoDirInfo, ConvertAlbireoFilename, ConvertAlbireoDirInfoFilename.
// Changes from the original:
//  - the names are found without regard to the case (the CPC sends "GAME.DSK", the file can be "game.dsk": Linux, macOS);
//  - the CPC sees 8.3 names in upper case; a longer name of the PC gets a short name ("LONGNA~1.DSK") which opens it;
//  - the CPC can not go out of the shared folder ("..", "/" lead at most to the shared folder);
//  - BYTE_LOCATE &FFFFFFFF goes to the end of the file (as on a real CH376), to add to a file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed unsafe class AlbireoHost : IDisposable
{
    public string Root { get; }

    // TEmulator: mSharedFilename (the current folder, or the open file), mSharedFileHandle, mSharedSearchRec
    string _current;              // folder (ends with the separator) or file
    FileStream _file;
    List<FileSystemInfo> _search;
    int _searchIndex;

    /// <summary>Monitoring: one line per operation (TFormAlbireo).</summary>
    public event Action<string> Log;
    public bool Monitor { get; set; }
    /// <summary>Monitoring of every command and byte of the CPC (otherwise: the operations on the files only).</summary>
    public bool Verbose { get; set; }

    public AlbireoHost(string root)
    {
        Root = WithSeparator(Path.GetFullPath(root));
        try
        {
            Directory.CreateDirectory(Root);
        }
        catch
        {
        }
        _current = Root;
    }

    public void Dispose()
    {
        _file?.Dispose();
        _file = null;
    }

    static string WithSeparator(string folder) =>
        folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;

    /// <summary>ExtractFilePath: the folder of the current path.</summary>
    string Folder(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) ? path : WithSeparator(Path.GetDirectoryName(path) ?? Root);

    /// <summary>A path inside the shared folder (".." stops at it).</summary>
    string Inside(string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch
        {
            return Root;
        }
        bool dir = path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith("..") || path.EndsWith(".");
        string withSep = WithSeparator(full);
        StringComparison cmp = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (!withSep.StartsWith(Root, cmp))
            return Root;
        return dir || Directory.Exists(full) ? withSep : full;
    }

    // ------------------------------------------------------------------ names
    /// <summary>ConvertAlbireoFilename: "NAME    .EXT" -> "NAME.EXT" (spaces taken away).</summary>
    static string ConvertName(string name)
    {
        name = name.Trim();
        int dot = name.LastIndexOf('.');
        if (dot <= 0)
            return name;
        string ext = name[(dot + 1)..].Trim();
        string body = name[..dot].Trim();
        return ext.Length > 0 ? body + "." + ext : body;
    }

    static string CString(byte* p, int max)
    {
        StringBuilder sb = new();
        for (int i = 0; i < max && p[i] != 0; i++)
            sb.Append((char)p[i]);
        return sb.ToString();
    }

    static bool IsShortName(string name)
    {
        if (name == "." || name == "..")
            return true;
        int dot = name.LastIndexOf('.');
        string body = dot < 0 ? name : name[..dot], ext = dot < 0 ? "" : name[(dot + 1)..];
        return body.Length is >= 1 and <= 8 && ext.Length <= 3 && name.Count(c => c == '.') <= 1
               && name.All(c => c > ' ' && c < 127 && "\"*+,/:;<=>?[\\]|".IndexOf(c) < 0);
    }

    /// <summary>The entries of a folder with the 8.3 name the CPC sees (upper case; "LONGNA~1.EXT" for a long name).</summary>
    List<(string Short, FileSystemInfo Info)> Entries(string folder)
    {
        List<(string, FileSystemInfo)> list = [];
        DirectoryInfo dir;
        try
        {
            dir = new DirectoryInfo(folder);
            if (!dir.Exists)
                return list;
        }
        catch
        {
            return list;
        }
        if (!string.Equals(WithSeparator(dir.FullName), Root, StringComparison.Ordinal))
        {
            list.Add((".", dir));
            list.Add(("..", dir.Parent ?? dir));
        }
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        List<FileSystemInfo> all =
        [
            .. dir.EnumerateFileSystemInfos().Where(e => (e.Attributes & FileAttributes.System) == 0)
                .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
        ];
        foreach (FileSystemInfo e in all.Where(e => IsShortName(e.Name)))
            used.Add(e.Name.ToUpperInvariant());
        foreach (FileSystemInfo e in all)
        {
            string name;
            if (IsShortName(e.Name))
                name = e.Name.ToUpperInvariant();
            else
            {
                string clean(string s) => new(s.ToUpperInvariant().Where(c => c > ' ' && c < 127 && "\"*+,./:;<=>?[\\]|".IndexOf(c) < 0).ToArray());
                int dot = e.Name.LastIndexOf('.');
                string body = clean(dot > 0 ? e.Name[..dot] : e.Name), ext = dot > 0 ? clean(e.Name[(dot + 1)..]) : "";
                if (body.Length == 0)
                    body = "FILE";
                if (ext.Length > 3)
                    ext = ext[..3];
                name = null;
                for (int n = 1; n < 1000 && name == null; n++)
                {
                    string tail = "~" + n;
                    string candidate = body[..Math.Min(body.Length, 8 - tail.Length)] + tail + (ext.Length > 0 ? "." + ext : "");
                    if (used.Add(candidate))
                        name = candidate;
                }
                if (name == null)
                    continue;
            }
            list.Add((name, e));
        }
        return list;
    }

    /// <summary>The entry of <paramref name="folder"/> named <paramref name="name"/> by the CPC (case, short names), or null.</summary>
    FileSystemInfo Find(string folder, string name)
    {
        string exact = Path.Combine(folder, name);
        if (File.Exists(exact))
            return new FileInfo(exact);
        if (Directory.Exists(exact))
            return new DirectoryInfo(exact);
        foreach ((string s, FileSystemInfo info) in Entries(folder))
            if (s != "." && s != ".." && (string.Equals(s, name, StringComparison.OrdinalIgnoreCase)
                                          || string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase)))
                return info;
        return null;
    }

    /// <summary>"*.*", "*.BAS", "GAME?.DSK" on a 8.3 name.</summary>
    static bool Matches(string pattern, string name)
    {
        if (pattern == "*" || pattern == "*.*")
            return true;
        int pd = pattern.LastIndexOf('.'), nd = name.LastIndexOf('.');
        string pb = pd < 0 ? pattern : pattern[..pd], pe = pd < 0 ? "" : pattern[(pd + 1)..];
        string nb = nd <= 0 ? name : name[..nd], ne = nd <= 0 ? "" : name[(nd + 1)..];
        if (pd < 0 && pe.Length == 0)
            pe = ne.Length == 0 ? "" : "*";   // "GAME*" also finds GAME1.BAS
        return Glob(pb, nb) && Glob(pe, ne);
    }

    static bool Glob(string p, string s)
    {
        int i = 0, j = 0, star = -1, mark = 0;
        while (j < s.Length)
        {
            if (i < p.Length && (p[i] == '?' || char.ToUpperInvariant(p[i]) == char.ToUpperInvariant(s[j])))
            {
                i++;
                j++;
            }
            else if (i < p.Length && p[i] == '*')
            {
                star = i++;
                mark = j;
            }
            else if (star >= 0)
            {
                i = star + 1;
                j = ++mark;
            }
            else
                return false;
        }
        while (i < p.Length && p[i] == '*')
            i++;
        return i == p.Length;
    }

    /// <summary>PrepareAlbireoDirInfo: the FAT entry of a file or folder.</summary>
    static void DirInfo(tCH376_FatDirInfo* d, string shortName, FileSystemInfo info)
    {
        new Span<byte>(d, sizeof(tCH376_FatDirInfo)).Clear();
        new Span<byte>(d->DIR_Name, 11).Fill((byte)' ');
        string body = shortName, ext = "";
        if (shortName != "." && shortName != "..")
        {
            int dot = shortName.LastIndexOf('.');
            if (dot > 0)
            {
                body = shortName[..dot];
                ext = shortName[(dot + 1)..];
            }
        }
        for (int i = 0; i < Math.Min(8, body.Length); i++)
            d->DIR_Name[i] = (byte)body[i];
        for (int i = 0; i < Math.Min(3, ext.Length); i++)
            d->DIR_Name[8 + i] = (byte)ext[i];

        bool folder = info is DirectoryInfo;
        uint size = folder ? 0 : (uint)Math.Min(((FileInfo)info).Length, uint.MaxValue);
        for (int i = 0; i < 4; i++)
            d->DIR_FileSize[i] = (byte)(size >> (8 * i));
        if (folder)
            d->DIR_Attr |= (byte)Native.CH376_DIR_ATTR_DIRECTORY;
        if ((info.Attributes & FileAttributes.ReadOnly) != 0)
            d->DIR_Attr |= (byte)Native.CH376_DIR_ATTR_READ_ONLY;
        if ((info.Attributes & FileAttributes.Hidden) != 0)
            d->DIR_Attr |= (byte)Native.CH376_DIR_ATTR_HIDDEN;

        DateTime t;
        try
        {
            t = info.LastWriteTime;
        }
        catch
        {
            t = DateTime.Now;
        }
        if (t.Year < 1980)
            t = new DateTime(1980, 1, 1);
        ushort date = (ushort)(((t.Year - 1980) << 9) | (t.Month << 5) | t.Day);
        ushort time = (ushort)((t.Hour << 11) | (t.Minute << 5) | (t.Second / 2));
        d->DIR_CrtDate[0] = d->DIR_WrtDate[0] = (byte)date;
        d->DIR_CrtDate[1] = d->DIR_WrtDate[1] = (byte)(date >> 8);
        d->DIR_CrtTime[0] = d->DIR_WrtTime[0] = (byte)time;
        d->DIR_CrtTime[1] = d->DIR_WrtTime[1] = (byte)(time >> 8);
    }

    /// <summary>ConvertAlbireoDirInfoFilename: "NAME    EXT" -> "NAME.EXT".</summary>
    static string DirInfoName(byte* name)
    {
        string body = Encoding.Latin1.GetString(name, 8).Trim(), ext = Encoding.Latin1.GetString(name + 8, 3).Trim();
        return ext.Length > 0 ? body + "." + ext : body;
    }

    string Relative(string path) => "/" + path[Math.Min(Root.Length, path.Length)..].Replace(Path.DirectorySeparatorChar, '/');

    // ------------------------------------------------------------------ CH376 operations
    /// <summary>TEmulator::ExecuteAlbireo: the operation asked by the CPC, done on the folder; then Engine_ch376_finish_operation.</summary>
    public void Execute(tAlbireo* a)
    {
        byte status = (byte)Native.CH376_USB_INT_SUCCESS;
        string detail = null;
        try
        {
            switch (a->ch376_command)
            {
                case (byte)Native.CH376_CMD_FILE_OPEN:
                    status = FileOpen(a, out detail);
                    break;

                case (byte)Native.CH376_CMD_FILE_CLOSE:
                    if (_file != null)
                    {
                        detail = Relative(_current);
                        _file.Dispose();
                        _file = null;
                        _current = Folder(_current);
                    }
                    else
                        status = (byte)Native.CH376_ERR_MISS_FILE;
                    break;

                case (byte)Native.CH376_CMD_FILE_CREATE:
                    {
                        string name = ConvertName(CString(a->ch376_cmd_data.CMD_FileName, 14));
                        string folder = Folder(_current);
                        FileSystemInfo existing = Find(folder, name);
                        _current = existing is FileInfo f ? f.FullName : Path.Combine(folder, name);
                        _file?.Dispose();
                        _file = null;
                        try
                        {
                            _file = new FileStream(_current, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
                        }
                        catch
                        {
                            status = (byte)Native.CH376_ERR_MISS_FILE;
                        }
                        detail = Relative(_current);
                        break;
                    }

                case (byte)Native.CH376_CMD_BYTE_WR_GO:
                    {
                        int n = a->ch376_nb_bytes_in_cmd_data;
                        if (_file == null)
                        {
                            a->ch376_nb_bytes_in_cmd_data = 0;
                            status = (byte)Native.CH376_CMD_RET_ABORT;
                            break;
                        }
                        _file.Write(new ReadOnlySpan<byte>(a->ch376_cmd_data.CMD_IOBuffer, n));
                        detail = Lang.F("AlbireoHost.Bytes", n);
                        a->ch376_bytes_to_read_write -= (ushort)n;
                        a->ch376_nb_bytes_in_cmd_data = 0;
                        if (a->ch376_bytes_to_read_write > 0)
                        {
                            a->ch376_nb_bytes_in_cmd_data = (byte)Math.Min((int)a->ch376_bytes_to_read_write, 255);
                            status = (byte)Native.CH376_USB_INT_DISK_WRITE;
                        }
                        break;
                    }

                case (byte)Native.CH376_CMD_BYTE_LOCATE:
                    {
                        if (_file == null)
                        {
                            status = (byte)Native.CH376_CMD_RET_ABORT;
                            break;
                        }
                        byte* seek = a->ch376_cmd_data.CMD_FileSeek;
                        uint pos = (uint)(seek[0] | seek[1] << 8 | seek[2] << 16 | seek[3] << 24);
                        long where = pos == 0xFFFFFFFF ? _file.Length : pos;
                        _file.Position = where;
                        uint now = (uint)Math.Min(_file.Position, uint.MaxValue);
                        for (int i = 0; i < 4; i++)
                            seek[i] = (byte)(now >> (8 * i));
                        a->ch376_nb_bytes_in_cmd_data = 4;
                        detail = Lang.F("AlbireoHost.Position", now);
                        break;
                    }

                case (byte)Native.CH376_CMD_BYTE_READ:
                case (byte)Native.CH376_CMD_BYTE_RD_GO:
                    {
                        if (_file == null)
                        {
                            a->ch376_nb_bytes_in_cmd_data = 0;
                            status = (byte)Native.CH376_CMD_RET_ABORT;
                            break;
                        }
                        int wanted = Math.Min((int)a->ch376_bytes_to_read_write, 255);
                        int read = _file.Read(new Span<byte>(a->ch376_cmd_data.CMD_IOBuffer, wanted));
                        a->ch376_bytes_to_read_write -= (ushort)read;
                        a->ch376_nb_bytes_in_cmd_data = (byte)read;
                        detail = Lang.F("AlbireoHost.Bytes", read);
                        // the original returns an empty buffer with INT_SUCCESS (CH376 rev. 4 behaviour, expected by the routines)
                        status = (byte)(wanted == 0 || read == 0 ? Native.CH376_USB_INT_SUCCESS : Native.CH376_USB_INT_DISK_READ);
                        break;
                    }

                case (byte)Native.CH376_CMD_DISK_CAPACITY:
                case (byte)Native.CH376_CMD_DISK_QUERY:
                    {
                        long total = 0, free = 0;
                        try
                        {
                            DriveInfo drive = new(Root);
                            total = drive.TotalSize / 512;
                            free = drive.AvailableFreeSpace / 512;
                        }
                        catch
                        {
                        }
                        uint t = (uint)Math.Min(total, uint.MaxValue), f = (uint)Math.Min(free, uint.MaxValue);
                        tCH376_DiskQuery* q = &a->ch376_cmd_data.CMD_DiskQuery;
                        for (int i = 0; i < 4; i++)
                        {
                            q->DISK_TotalSector[i] = (byte)(t >> (8 * i));
                            q->DISK_FreeSector[i] = (byte)(f >> (8 * i));
                        }
                        q->DISK_DiskFat = 0x0C;          // FAT32
                        a->ch376_nb_bytes_in_cmd_data = (byte)(a->ch376_command == Native.CH376_CMD_DISK_QUERY ? sizeof(tCH376_DiskQuery) : 4);
                        break;
                    }

                case (byte)Native.CH376_CMD_FILE_ENUM_GO:
                    status = NextEntry(a, out detail);
                    break;

                case (byte)Native.CH376_CMD_DIR_INFO_READ:
                    {
                        if (a->ch376_catalog_index != 255)
                        {
                            status = (byte)Native.CH376_CMD_RET_ABORT;
                            break;
                        }
                        string path = _current.TrimEnd(Path.DirectorySeparatorChar);
                        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : File.Exists(path) ? new FileInfo(path) : null;
                        if (info == null)
                        {
                            status = (byte)Native.CH376_CMD_RET_ABORT;
                            break;
                        }
                        string parent = info is DirectoryInfo d ? WithSeparator(d.Parent?.FullName ?? Root) : Folder(path);
                        string shortName = Entries(parent).FirstOrDefault(e => e.Short != "." && e.Short != ".."
                                                                              && e.Info.FullName == info.FullName).Short ?? info.Name.ToUpperInvariant();
                        DirInfo(&a->ch376_cmd_data.CMD_FatDirInfo, shortName, info);
                        a->ch376_nb_bytes_in_cmd_data = (byte)sizeof(tCH376_FatDirInfo);
                        detail = Relative(_current);
                        break;
                    }

                case (byte)Native.CH376_CMD_DIR_CREATE:
                    {
                        string raw = CString(a->ch376_cmd_data.CMD_FileName, 14);
                        string name = ConvertName(raw.TrimStart('/'));
                        string folder = raw.StartsWith('/') ? Root : Folder(_current);
                        string target = Inside(Path.Combine(folder, name) + Path.DirectorySeparatorChar);
                        detail = Relative(target);
                        if (Find(folder, name) != null)
                            status = (byte)Native.CH376_ERR_FOUND_NAME;
                        else
                        {
                            try
                            {
                                Directory.CreateDirectory(target);
                            }
                            catch
                            {
                                status = (byte)Native.CH376_ERR_MISS_FILE;
                            }
                        }
                        break;
                    }

                case (byte)Native.CH376_CMD_DIR_INFO_SAVE:
                    status = SaveDirInfo(a, out detail);
                    break;

                case (byte)Native.CH376_CMD_FILE_ERASE:
                    {
                        string path = _current.TrimEnd(Path.DirectorySeparatorChar);
                        detail = Relative(_current);
                        if (Directory.Exists(path) && WithSeparator(path) != Root)
                        {
                            try
                            {
                                Directory.Delete(path);
                                _current = Folder(path);
                            }
                            catch
                            {
                                status = (byte)Native.CH376_CMD_RET_ABORT;
                            }
                        }
                        else if (File.Exists(path))
                        {
                            _file?.Dispose();
                            _file = null;
                            try
                            {
                                File.Delete(path);
                            }
                            catch
                            {
                                status = (byte)Native.CH376_CMD_RET_ABORT;
                            }
                        }
                        else
                            status = (byte)Native.CH376_ERR_MISS_FILE;
                        break;
                    }

                default:
                    status = (byte)Native.CH376_CMD_RET_ABORT;
                    break;
            }
        }
        catch (Exception ex)
        {
            status = (byte)Native.CH376_CMD_RET_ABORT;
            detail = ex.Message;
        }
        if (Monitor)
            Log?.Invoke($"{CommandName(a->ch376_command),-16} {detail ?? ""}  -> {StatusName(status)}");
        Native.Engine_ch376_finish_operation(a, status);
    }

    byte FileOpen(tAlbireo* a, out string detail)
    {
        string name = CString(a->ch376_cmd_data.CMD_FileName, 14);
        if (name.StartsWith('/'))
        {
            _current = Root;
            name = name[1..];
        }
        detail = name.Length == 0 ? "/" : name;
        // open the root folder
        if (name.Length == 0)
            return (byte)Native.CH376_ERR_OPEN_DIR;
        name = ConvertName(name);
        string folder = Folder(_current);

        // enumeration ("*.*", "*.BAS"...): first entry
        if (name.Contains('*') || name.Contains('?'))
        {
            List<(string Short, FileSystemInfo Info)> matches = Entries(folder).Where(e => Matches(name, e.Short)).ToList();
            _search = matches.Select(e => e.Info).ToList();
            _searchShort = matches.Select(e => e.Short).ToList();
            _searchIndex = -1;
            return NextEntry(a, out detail, name);
        }
        _search = null;

        if (name == "." || name == "..")
        {
            _current = Inside(Path.Combine(folder, name) + Path.DirectorySeparatorChar);
            detail = Relative(_current);
            return (byte)Native.CH376_ERR_OPEN_DIR;
        }
        FileSystemInfo info = Find(folder, name);
        if (info is DirectoryInfo dir)
        {
            _current = Inside(WithSeparator(dir.FullName));
            detail = Relative(_current);
            return (byte)Native.CH376_ERR_OPEN_DIR;            // a folder is open
        }
        if (info is FileInfo file)
        {
            _current = file.FullName;
            detail = Relative(_current);
            _file?.Dispose();
            _file = null;
            try
            {
                _file = new FileStream(_current, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            }
            catch
            {
                try
                {
                    _file = new FileStream(_current, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                }
                catch
                {
                    return (byte)Native.CH376_ERR_MISS_FILE;
                }
            }
            return (byte)Native.CH376_USB_INT_SUCCESS;
        }
        return (byte)Native.CH376_ERR_MISS_FILE;
    }

    List<string> _searchShort;

    byte NextEntry(tAlbireo* a, out string detail, string pattern = null)
    {
        detail = pattern;
        if (_search == null || ++_searchIndex >= _search.Count)
            return (byte)Native.CH376_ERR_MISS_FILE;
        DirInfo(&a->ch376_cmd_data.CMD_FatDirInfo, _searchShort[_searchIndex], _search[_searchIndex]);
        a->ch376_nb_bytes_in_cmd_data = (byte)sizeof(tCH376_FatDirInfo);
        detail = (pattern != null ? pattern + " : " : "") + _searchShort[_searchIndex];
        return (byte)Native.CH376_USB_INT_DISK_READ;
    }

    /// <summary>DIR_INFO_SAVE: new name (renaming) and attributes (read only, hidden) of the current file.</summary>
    byte SaveDirInfo(tAlbireo* a, out string detail)
    {
        tCH376_FatDirInfo* info = &a->ch376_cmd_data.CMD_DataWrite.WR_FatDirInfo;
        string newName = DirInfoName(info->DIR_Name);
        detail = Relative(_current) + " -> " + newName;
        if (!File.Exists(_current))
            return (byte)Native.CH376_USB_INT_SUCCESS;
        string folder = Folder(_current);
        string current = Path.GetFileName(_current);
        bool sameName = string.Equals(current, newName, StringComparison.OrdinalIgnoreCase)
                        || Entries(folder).Any(e => e.Info.Name == current && string.Equals(e.Short, newName, StringComparison.OrdinalIgnoreCase));
        long position = _file?.Position ?? 0;
        bool reopen = _file != null;
        if (!sameName)
        {
            _file?.Dispose();
            _file = null;
            string target = Path.Combine(folder, newName);
            try
            {
                File.Move(_current, target);
                _current = target;
            }
            catch
            {
                return (byte)Native.CH376_CMD_RET_ABORT;
            }
        }
        try
        {
            FileAttributes attributes = File.GetAttributes(_current);
            FileAttributes wanted = attributes;
            if ((info->DIR_Attr & Native.CH376_DIR_ATTR_READ_ONLY) != 0)
                wanted |= FileAttributes.ReadOnly;
            else
                wanted &= ~FileAttributes.ReadOnly;
            if (OperatingSystem.IsWindows())
                if ((info->DIR_Attr & Native.CH376_DIR_ATTR_HIDDEN) != 0)
                    wanted |= FileAttributes.Hidden;
                else
                    wanted &= ~FileAttributes.Hidden;
            if (wanted != attributes)
            {
                _file?.Dispose();
                _file = null;
                File.SetAttributes(_current, wanted);
            }
            if (reopen && _file == null)
            {
                FileAccess access = (wanted & FileAttributes.ReadOnly) != 0 ? FileAccess.Read : FileAccess.ReadWrite;
                _file = new FileStream(_current, FileMode.Open, access, FileShare.ReadWrite) { Position = position };
            }
        }
        catch
        {
            return (byte)Native.CH376_CMD_RET_ABORT;
        }
        return (byte)Native.CH376_USB_INT_SUCCESS;
    }

    // ------------------------------------------------------------------ monitoring
    byte _lastCommand = 0xFF;
    int _statusReads, _dataReads, _dataWrites;

    /// <summary>The signals of the engine since the last call (one exit EC_ALBIREO_EVENT): commands and data of the CPC.</summary>
    public void Signals(tAlbireo* a)
    {
        if (!Monitor)
            return;
        if (!Verbose)
        {
            // the operations on the files are written by Execute; the mounting of the card here
            if (a->signal_write_command != 0 && a->ch376_command == Native.CH376_CMD_DISK_MOUNT && _lastCommand != a->ch376_command)
                Log?.Invoke(Lang.T("AlbireoHost.DISKMOUNTCardMounted"));
            if (a->signal_write_command != 0)
                _lastCommand = a->ch376_command;
            return;
        }
        _statusReads += a->signal_read_status;
        _dataReads += a->signal_read_data;
        _dataWrites += a->signal_write_data;
        if (a->signal_write_command != 0)
        {
            FlushCounts();
            byte c = a->ch376_command;
            // the operations given to the PC are written with their result (Execute)
            if (!IsHostCommand(c) || c != _lastCommand)
                Log?.Invoke(Lang.F("AlbireoHost.Command", c, CommandName(c)));
            _lastCommand = c;
        }
        if (a->signal_finish_operation != 0)
            FlushCounts();
    }

    void FlushCounts()
    {
        List<string> parts = [];
        if (_dataWrites > 0)
            parts.Add(Lang.F("AlbireoHost.ByteWritten", _dataWrites, (_dataWrites > 1 ? "s" : ""), (_dataWrites > 1 ? "s" : "")));
        if (_dataReads > 0)
            parts.Add(Lang.F("AlbireoHost.ByteRead", _dataReads, (_dataReads > 1 ? "s" : ""), (_dataReads > 1 ? "s" : "")));
        if (_statusReads > 0)
            parts.Add(Lang.F("AlbireoHost.StateReadTimes", _statusReads));
        if (parts.Count > 0)
            Log?.Invoke("    " + string.Join(", ", parts));
        _statusReads = _dataReads = _dataWrites = 0;
    }

    static bool IsHostCommand(byte c) => c is (byte)Native.CH376_CMD_FILE_OPEN or (byte)Native.CH376_CMD_FILE_CREATE
        or (byte)Native.CH376_CMD_BYTE_WR_GO or (byte)Native.CH376_CMD_BYTE_RD_GO or (byte)Native.CH376_CMD_DISK_CAPACITY
        or (byte)Native.CH376_CMD_DISK_QUERY or (byte)Native.CH376_CMD_FILE_ENUM_GO or (byte)Native.CH376_CMD_DIR_CREATE
        or (byte)Native.CH376_CMD_DIR_INFO_SAVE or (byte)Native.CH376_CMD_FILE_ERASE;

    public static string CommandName(byte c) => c switch
    {
        (byte)Native.CH376_CMD_GET_IC_VER => "GET_IC_VER",
        (byte)Native.CH376_CMD_CHECK_EXIST => "CHECK_EXIST",
        (byte)Native.CH376_CMD_GET_FILE_SIZE => "GET_FILE_SIZE",
        (byte)Native.CH376_CMD_SET_USB_MODE => "SET_USB_MODE",
        (byte)Native.CH376_CMD_GET_STATUS => "GET_STATUS",
        (byte)Native.CH376_CMD_RD_USB_DATA0 => "RD_USB_DATA0",
        (byte)Native.CH376_CMD_WR_REQ_DATA => "WR_REQ_DATA",
        (byte)Native.CH376_CMD_WR_OFS_DATA => "WR_OFS_DATA",
        (byte)Native.CH376_CMD_SET_FILE_NAME => "SET_FILE_NAME",
        (byte)Native.CH376_CMD_DISK_MOUNT => "DISK_MOUNT",
        (byte)Native.CH376_CMD_FILE_OPEN => "FILE_OPEN",
        (byte)Native.CH376_CMD_FILE_ENUM_GO => "FILE_ENUM_GO",
        (byte)Native.CH376_CMD_FILE_CREATE => "FILE_CREATE",
        (byte)Native.CH376_CMD_FILE_ERASE => "FILE_ERASE",
        (byte)Native.CH376_CMD_FILE_CLOSE => "FILE_CLOSE",
        (byte)Native.CH376_CMD_DIR_INFO_READ => "DIR_INFO_READ",
        (byte)Native.CH376_CMD_DIR_INFO_SAVE => "DIR_INFO_SAVE",
        (byte)Native.CH376_CMD_BYTE_LOCATE => "BYTE_LOCATE",
        (byte)Native.CH376_CMD_BYTE_READ => "BYTE_READ",
        (byte)Native.CH376_CMD_BYTE_RD_GO => "BYTE_RD_GO",
        (byte)Native.CH376_CMD_BYTE_WRITE => "BYTE_WRITE",
        (byte)Native.CH376_CMD_BYTE_WR_GO => "BYTE_WR_GO",
        (byte)Native.CH376_CMD_DISK_CAPACITY => "DISK_CAPACITY",
        (byte)Native.CH376_CMD_DISK_QUERY => "DISK_QUERY",
        (byte)Native.CH376_CMD_DIR_CREATE => "DIR_CREATE",
        (byte)Native.CH376_CMD_DISK_RD_GO => "DISK_RD_GO",
        _ => $"&{c:X2}",
    };

    static string StatusName(byte s) => s switch
    {
        (byte)Native.CH376_USB_INT_SUCCESS => "OK",
        (byte)Native.CH376_USB_INT_DISK_READ => Lang.T("AlbireoHost.DataRead"),
        (byte)Native.CH376_USB_INT_DISK_WRITE => Lang.T("AlbireoHost.DataWrite"),
        (byte)Native.CH376_ERR_OPEN_DIR => Lang.T("AlbireoHost.FolderOpened"),
        (byte)Native.CH376_ERR_MISS_FILE => Lang.T("AlbireoHost.NotFound"),
        (byte)Native.CH376_ERR_FOUND_NAME => Lang.T("AlbireoHost.AlreadyExists"),
        (byte)Native.CH376_CMD_RET_ABORT => Lang.T("AlbireoHost.Failed"),
        _ => $"&{s:X2}",
    };
}
