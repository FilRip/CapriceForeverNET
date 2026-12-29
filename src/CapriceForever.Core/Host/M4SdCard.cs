// CapriceForever.Core - The micro SD card of the M4 Board: a folder of the PC. The files and folders keep their names;
// a long name is also found by its 8.3 name (LONGNA~1.TXT), the one shown by CAT. The names are compared without
// case; a name without extension read by AMSDOS is looked for as it is, then with .BAS and .BIN. A file written
// without extension gets .BAS or .BIN at its close, from the type of its AMSDOS header (as AMSDOS does).
// The paths never go out of the folder.
// A DSK image is entered as a folder (|CD,"GAME.DSK", |CD,".." to leave): its AMSDOS files are read and written
// there, the sectors read and written by the BIOS commands are its own; the image is written again at each change.
// A disk game converted to a cartridge (.CPR with the disk in its pages, see CartridgeDisk) is entered the same way,
// read only.
// A ZIP archive (|CD,"GAMES.ZIP"), a RAR archive or an ISO image (|CD,"CPC.ISO"; these two read only) is entered as
// a folder too: its files and folders are read (and written, for a ZIP) as those of the card, a DSK image or a
// cartridge in it can be entered; |CD,".." at its root, or a path from the root of the card, leaves it (see M4SdCard.Archive.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CapriceForever.Core.Disk;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard : IDisposable
{
    // FatFs (ff.i of the ROM)
    public const byte FrOk = 0, FrDiskErr = 1, FrNoFile = 4, FrNoPath = 5, FrDenied = 7, FrExist = 8, FrTooManyOpenFiles = 18;
    const byte FaRead = 1, FaWrite = 2, FaCreateNew = 4, FaCreateAlways = 8, FaOpenAlways = 16, FaRealMode = 128;

    readonly string _root;
    string _current = "";                                     // folder of the card, "" (root) or "GAMES/OLD"
    readonly Dictionary<int, OpenFile> _files = [];
    readonly List<string[]> _dirEntries = [];
    int _dirIndex;
    readonly Queue<(byte Status, string Text)> _extract = [];   // |DSKX: one line per call

    // DSK image entered (|CD into it)
    DskImage _dsk;
    AmsdosFileSystem _dskFs;
    Func<byte[], string> _dskSave;                            // writes the image again (its file, or its entry of a ZIP)
    string _dskName;                                          // its name in the folder
    bool _dskReadOnly;                                        // the disk of a cartridge, a DSK of an ISO: not written

    sealed class OpenFile
    {
        public Stream Stream;
        public string Path;                                   // file of the PC (null: a file of the DSK)
        public bool AddExtension;                             // written without extension: .BAS / .BIN at the close
        public string DskName;                                // file written in the DSK: its name (8.3)
        public string ZipPath;                                // file written in the ZIP: its path in the archive
        public bool InArchive;                                // file read from the archive entered
    }

    // archive entered (|CD into it): a ZIP archive, an ISO image
    IArchive _archive;

    public M4SdCard(string root)
    {
        _root = System.IO.Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    /// <summary>Folder of the PC used as the card.</summary>
    public string Root => _root;

    /// <summary>Current folder, as the M4 gives it ("/" or "/GAMES/OLD").</summary>
    public string CurrentPath => "/" + string.Join('/', new[] { _current, _archive?.Name, _archive?.Current, _dskName }.Where(p => !string.IsNullOrEmpty(p)));

    /// <summary>The PC folder of the current folder (that of the DSK image or of the ZIP archive when one is entered).</summary>
    public string CurrentFolder => FullDir(_current);

    /// <summary>The "flash" of the board for a cartridge (|CTRUP, |CTR): m4/cartridge.cpr on the card.</summary>
    public string CartridgeFile => System.IO.Path.Combine(_root, "m4", "cartridge.cpr");

    /// <summary>The bytes of a file of the card or of the ZIP archive entered (|CTRUP); null if none.</summary>
    public byte[] ReadFileBytes(string name)
    {
        if (Locate(name) is not Located { Real: not null } l)
            return null;
        try
        {
            return ReadLocated(l);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>A DSK image is entered.</summary>
    public bool InDsk => _dsk != null;

    /// <summary>All the files closed, the current folder back to the root (reset of the CPC).</summary>
    public void Reset()
    {
        foreach (OpenFile f in _files.Values)
            Close(f);
        _files.Clear();
        LeaveDsk();
        LeaveArchive();
        _current = "";
        _dirEntries.Clear();
        _dirIndex = 0;
    }

    public void Dispose() => Reset();

    // ------------------------------------------------------------------ paths
    /// <summary>The PC folder of a folder of the card ("" or "A/B").</summary>
    string FullDir(string cardDir) => cardDir.Length == 0 ? _root : System.IO.Path.Combine(_root, cardDir.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>
    /// A path of the CPC ("/AUTOEXEC.BAS", "GAMES/X.BAS", "..", "A:FILE") as a folder of the card and the last name;
    /// null when it goes out of the card or a folder is missing.
    /// </summary>
    (string Dir, string Name)? Split(string path)
    {
        path = (path ?? "").Trim().Replace('\\', '/');
        // a drive (A:, C:) before the name: the card
        if (path.Length >= 2 && path[1] == ':' && char.IsLetter(path[0]))
            path = path[2..];
        List<string> parts = path.StartsWith('/') ? [] : [.. _current.Split('/', StringSplitOptions.RemoveEmptyEntries)];
        string[] items = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < items.Length; i++)
        {
            string item = items[i].Trim();
            bool last = i == items.Length - 1;
            if (item == ".")
                continue;
            if (item == "..")
            {
                if (parts.Count == 0)
                    return null;
                parts.RemoveAt(parts.Count - 1);
                continue;
            }
            if (last)
                return (string.Join('/', parts), item);
            string real = FindName(string.Join('/', parts), item, wantDirectory: true);
            if (real == null)
                return null;
            parts.Add(real);
        }
        return (string.Join('/', parts), "");
    }

    /// <summary>The real name of a file or folder of a folder of the card (any case, or its 8.3 name), null if none.</summary>
    string FindName(string cardDir, string name, bool? wantDirectory = null)
    {
        string dir = FullDir(cardDir);
        if (!Directory.Exists(dir) || name.Length == 0)
            return null;
        IEnumerable<string> entries = wantDirectory switch
        {
            true => Directory.EnumerateDirectories(dir),
            false => Directory.EnumerateFiles(dir),
            _ => Directory.EnumerateFileSystemEntries(dir),
        };
        string[] names = entries.Select(System.IO.Path.GetFileName).ToArray();
        string exact = names.FirstOrDefault(n => n == name) ?? names.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
            return exact;
        // the 8.3 name shown by CAT
        Dictionary<string, string> aliases = ShortNames(names);
        return aliases.FirstOrDefault(a => string.Equals(a.Value.Replace(" ", "").TrimEnd('.'), name.Replace(" ", "").TrimEnd('.'), StringComparison.OrdinalIgnoreCase)).Key;
    }

    // ------------------------------------------------------------------ 8.3 names
    static readonly Regex Invalid83 = new("[^A-Z0-9!#$%&'()\\-@^_`{}~]", RegexOptions.Compiled);

    /// <summary>The 8.3 names ("NAME    .EXT" without padding: "NAME.EXT") of the names of a folder, as FatFs makes them.</summary>
    static Dictionary<string, string> ShortNames(IEnumerable<string> names)
    {
        Dictionary<string, string> result = [];
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        List<string> longOnes = [];
        foreach (string n in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            (string b, string e) = SplitExtension(n);
            string b83 = Invalid83.Replace(b.ToUpperInvariant(), "");
            string e83 = Invalid83.Replace(e.ToUpperInvariant(), "");
            if (b83 == b.ToUpperInvariant() && e83 == e.ToUpperInvariant() && b83.Length is > 0 and <= 8 && e83.Length <= 3)
            {
                string s = e83.Length > 0 ? $"{b83}.{e83}" : b83;
                result[n] = s;
                used.Add(s);
            }
            else
                longOnes.Add(n);
        }
        foreach (string n in longOnes)
        {
            (string b, string e) = SplitExtension(n);
            string b83 = Invalid83.Replace(b.ToUpperInvariant().Replace(" ", "").Replace(".", ""), "");
            string e83 = Invalid83.Replace(e.ToUpperInvariant(), "");
            if (e83.Length > 3)
                e83 = e83[..3];
            if (b83.Length == 0)
                b83 = "_";
            for (int k = 1; k < 100; k++)
            {
                string tail = "~" + k;
                string s = b83[..Math.Min(b83.Length, 8 - tail.Length)] + tail + (e83.Length > 0 ? "." + e83 : "");
                if (used.Add(s))
                {
                    result[n] = s;
                    break;
                }
            }
        }
        return result;
    }

    static (string Base, string Ext) SplitExtension(string name)
    {
        int dot = name.LastIndexOf('.');
        return dot <= 0 ? (name, "") : (name[..dot], name[(dot + 1)..]);
    }

    // ------------------------------------------------------------------ files
    /// <summary>
    /// Opens a file (C_OPEN): mode of FatFs; without FA_REALMODE, a read is the file 1 of AMSDOS and a write the file 2.
    /// Returns the number of the file and the result of FatFs.
    /// </summary>
    public (byte Fd, byte Result) Open(byte mode, string name)
    {
        bool write = (mode & (FaWrite | FaCreateAlways | FaCreateNew | FaOpenAlways)) != 0;
        int fd;
        if ((mode & FaRealMode) != 0)
        {
            fd = 3;
            while (_files.ContainsKey(fd))
                fd++;
            if (fd > 15)
                return (0xFF, FrTooManyOpenFiles);
        }
        else
            fd = write ? 2 : 1;
        if (_files.Remove(fd, out OpenFile old))
            Close(old);
        if (_dsk != null && IsDskName(name))
            return OpenInDsk(fd, write, name);
        if (_archive != null)
        {
            switch (ZipSplit(name))
            {
                case null:
                    return (0xFF, FrNoPath);
                case (false, string zd, string zn):
                    return OpenInArchive(fd, mode, write, zd, zn);
                case (true, _, string rest):
                    name = rest;
                    break;
            }
        }
        if (Split(name) is not (string dir, string file) || file.Length == 0)
            return (0xFF, FrNoPath);
        try
        {
            if (!write)
            {
                string real = FindName(dir, file, false);
                // AMSDOS: a name without extension is also NAME.BAS, NAME.BIN
                if (real == null && !file.Contains('.'))
                    real = FindName(dir, file + ".BAS", false) ?? FindName(dir, file + ".BIN", false);
                if (real == null)
                    return (0xFF, FrNoFile);
                string path = System.IO.Path.Combine(FullDir(dir), real);
                FileAccess access = (mode & FaWrite) != 0 ? FileAccess.ReadWrite : FileAccess.Read;
                _files[fd] = new OpenFile { Stream = new FileStream(path, FileMode.Open, access, FileShare.ReadWrite), Path = path };
                return ((byte)fd, FrOk);
            }
            if (!Directory.Exists(FullDir(dir)))
                return (0xFF, FrNoPath);
            string existing = FindName(dir, file, false);
            string target = System.IO.Path.Combine(FullDir(dir), existing ?? file);
            if ((mode & FaCreateNew) != 0 && existing != null)
                return (0xFF, FrExist);
            FileMode fileMode = (mode & FaCreateAlways) != 0 ? FileMode.Create
                : (mode & (FaOpenAlways | FaCreateNew)) != 0 ? FileMode.OpenOrCreate : FileMode.Open;
            if (fileMode == FileMode.Open && existing == null)
                return (0xFF, FrNoFile);
            FileStream stream = new(target, fileMode, FileAccess.ReadWrite, FileShare.Read);
            _files[fd] = new OpenFile { Stream = stream, Path = target, AddExtension = (mode & FaRealMode) == 0 && !file.Contains('.') };
            return ((byte)fd, FrOk);
        }
        catch (UnauthorizedAccessException)
        {
            return (0xFF, FrDenied);
        }
        catch (Exception)
        {
            return (0xFF, FrDiskErr);
        }
    }

    /// <summary>Closes a file (C_CLOSE): 0, or 255 when it is not open.</summary>
    public byte Close(int fd)
    {
        if (!_files.Remove(fd, out OpenFile f))
            return 0xFF;
        Close(f);
        return 0;
    }

    void Close(OpenFile f)
    {
        if (f.ZipPath != null)
        {
            CloseInArchive(f);
            return;
        }
        if (f.Path == null)
        {
            CloseInDsk(f);
            return;
        }
        try
        {
            byte[] head = new byte[128];
            bool header = false;
            if (f.AddExtension && f.Stream.CanRead && f.Stream.Length >= 128)
            {
                f.Stream.Position = 0;
                header = f.Stream.Read(head, 0, 128) == 128;
            }
            f.Stream.Dispose();
            if (!f.AddExtension)
                return;
            // as AMSDOS: a BASIC program .BAS, a binary .BIN (an ASCII file keeps its name)
            string ext = TypeExtension(header ? head : null);
            if (ext == null)
                return;
            string target = f.Path + ext;
            if (File.Exists(target))
                File.Delete(target);
            File.Move(f.Path, target);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>The extension AMSDOS gives to a file written without one: .BAS, .BIN, or null (ASCII).</summary>
    static string TypeExtension(byte[] data)
    {
        AmsdosHeader h = data != null && data.Length >= 128 ? AmsdosHeader.Read(data) : null;
        return h == null ? null : (h.Type & 0x0E) switch
        {
            0 => ".BAS",
            2 => ".BIN",
            _ => null,
        };
    }

    Stream Stream(int fd) => _files.TryGetValue(fd, out OpenFile f) ? f.Stream : null;

    /// <summary>Reads up to <paramref name="count"/> bytes (C_READ, C_READ2); null when the file is not open.</summary>
    public byte[] Read(int fd, int count)
    {
        Stream s = Stream(fd);
        if (s == null || !s.CanRead)
            return null;
        byte[] buffer = new byte[count];
        int total = 0;
        while (total < count)
        {
            int n = s.Read(buffer, total, count - total);
            if (n <= 0)
                break;
            total += n;
        }
        return total == count ? buffer : buffer[..total];
    }

    /// <summary>
    /// |SNA of a snapshot with compressed memory (v3, size of the memory 0 in its header, chunks MEM0 and MEM1 packed
    /// with &amp;E5 as RLE mark), C_SNAFLAT: the open file (its header already read) becomes its flat memory, read
    /// after by the ROM as that of an uncompressed snapshot. Returns its size in KB (64 or 128), 0 if it fails.
    /// </summary>
    public unsafe byte FlattenSnapshot(int fd)
    {
        if (!_files.TryGetValue(fd, out OpenFile f))
            return 0;
        try
        {
            f.Stream.Position = 0;
            byte[] file = new byte[f.Stream.Length];
            f.Stream.ReadExactly(file);
            byte[] memory = new byte[0x20000];
            int banks = 0;
            int offset = 0x100;
            fixed (byte* p = file)
            fixed (byte* m = memory)
                while (offset + 8 <= file.Length)
                {
                    string id = Encoding.ASCII.GetString(file, offset, 4);
                    int size = BitConverter.ToInt32(file, offset + 4);
                    if (size < 0 || offset + 8 + size > file.Length)
                        break;
                    if (id is "MEM0" or "MEM1")
                    {
                        int bank = id[3] - '0';
                        if (size >= 0x10000)
                            Array.Copy(file, offset + 8, memory, bank * 0x10000, 0x10000);
                        else if (Native.DecodeRLE(m + bank * 0x10000, p + offset + 8, (uint)size, 0x10000, 0xE5) != 0x10000)
                            return 0;
                        banks = Math.Max(banks, bank + 1);
                    }
                    offset += 8 + size;
                }
            if (banks == 0)
                return 0;
            f.Stream.Dispose();
            f.Stream = new MemoryStream(memory, 0, banks * 0x10000, false);
            return (byte)(banks * 64);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Writes bytes (C_WRITE, C_WRITE2): the result of FatFs.</summary>
    public byte Write(int fd, ReadOnlySpan<byte> data)
    {
        Stream s = Stream(fd);
        if (s == null || !s.CanWrite)
            return FrDenied;
        try
        {
            s.Write(data);
            return FrOk;
        }
        catch (Exception)
        {
            return FrDiskErr;
        }
    }

    public byte Seek(int fd, long offset)
    {
        Stream s = Stream(fd);
        if (s == null)
            return FrDiskErr;
        s.Position = Math.Max(0, offset);
        return FrOk;
    }

    public long Tell(int fd) => Stream(fd)?.Position ?? 0;

    public long Size(int fd) => Stream(fd)?.Length ?? 0;

    public bool AtEnd(int fd) => Stream(fd) is not Stream s || s.Position >= s.Length;

    // ------------------------------------------------------------------ folders
    /// <summary>Changes the current folder (C_CD): true if it exists.</summary>
    public bool ChangeDirectory(string path)
    {
        path = (path ?? "").Trim().Replace('\\', '/');
        if (path.Length == 0)
            return true;
        if (_dsk != null)
        {
            // in a DSK: no folder, ".." or a path from the root leave it
            string rest = path.TrimEnd('/');
            if (rest == "..")
            {
                LeaveDsk();
                return true;
            }
            if (!path.StartsWith('/') && !rest.StartsWith("../"))
                return false;
            string dskCurrent = _current;
            LeaveDsk();
            if (rest.StartsWith("../"))
                path = rest[3..];
            if (ChangeDirectory(path))
                return true;
            _current = dskCurrent;
            return false;
        }
        if (_archive != null)
            return ChangeDirectoryInArchive(path);
        // an archive (ZIP, ISO): entered as a folder
        if (Split(path.TrimEnd('/')) is (string zd, string zn) && zn.Length > 0 && zn != ".." && zn != "."
            && FindName(zd, zn, false) is string archiveName && IsArchive(archiveName))
            return EnterArchive(zd, archiveName);
        // a DSK image (or the disk of a cartridge): entered as a folder
        if (Split(path.TrimEnd('/')) is (string d, string n) && n.Length > 0 && n != ".." && n != "."
            && FindName(d, n, false) is string dskName && IsDiskFile(dskName))
            return EnterDsk(d, dskName, File.ReadAllBytes(System.IO.Path.Combine(FullDir(d), dskName)), null, false);
        if (Split(path.TrimEnd('/') + "/.") is not (string dir, _))
            return false;
        if (!Directory.Exists(FullDir(dir)))
            return false;
        _current = dir;
        return true;
    }

    /// <summary>
    /// Prepares the reading of a folder (C_DIRSETARGS): its name, or a name with * and ? ("*.BAS", "GAMES/*.*"), or
    /// nothing for the current folder.
    /// </summary>
    public void SetDirectoryArguments(string pattern)
    {
        _dirEntries.Clear();
        _dirIndex = 0;
        pattern = (pattern ?? "").Trim().Replace('\\', '/');
        if (_dsk != null && !pattern.Contains('/'))
        {
            DskDirectory(pattern.Length == 0 ? "*" : pattern);
            return;
        }
        if (_archive != null)
        {
            string zdir = _archive.Current;
            string zmask = "*";
            if (pattern.Length > 0)
            {
                if (!pattern.Contains('*') && !pattern.Contains('?') && ZipSplit(pattern.TrimEnd('/') + "/.") is (false, string zd, _))
                    zdir = zd;
                else
                    switch (ZipSplit(pattern))
                    {
                        case (false, string zd2, string zm):
                            zdir = zd2;
                            zmask = zm.Length == 0 ? "*" : zm;
                            break;
                        case (true, _, string rest):
                            zdir = null;
                            pattern = rest;
                            break;
                        default:
                            return;
                    }
            }
            if (zdir != null)
            {
                ArchiveDirectory(zdir, zmask);
                return;
            }
        }
        string dir = _current;
        string mask = "*";
        if (pattern.Length > 0)
        {
            if (Split(pattern.TrimEnd('/') + "/.") is (string d, _) && Directory.Exists(FullDir(d)) && !pattern.Contains('*') && !pattern.Contains('?'))
                dir = d;
            else if (Split(pattern) is (string d2, string m))
            {
                dir = d2;
                mask = m.Length == 0 ? "*" : m;
            }
            else
                return;
        }
        string full = FullDir(dir);
        if (!Directory.Exists(full))
            return;
        Regex regex = Mask(mask);
        List<FileSystemInfo> items = [];
        try
        {
            DirectoryInfo info = new(full);
            items.AddRange(info.EnumerateDirectories().Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !d.Name.StartsWith('.')));
            items.AddRange(info.EnumerateFiles().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !f.Name.StartsWith('.')));
        }
        catch (Exception)
        {
            return;
        }
        Dictionary<string, string> aliases = ShortNames(items.Select(i => i.Name));
        foreach (FileSystemInfo item in items.OrderBy(i => i is FileInfo).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
        {
            string alias = aliases[item.Name];
            if (!regex.IsMatch(item.Name) && !regex.IsMatch(alias))
                continue;
            long size = item is FileInfo f ? f.Length : -1;
            bool readOnly = item is FileInfo fi && fi.IsReadOnly;
            _dirEntries.Add([item.Name, alias, size.ToString(), readOnly ? "1" : "0"]);
        }
    }

    /// <summary>A mask with * and ? as a regular expression (without case; "*.*" is all, as "*").</summary>
    static Regex Mask(string mask)
    {
        if (mask == "*.*")
            mask = "*";
        string pattern = "^" + Regex.Escape(mask).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return new Regex(pattern, RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Next entry of the folder (C_READDIR), null at the end. Without <paramref name="maxName"/> (CAT, |DIR): the
    /// AMSDOS form "NAME    .EXT  12K", 0, size in K (2 bytes), a folder being ">NAME"; with it (|LS): the long name
    /// cut to this length, 0, its size ("12K"), 0; a folder ">NAME", 0.
    /// </summary>
    public byte[] ReadDirectory(int? maxName)
    {
        if (_dirIndex >= _dirEntries.Count)
            return null;
        string[] e = _dirEntries[_dirIndex++];
        string name = e[0];
        string alias = e[1];
        long size = long.Parse(e[2]);
        bool readOnly = e[3] == "1";
        int kb = size < 0 ? 0 : (int)Math.Min((size + 1023) / 1024, 65535);
        List<byte> data = [];
        if (maxName is int max)
        {
            string n = Ascii(name);
            if (size < 0)
            {
                data.AddRange(Encoding.ASCII.GetBytes(">" + n[..Math.Min(n.Length, Math.Max(1, max - 1))]));
                data.Add(0);
                return [.. data];
            }
            data.AddRange(Encoding.ASCII.GetBytes(n[..Math.Min(n.Length, Math.Max(1, max))]));
            data.Add(0);
            data.AddRange(Encoding.ASCII.GetBytes($"{kb}K"));
            data.Add(0);
            return [.. data];
        }
        (string b, string x) = SplitExtension(alias);
        if (size < 0)
            data.AddRange(Encoding.ASCII.GetBytes((">" + alias).PadRight(17)[..17]));
        else
        {
            byte[] entry = Encoding.ASCII.GetBytes(b.PadRight(8)[..8] + "." + x.PadRight(3)[..3]);
            if (readOnly)
                entry[9] |= 0x80;
            data.AddRange(entry);
            // beyond 9999K (a file of an ISO image): in MB, to keep the width
            string sizeText = size > 9999L * 1024 ? $" {Math.Min((size + (1 << 20) - 1) >> 20, 9999),3}M" : $" {kb,3}K";
            data.AddRange(Encoding.ASCII.GetBytes(sizeText[^5..]));
        }
        data.Add(0);
        data.Add((byte)kb);
        data.Add((byte)(kb >> 8));
        return [.. data];
    }

    /// <summary>The free space of the card (C_FREE): "\r\n123K free\r\n".</summary>
    public string FreeText()
    {
        if (_dskFs != null)
            return $"\r\n{_dskFs.FreeKB}K free\r\n\r\n";
        long kb;
        try
        {
            kb = new DriveInfo(_root).AvailableFreeSpace / 1024;
        }
        catch (Exception)
        {
            kb = 0;
        }
        return $"\r\n{kb}K free\r\n\r\n";
    }

    static string Ascii(string s) => new(s.Select(c => c is >= ' ' and < (char)127 ? c : '_').ToArray());

    // ------------------------------------------------------------------ changes
    /// <summary>Erases files (C_ERASEFILE, * and ? allowed): null, or the error to show.</summary>
    public string Erase(string name)
    {
        if (_dsk != null && IsDskName(name))
            return EraseInDsk(name);
        if (_archive != null)
        {
            switch (ZipSplit(name))
            {
                case null:
                    return "Unknown directory.";
                case (false, string zd, string zm):
                    return EraseInArchive(zd, zm);
                case (true, _, string rest):
                    name = rest;
                    break;
            }
        }
        if (Split(name) is not (string dir, string mask) || mask.Length == 0)
            return "Bad file name.";
        string full = FullDir(dir);
        if (!Directory.Exists(full))
            return "Unknown directory.";
        Regex regex = Mask(mask);
        string[] files = Directory.GetFiles(full).Select(System.IO.Path.GetFileName).ToArray();
        Dictionary<string, string> aliases = ShortNames(files);
        int count = 0;
        try
        {
            foreach (string f in files.Where(f => regex.IsMatch(f) || regex.IsMatch(aliases[f])))
            {
                File.Delete(System.IO.Path.Combine(full, f));
                count++;
            }
            // an empty folder can be erased too
            if (count == 0 && FindName(dir, mask, true) is string d)
            {
                Directory.Delete(System.IO.Path.Combine(full, d));
                count++;
            }
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        return count == 0 ? $"{mask} not found." : null;
    }

    /// <summary>Renames (C_RENAME): the order of the two names does not matter (the one that exists is renamed).</summary>
    public string Rename(string first, string second)
    {
        if (_dsk != null && IsDskName(first) && IsDskName(second))
            return RenameInDsk(first, second);
        if (_archive != null)
        {
            (bool Outside, string Dir, string Name)? z1 = ZipSplit(first), z2 = ZipSplit(second);
            if (z1 == null || z2 == null)
                return "Bad file name.";
            if (!z1.Value.Outside && !z2.Value.Outside)
                return RenameInArchive(z1.Value.Dir, z1.Value.Name, z2.Value.Dir, z2.Value.Name);
            if (!z1.Value.Outside || !z2.Value.Outside)
                return "Not between an archive and the card.";
            first = z1.Value.Name;
            second = z2.Value.Name;
        }
        if (Split(first) is not (string d1, string n1) || Split(second) is not (string d2, string n2))
            return "Bad file name.";
        string r1 = FindName(d1, n1);
        string r2 = FindName(d2, n2);
        (string fromDir, string from, string toDir, string to) = r1 != null && r2 == null ? (d1, r1, d2, n2)
            : r2 != null && r1 == null ? (d2, r2, d1, n1)
            : (null, null, null, null);
        if (from == null)
            return r1 == null ? $"{n1} not found." : $"{n2} already exists.";
        try
        {
            string src = System.IO.Path.Combine(FullDir(fromDir), from);
            string dst = System.IO.Path.Combine(FullDir(toDir), to);
            if (Directory.Exists(src))
                Directory.Move(src, dst);
            else
                File.Move(src, dst);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Copies a file (C_COPYFILE): the one that exists is the source. Each one can be on the card or in the ZIP
    /// archive entered.
    /// </summary>
    public string Copy(string first, string second)
    {
        Located? l1 = Locate(first), l2 = Locate(second);
        if (l1 == null || l2 == null)
            return "Bad file name.";
        (Located from, Located to) = l2.Value.Real != null && l1.Value.Real == null ? (l2.Value, l1.Value) : (l1.Value, l2.Value);
        if (from.Real == null)
            return $"{l1.Value.Name} not found.";
        try
        {
            if (to.Archive)
                return WriteLocated(to, ReadLocated(from));
            // to the card: read as it is copied (a big file of an ISO image)
            using Stream source = OpenLocated(from);
            using FileStream target = new(System.IO.Path.Combine(FullDir(to.Dir), to.Real ?? to.Name), FileMode.Create, FileAccess.Write);
            source.CopyTo(target);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Makes a folder (C_MAKEDIR).</summary>
    public string MakeDirectory(string name)
    {
        if (_dsk != null && IsDskName(name))
            return "No folder in a DSK image.";
        if (_archive != null)
        {
            switch (ZipSplit(name))
            {
                case null:
                    return "Bad directory name.";
                case (false, string zd, string zn):
                    return MakeDirectoryInArchive(zd, zn);
                case (true, _, string rest):
                    name = rest;
                    break;
            }
        }
        if (Split(name) is not (string dir, string n) || n.Length == 0)
            return "Bad directory name.";
        if (FindName(dir, n) != null)
            return $"{n} already exists.";
        try
        {
            Directory.CreateDirectory(System.IO.Path.Combine(FullDir(dir), n));
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The real (long) name of a file or folder (C_FSTAT), null if none.</summary>
    public string LongName(string name)
    {
        if (_dsk != null && IsDskName(name))
            return FindInDsk(name)?.FullName;
        if (_archive != null)
        {
            switch (ZipSplit(name))
            {
                case null:
                    return null;
                case (false, string zd, string zn):
                    return FindInArchive(zd, zn);
                case (true, _, string rest):
                    name = rest;
                    break;
            }
        }
        if (Split(name) is not (string dir, string n))
            return null;
        return FindName(dir, n);
    }

    // ------------------------------------------------------------------ DSK images
    /// <summary>A name of a file of the DSK entered (no folder in it).</summary>
    static bool IsDskName(string name) => !(name ?? "").Replace('\\', '/').Contains('/');

    /// <summary>A file entered as a folder: a DSK image, or a cartridge (its disk, when it has one).</summary>
    static bool IsDiskFile(string name) =>
        name.EndsWith(".dsk", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".cpr", StringComparison.OrdinalIgnoreCase);

    static bool IsCartridge(string file) => file.EndsWith(".cpr", StringComparison.OrdinalIgnoreCase);

    /// <summary>The DSK image of a file: itself, or the disk of a cartridge (null: a cartridge without disk).</summary>
    static DskImage LoadImage(string file, byte[] data)
    {
        if (!IsCartridge(file))
            return new DskImage(data);
        byte[] dsk = CartridgeDisk.ToDsk(Cartridge.Read(data));
        return dsk == null ? null : new DskImage(dsk);
    }

    /// <summary>
    /// A DSK image (or the disk of a cartridge) entered: of the folder <paramref name="dir"/> of the card, or of the
    /// ZIP archive entered (<paramref name="save"/> then writes it again into the archive).
    /// </summary>
    bool EnterDsk(string dir, string name, byte[] data, Func<byte[], string> save, bool readOnly)
    {
        string file = System.IO.Path.Combine(FullDir(dir), name);
        try
        {
            DskImage image = LoadImage(name, data);
            if (image == null)
                return false;
            AmsdosFileSystem fs = AmsdosFileSystem.Open(image);
            if (fs == null)
                return false;
            if (_archive == null)
                _current = dir;
            _dsk = image;
            _dskFs = fs;
            _dskSave = save ?? (bytes =>
            {
                File.WriteAllBytes(file, bytes);
                return null;
            });
            _dskName = name;
            _dskReadOnly = readOnly || IsCartridge(name);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    void LeaveDsk()
    {
        foreach (int fd in _files.Where(f => f.Value.Path == null && f.Value.ZipPath == null && !f.Value.InArchive).Select(f => f.Key).ToList())
            Close(fd);
        _dsk = null;
        _dskFs = null;
        _dskSave = null;
        _dskName = null;
        _dskReadOnly = false;
    }

    /// <summary>The image written again on the PC (after a change of a file or a sector).</summary>
    string SaveDsk()
    {
        if (_dskReadOnly)
            return "Read only.";
        try
        {
            return _dskSave(_dsk.Image);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>A file of the DSK by its name ("NAME.EXT", any case; user 0 first), null if none.</summary>
    AmsdosFile FindInDsk(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length >= 2 && name[1] == ':' && char.IsLetter(name[0]))
            name = name[2..];
        (string b, string e) = SplitExtension(name);
        return _dskFs.Files.Where(f => string.Equals(f.Name, b.Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(f.Extension, e.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.User).FirstOrDefault();
    }

    (byte Fd, byte Result) OpenInDsk(int fd, bool write, string name)
    {
        if (!write)
        {
            AmsdosFile f = FindInDsk(name);
            // AMSDOS: a name without extension is also NAME.BAS, NAME.BIN
            if (f == null && !name.Contains('.'))
                f = FindInDsk(name + ".BAS") ?? FindInDsk(name + ".BIN");
            if (f == null)
                return (0xFF, FrNoFile);
            _files[fd] = new OpenFile { Stream = new MemoryStream(_dskFs.ReadFile(f, true), false) };
            return ((byte)fd, FrOk);
        }
        if (_dskReadOnly)
            return (0xFF, FrDenied);
        (string b, string e) = SplitExtension(name.Trim());
        if (AmsdosFileSystem.CheckName(b.ToUpperInvariant(), e.ToUpperInvariant()) != null)
            return (0xFF, FrNoPath);
        _files[fd] = new OpenFile { Stream = new MemoryStream(), DskName = name.Trim().ToUpperInvariant(), AddExtension = !name.Contains('.') };
        return ((byte)fd, FrOk);
    }

    /// <summary>A file of the DSK closed: written into the image when it was written.</summary>
    void CloseInDsk(OpenFile f)
    {
        if (f.DskName == null || _dskFs == null || f.Stream is not MemoryStream m)
            return;
        byte[] data = m.ToArray();
        string name = f.DskName;
        if (f.AddExtension && TypeExtension(data) is string ext)
            name += ext;
        (string b, string e) = SplitExtension(name);
        try
        {
            _dskFs.Write(0, b, e, data);
            SaveDsk();
        }
        catch (Exception)
        {
        }
    }

    void DskDirectory(string mask)
    {
        Regex regex = Mask(mask);
        foreach (AmsdosFile f in _dskFs.Files.Where(f => !f.Hidden).OrderBy(f => f.FullName, StringComparer.Ordinal))
            if (regex.IsMatch(f.FullName) || (f.Extension.Length == 0 && regex.IsMatch(f.Name + ".")))
                _dirEntries.Add([f.FullName, f.FullName, (f.SizeKB * 1024L).ToString(), f.ReadOnly ? "1" : "0"]);
    }

    string EraseInDsk(string mask)
    {
        if (_dskReadOnly)
            return "Read only.";
        Regex regex = Mask(mask.Trim());
        List<AmsdosFile> files = _dskFs.Files.Where(f => regex.IsMatch(f.FullName)).ToList();
        if (files.Count == 0)
            return $"{mask} not found.";
        try
        {
            foreach (AmsdosFile f in files)
                _dskFs.Delete(_dskFs.Files.First(x => x.Key == f.Key));
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        return SaveDsk();
    }

    string RenameInDsk(string first, string second)
    {
        if (_dskReadOnly)
            return "Read only.";
        AmsdosFile f1 = FindInDsk(first);
        AmsdosFile f2 = FindInDsk(second);
        (AmsdosFile from, string to) = f1 != null && f2 == null ? (f1, second) : f2 != null && f1 == null ? (f2, first) : (null, null);
        if (from == null)
            return f1 == null ? $"{first} not found." : $"{second} already exists.";
        (string b, string e) = SplitExtension(to.Trim().ToUpperInvariant());
        try
        {
            byte[] data = _dskFs.ReadFile(from, true);
            _dskFs.Delete(from);
            _dskFs.Write(from.User, b, e, data, from.ReadOnly);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        return SaveDsk();
    }

    /// <summary>A sector of the DSK entered (C_READSECTOR), 512 bytes; null without DSK or sector.</summary>
    public byte[] ReadSector(int track, byte sector)
    {
        byte[] data = _dsk?.Read(track, sector);
        if (data == null)
            return null;
        byte[] result = new byte[512];
        data.AsSpan(0, Math.Min(512, data.Length)).CopyTo(result);
        return result;
    }

    /// <summary>A sector written in the DSK entered (C_WRITESECTOR): false without DSK or sector.</summary>
    public bool WriteSector(int track, byte sector, byte[] data)
    {
        if (_dsk == null || _dskReadOnly || !_dsk.Write(track, sector, data))
            return false;
        // the catalogue may have changed
        _dskFs = AmsdosFileSystem.Open(_dsk) ?? _dskFs;
        return SaveDsk() == null;
    }

    /// <summary>
    /// |DSKX (C_DSKEXT): the files of a DSK image of the card extracted to a folder (made if needed), one line by call;
    /// status 0 while there are more lines, 1 at the last.
    /// </summary>
    public (byte Status, string Text) ExtractNext(string first, string second)
    {
        if (_extract.Count == 0)
        {
            // which one is the image
            bool firstIsDsk = IsDiskFile(first.Trim());
            Extract(firstIsDsk ? first : second, firstIsDsk ? second : first);
        }
        return _extract.Dequeue();
    }

    void Extract(string dskPath, string target)
    {
        if (Locate(dskPath) is not Located { Real: not null } source)
        {
            _extract.Enqueue((1, $"{dskPath} not found.\r\n"));
            return;
        }
        AmsdosFileSystem fs;
        try
        {
            DskImage image = LoadImage(source.Real, ReadLocated(source));
            fs = image == null ? null : AmsdosFileSystem.Open(image);
        }
        catch (Exception)
        {
            fs = null;
        }
        if (fs == null)
        {
            _extract.Enqueue((1, "Not an AMSDOS DSK image.\r\n"));
            return;
        }
        string folder;
        if (_archive != null && ZipSplit(target ?? "") is (true, _, string rest))
            target = rest;
        if (Split((target ?? "").TrimEnd('/') + "/.") is (string td, _))
            folder = FullDir(td);
        else if (Split(target ?? "") is (string pd, string pn) && pn.Length > 0)
            folder = System.IO.Path.Combine(FullDir(pd), pn);
        else
        {
            _extract.Enqueue((1, "Bad path.\r\n"));
            return;
        }
        try
        {
            Directory.CreateDirectory(folder);
            foreach (AmsdosFile f in fs.Files.Where(f => !f.Hidden))
            {
                File.WriteAllBytes(System.IO.Path.Combine(folder, f.FullName), fs.ReadFile(f, true));
                _extract.Enqueue((0, $"{f.FullName}\r\n"));
            }
            _extract.Enqueue((1, $"{fs.Files.Count(f => !f.Hidden)} files extracted.\r\n"));
        }
        catch (Exception ex)
        {
            _extract.Clear();
            _extract.Enqueue((1, ex.Message + "\r\n"));
        }
    }
}
