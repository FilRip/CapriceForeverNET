// CapriceForever.Core - An archive of the micro SD card of the M4 Board entered as a folder: a ZIP archive
// (|CD,"GAMES.ZIP"), a RAR archive (|CD,"GAMES.RAR", read only) or an ISO 9660 image (|CD,"CPC.ISO"). CAT shows its files, LOAD, RUN, SAVE, |ERA, |REN, |MKDIR,
// |COPYF work in it as on the card, a DSK image or a cartridge in it is entered as on the card.
// A ZIP archive is read into memory when it is entered, and written again (all of it) at each change; an ISO image
// is read only, and read as needed (only its folders seen are kept in memory: an image of several hundred MB uses
// little memory), a DSK image in it is read only too.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    const string ReadOnlyIso = "Read only (ISO image).";
    const string ReadOnlyRar = "Read only (RAR archive).";

    /// <summary>The answer to a change in an archive read only (ISO image, RAR archive).</summary>
    string ReadOnlyArchive => _archive is RarFolder ? ReadOnlyRar : ReadOnlyIso;

    static bool IsZip(string name) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    static bool IsIso(string name) => name.EndsWith(".iso", StringComparison.OrdinalIgnoreCase);

    static bool IsRar(string name) => name.EndsWith(".rar", StringComparison.OrdinalIgnoreCase);

    /// <summary>A file entered as a folder that is an archive: a ZIP or RAR archive, an ISO image.</summary>
    static bool IsArchive(string name) => IsZip(name) || IsRar(name) || IsIso(name);

    static string ArchiveJoin(string dir, string name) => dir.Length == 0 ? name : dir + "/" + name;

    static string ArchiveParent(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? "" : path[..slash];
    }

    static string ArchiveLeaf(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>The real name of a file or folder of a folder of an archive (any case, or its 8.3 name), null if none.</summary>
    static string FindArchiveName(IArchive archive, string dir, string name, bool? wantDirectory = null)
    {
        if (name.Length == 0 || !archive.IsFolder(dir))
            return null;
        string[] names = archive.Names(dir, wantDirectory).ToArray();
        string exact = names.FirstOrDefault(n => n == name) ?? names.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
            return exact;
        Dictionary<string, string> aliases = ShortNames(names);
        return aliases.FirstOrDefault(a => string.Equals(a.Value.Replace(" ", "").TrimEnd('.'), name.Replace(" ", "").TrimEnd('.'), StringComparison.OrdinalIgnoreCase)).Key;
    }

    string FindInArchive(string dir, string name, bool? wantDirectory = null) => FindArchiveName(_archive, dir, name, wantDirectory);

    bool EnterArchive(string dir, string name)
    {
        try
        {
            string file = System.IO.Path.Combine(FullDir(dir), name);
            IArchive archive = IsIso(name) ? IsoImage.Open(file, name) : IsRar(name) ? RarFolder.Load(file, name) : ZipFolder.Load(file, name);
            if (archive == null)
                return false;
            _current = dir;
            _archive = archive;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    void LeaveArchive()
    {
        if (_archive == null)
            return;
        LeaveDsk();
        foreach (int fd in _files.Where(f => f.Value.ZipPath != null || f.Value.InArchive).Select(f => f.Key).ToList())
            Close(fd);
        _archive.Dispose();
        _archive = null;
    }

    /// <summary>
    /// A path in the archive entered: its folder in the archive and the last name; or, when it goes out of the
    /// archive (a path from the root of the card, ".." at the root of the archive), Outside with the path of the card
    /// that it means (from the folder of the archive). Null when a folder is missing.
    /// </summary>
    (bool Outside, string Dir, string Name)? ZipSplit(string path)
    {
        path = (path ?? "").Trim().Replace('\\', '/');
        if (path.Length >= 2 && path[1] == ':' && char.IsLetter(path[0]))
            path = path[2..];
        if (path.StartsWith('/'))
            return (true, null, path);
        List<string> parts = [.. _archive.Current.Split('/', StringSplitOptions.RemoveEmptyEntries)];
        string[] items = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < items.Length; i++)
        {
            string item = items[i].Trim();
            if (item == ".")
                continue;
            if (item == "..")
            {
                if (parts.Count == 0)
                    return (true, null, string.Join('/', items[(i + 1)..]));
                parts.RemoveAt(parts.Count - 1);
                continue;
            }
            string dir = string.Join('/', parts);
            if (i == items.Length - 1)
                return (false, dir, item);
            string real = FindInArchive(dir, item, wantDirectory: true);
            if (real == null)
                return null;
            parts.Add(real);
        }
        return (false, string.Join('/', parts), "");
    }

    /// <summary>|CD in the archive: a folder of it, a DSK image (or cartridge) of it, or out of it.</summary>
    bool ChangeDirectoryInArchive(string path)
    {
        string trimmed = path.TrimEnd('/');
        switch (ZipSplit(trimmed.Length == 0 ? "/" : trimmed))
        {
            default:
                return false;
            case (true, _, string rest):
                {
                    string current = _current;
                    string name = _archive.Name;
                    string inside = _archive.Current;
                    LeaveArchive();
                    if (rest.Length == 0 || ChangeDirectory(rest))
                        return true;
                    _current = current;     // back where it was
                    if (EnterArchive(current, name))
                        _archive.Current = inside;
                    return false;
                }
            case (false, string dir, string name):
                {
                    if (name.Length == 0)
                    {
                        _archive.Current = dir;
                        return true;
                    }
                    if (FindInArchive(dir, name, true) is string folder)
                    {
                        _archive.Current = ArchiveJoin(dir, folder);
                        return true;
                    }
                    if (FindInArchive(dir, name, false) is string file && IsDiskFile(file))
                    {
                        string entry = ArchiveJoin(dir, file);
                        IArchive archive = _archive;
                        try
                        {
                            return EnterDsk(_current, file, archive.ReadAll(entry), bytes =>
                            {
                                archive.Put(entry, bytes);
                                return archive.Save();
                            }, archive.ReadOnly);
                        }
                        catch (Exception)
                        {
                            return false;
                        }
                    }
                    return false;
                }
        }
    }

    (byte Fd, byte Result) OpenInArchive(int fd, byte mode, bool write, string dir, string file)
    {
        if (file.Length == 0)
            return (0xFF, FrNoPath);
        string real = FindInArchive(dir, file, false);
        if (!write)
        {
            // AMSDOS: a name without extension is also NAME.BAS, NAME.BIN
            if (real == null && !file.Contains('.'))
                real = FindInArchive(dir, file + ".BAS", false) ?? FindInArchive(dir, file + ".BIN", false);
            if (real == null)
                return (0xFF, FrNoFile);
            string path = ArchiveJoin(dir, real);
            if ((mode & FaWrite) == 0 || _archive.ReadOnly)
            {
                try
                {
                    _files[fd] = new OpenFile { Stream = _archive.OpenRead(path), InArchive = true };
                }
                catch (Exception)
                {
                    return (0xFF, FrDiskErr);
                }
                return ((byte)fd, FrOk);
            }
            MemoryStream copy = new();
            copy.Write(_archive.ReadAll(path));
            copy.Position = 0;
            _files[fd] = new OpenFile { Stream = copy, ZipPath = path };
            return ((byte)fd, FrOk);
        }
        if (_archive.ReadOnly)
            return (0xFF, FrDenied);
        if ((mode & FaCreateNew) != 0 && real != null)
            return (0xFF, FrExist);
        bool create = (mode & FaCreateAlways) != 0;
        if (!create && (mode & (FaOpenAlways | FaCreateNew)) == 0 && real == null)
            return (0xFF, FrNoFile);
        MemoryStream stream = new();
        if (!create && real != null)
        {
            stream.Write(_archive.ReadAll(ArchiveJoin(dir, real)));
            stream.Position = 0;
        }
        _files[fd] = new OpenFile
        {
            Stream = stream,
            ZipPath = ArchiveJoin(dir, real ?? file),
            AddExtension = (mode & FaRealMode) == 0 && !file.Contains('.'),
        };
        return ((byte)fd, FrOk);
    }

    /// <summary>A file of the archive closed: written into it (with .BAS / .BIN as AMSDOS when it has no extension).</summary>
    void CloseInArchive(OpenFile f)
    {
        if (_archive == null || _archive.ReadOnly || f.Stream is not MemoryStream m)
            return;
        byte[] data = m.ToArray();
        string path = f.ZipPath;
        if (f.AddExtension && TypeExtension(data) is string ext)
        {
            string dir = ArchiveParent(path);
            string name = ArchiveLeaf(path) + ext;
            path = ArchiveJoin(dir, FindInArchive(dir, name, false) ?? name);
        }
        _archive.Put(path, data);
        _archive.Save();
    }

    void ArchiveDirectory(string dir, string mask)
    {
        Regex regex = Mask(mask);
        string[] folders = _archive.Names(dir, true).ToArray();
        string[] files = _archive.Names(dir, false).ToArray();
        Dictionary<string, string> aliases = ShortNames(folders.Concat(files));
        foreach (string d in folders.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            if (regex.IsMatch(d) || regex.IsMatch(aliases[d]))
                _dirEntries.Add([d, aliases[d], "-1", "0"]);
        foreach (string f in files.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            if (regex.IsMatch(f) || regex.IsMatch(aliases[f]))
                _dirEntries.Add([f, aliases[f], _archive.Size(ArchiveJoin(dir, f)).ToString(), _archive.ReadOnly ? "1" : "0"]);
    }

    string EraseInArchive(string dir, string mask)
    {
        if (mask.Length == 0)
            return "Bad file name.";
        if (_archive.ReadOnly)
            return ReadOnlyArchive;
        Regex regex = Mask(mask);
        string[] files = _archive.Names(dir, false).ToArray();
        Dictionary<string, string> aliases = ShortNames(files);
        int count = 0;
        foreach (string f in files.Where(f => regex.IsMatch(f) || regex.IsMatch(aliases[f])))
        {
            _archive.Remove(ArchiveJoin(dir, f));
            count++;
        }
        // an empty folder can be erased too
        if (count == 0 && FindInArchive(dir, mask, true) is string d && !_archive.Names(ArchiveJoin(dir, d), null).Any())
        {
            _archive.RemoveFolder(ArchiveJoin(dir, d));
            count++;
        }
        return count == 0 ? $"{mask} not found." : _archive.Save();
    }

    string RenameInArchive(string d1, string n1, string d2, string n2)
    {
        if (_archive.ReadOnly)
            return ReadOnlyArchive;
        string r1 = FindInArchive(d1, n1);
        string r2 = FindInArchive(d2, n2);
        (string fromDir, string from, string toDir, string to) = r1 != null && r2 == null ? (d1, r1, d2, n2)
            : r2 != null && r1 == null ? (d2, r2, d1, n1)
            : (null, null, null, null);
        if (from == null)
            return r1 == null ? $"{n1} not found." : $"{n2} already exists.";
        string src = ArchiveJoin(fromDir, from);
        string dst = ArchiveJoin(toDir, to);
        if (_archive.IsFolder(src))
            _archive.MoveFolder(src, dst);
        else
        {
            byte[] data = _archive.ReadAll(src);
            _archive.Remove(src);
            _archive.Put(dst, data);
        }
        return _archive.Save();
    }

    string MakeDirectoryInArchive(string dir, string name)
    {
        if (name.Length == 0)
            return "Bad directory name.";
        if (_archive.ReadOnly)
            return ReadOnlyArchive;
        if (FindInArchive(dir, name) != null)
            return $"{name} already exists.";
        _archive.AddFolder(ArchiveJoin(dir, name));
        return _archive.Save();
    }

    // ------------------------------------------------------------------ a file of the card or of the archive
    /// <summary>Where a file is (the card, or the archive entered); null when its folder is missing.</summary>
    Located? Locate(string path)
    {
        if (_archive != null)
        {
            switch (ZipSplit(path))
            {
                case null:
                    return null;
                case (false, string zd, string zn):
                    return zn.Length == 0 ? null : new Located(true, zd, zn, FindInArchive(zd, zn, false));
                case (true, _, string rest):
                    path = rest;
                    break;
            }
        }
        if (Split(path) is not (string dir, string name) || name.Length == 0)
            return null;
        return new Located(false, dir, name, FindName(dir, name, false));
    }

    byte[] ReadLocated(Located l) => l.Archive ? _archive.ReadAll(ArchiveJoin(l.Dir, l.Real))
        : File.ReadAllBytes(System.IO.Path.Combine(FullDir(l.Dir), l.Real));

    Stream OpenLocated(Located l) => l.Archive ? _archive.OpenRead(ArchiveJoin(l.Dir, l.Real))
        : new FileStream(System.IO.Path.Combine(FullDir(l.Dir), l.Real), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

    /// <summary>A file written (made or replaced): null, or the error.</summary>
    string WriteLocated(Located l, byte[] data)
    {
        if (l.Archive)
        {
            if (_archive.ReadOnly)
                return ReadOnlyArchive;
            _archive.Put(ArchiveJoin(l.Dir, l.Real ?? l.Name), data);
            return _archive.Save();
        }
        File.WriteAllBytes(System.IO.Path.Combine(FullDir(l.Dir), l.Real ?? l.Name), data);
        return null;
    }
}
