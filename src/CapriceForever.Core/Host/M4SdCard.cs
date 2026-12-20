// CapriceForever.Core - The micro SD card of the M4 Board: a folder of the PC. The files and folders keep their names;
// a long name is also found by its 8.3 name (LONGNA~1.TXT), the one shown by CAT. The names are compared without
// case; a name without extension read by AMSDOS is looked for as it is, then with .BAS and .BIN. A file written
// without extension gets .BAS or .BIN at its close, from the type of its AMSDOS header (as AMSDOS does).
// The paths never go out of the folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CapriceForever.Core.Host;

public sealed class M4SdCard : IDisposable
{
    // FatFs (ff.i of the ROM)
    public const byte FrOk = 0, FrDiskErr = 1, FrNoFile = 4, FrNoPath = 5, FrDenied = 7, FrExist = 8, FrTooManyOpenFiles = 18;
    const byte FaRead = 1, FaWrite = 2, FaCreateNew = 4, FaCreateAlways = 8, FaOpenAlways = 16, FaRealMode = 128;

    readonly string _root;
    string _current = "";                                     // folder of the card, "" (root) or "GAMES/OLD"
    readonly Dictionary<int, OpenFile> _files = [];
    readonly List<string[]> _dirEntries = [];
    int _dirIndex;

    sealed class OpenFile
    {
        public FileStream Stream;
        public string Path;
        public bool AddExtension;                             // written without extension: .BAS / .BIN at the close
    }

    public M4SdCard(string root)
    {
        _root = System.IO.Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    /// <summary>Folder of the PC used as the card.</summary>
    public string Root => _root;

    /// <summary>Current folder, as the M4 gives it ("/" or "/GAMES/OLD").</summary>
    public string CurrentPath => "/" + _current;

    /// <summary>All the files closed, the current folder back to the root (reset of the CPC).</summary>
    public void Reset()
    {
        foreach (OpenFile f in _files.Values)
            Close(f);
        _files.Clear();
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

    static void Close(OpenFile f)
    {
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
            Disk.AmsdosHeader h = header ? Disk.AmsdosHeader.Read(head) : null;
            string ext = h == null ? null : (h.Type & 0x0E) switch
            {
                0 => ".BAS",
                2 => ".BIN",
                _ => null,
            };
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

    FileStream Stream(int fd) => _files.TryGetValue(fd, out OpenFile f) ? f.Stream : null;

    /// <summary>Reads up to <paramref name="count"/> bytes (C_READ, C_READ2); null when the file is not open.</summary>
    public byte[] Read(int fd, int count)
    {
        FileStream s = Stream(fd);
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

    /// <summary>Writes bytes (C_WRITE, C_WRITE2): the result of FatFs.</summary>
    public byte Write(int fd, ReadOnlySpan<byte> data)
    {
        FileStream s = Stream(fd);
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
        FileStream s = Stream(fd);
        if (s == null)
            return FrDiskErr;
        s.Position = Math.Max(0, offset);
        return FrOk;
    }

    public long Tell(int fd) => Stream(fd)?.Position ?? 0;

    public long Size(int fd) => Stream(fd)?.Length ?? 0;

    public bool AtEnd(int fd) => Stream(fd) is not FileStream s || s.Position >= s.Length;

    // ------------------------------------------------------------------ folders
    /// <summary>Changes the current folder (C_CD): true if it exists.</summary>
    public bool ChangeDirectory(string path)
    {
        path = (path ?? "").Trim();
        if (path.Length == 0)
            return true;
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
            string sizeText = $" {kb,3}K";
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
        long kb;
        try
        {
            kb = new DriveInfo(_root).AvailableFreeSpace / 1024;
        }
        catch (Exception)
        {
            kb = 0;
        }
        return $"\r\n{Math.Min(kb, 9_999_999)}K free\r\n";
    }

    static string Ascii(string s) => new(s.Select(c => c is >= ' ' and < (char)127 ? c : '_').ToArray());

    // ------------------------------------------------------------------ changes
    /// <summary>Erases files (C_ERASEFILE, * and ? allowed): null, or the error to show.</summary>
    public string Erase(string name)
    {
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

    /// <summary>Copies a file (C_COPYFILE): the one that exists is the source.</summary>
    public string Copy(string first, string second)
    {
        if (Split(first) is not (string d1, string n1) || Split(second) is not (string d2, string n2))
            return "Bad file name.";
        string r1 = FindName(d1, n1, false);
        string r2 = FindName(d2, n2, false);
        (string fromDir, string from, string toDir, string to) = r2 != null && r1 == null ? (d2, r2, d1, n1) : (d1, r1, d2, r2 ?? n2);
        if (from == null)
            return $"{n1} not found.";
        try
        {
            File.Copy(System.IO.Path.Combine(FullDir(fromDir), from), System.IO.Path.Combine(FullDir(toDir), to), true);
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
        if (Split(name) is not (string dir, string n))
            return null;
        return FindName(dir, n);
    }
}
