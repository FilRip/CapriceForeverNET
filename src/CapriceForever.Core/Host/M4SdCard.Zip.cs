// CapriceForever.Core - A ZIP archive of the micro SD card of the M4 Board entered as a folder (|CD,"GAMES.ZIP"):
// CAT shows its files, LOAD, RUN, SAVE, |ERA, |REN, |MKDIR, |COPYF work in it as on the card, a DSK image or a
// cartridge in it is entered as on the card (written again into the archive). The archive is read into memory when
// it is entered, and written again (all of it) at each change.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    static bool IsZip(string name) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    bool EnterZip(string dir, string name)
    {
        try
        {
            ZipFolder zip = ZipFolder.Load(System.IO.Path.Combine(FullDir(dir), name), name);
            if (zip == null)
                return false;
            _current = dir;
            _zip = zip;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    void LeaveZip()
    {
        if (_zip == null)
            return;
        LeaveDsk();
        foreach (int fd in _files.Where(f => f.Value.ZipPath != null).Select(f => f.Key).ToList())
            Close(fd);
        _zip = null;
    }

    /// <summary>
    /// A path in the ZIP archive entered: its folder in the archive and the last name; or, when it goes out of the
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
        List<string> parts = [.. _zip.Current.Split('/', StringSplitOptions.RemoveEmptyEntries)];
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
            string real = _zip.FindName(dir, item, wantDirectory: true);
            if (real == null)
                return null;
            parts.Add(real);
        }
        return (false, string.Join('/', parts), "");
    }

    /// <summary>|CD in the archive: a folder of it, a DSK image (or cartridge) of it, or out of it.</summary>
    bool ChangeDirectoryInZip(string path)
    {
        string trimmed = path.TrimEnd('/');
        switch (ZipSplit(trimmed.Length == 0 ? "/" : trimmed))
        {
            default:
                return false;
            case (true, _, string rest):
                {
                    ZipFolder zip = _zip;
                    string current = _current;
                    LeaveZip();
                    if (rest.Length == 0 || ChangeDirectory(rest))
                        return true;
                    _zip = zip;             // back where it was
                    _current = current;
                    return false;
                }
            case (false, string dir, string name):
                {
                    if (name.Length == 0)
                    {
                        _zip.Current = dir;
                        return true;
                    }
                    if (_zip.FindName(dir, name, true) is string folder)
                    {
                        _zip.Current = ZipFolder.Join(dir, folder);
                        return true;
                    }
                    if (_zip.FindName(dir, name, false) is string file && IsDiskFile(file))
                    {
                        string entry = ZipFolder.Join(dir, file);
                        ZipFolder zip = _zip;
                        return EnterDsk(_current, file, zip.Files[entry], bytes =>
                        {
                            zip.Put(entry, bytes);
                            return zip.Save();
                        });
                    }
                    return false;
                }
        }
    }

    (byte Fd, byte Result) OpenInZip(int fd, byte mode, bool write, string dir, string file)
    {
        if (file.Length == 0)
            return (0xFF, FrNoPath);
        string real = _zip.FindName(dir, file, false);
        if (!write)
        {
            // AMSDOS: a name without extension is also NAME.BAS, NAME.BIN
            if (real == null && !file.Contains('.'))
                real = _zip.FindName(dir, file + ".BAS", false) ?? _zip.FindName(dir, file + ".BIN", false);
            if (real == null)
                return (0xFF, FrNoFile);
            string path = ZipFolder.Join(dir, real);
            byte[] data = _zip.Files[path];
            if ((mode & FaWrite) == 0)
            {
                _files[fd] = new OpenFile { Stream = new MemoryStream(data, false) };
                return ((byte)fd, FrOk);
            }
            MemoryStream copy = new();
            copy.Write(data);
            copy.Position = 0;
            _files[fd] = new OpenFile { Stream = copy, ZipPath = path };
            return ((byte)fd, FrOk);
        }
        if ((mode & FaCreateNew) != 0 && real != null)
            return (0xFF, FrExist);
        bool create = (mode & FaCreateAlways) != 0;
        if (!create && (mode & (FaOpenAlways | FaCreateNew)) == 0 && real == null)
            return (0xFF, FrNoFile);
        MemoryStream stream = new();
        if (!create && real != null)
        {
            stream.Write(_zip.Files[ZipFolder.Join(dir, real)]);
            stream.Position = 0;
        }
        _files[fd] = new OpenFile
        {
            Stream = stream,
            ZipPath = ZipFolder.Join(dir, real ?? file),
            AddExtension = (mode & FaRealMode) == 0 && !file.Contains('.'),
        };
        return ((byte)fd, FrOk);
    }

    /// <summary>A file of the archive closed: written into it (with .BAS / .BIN as AMSDOS when it has no extension).</summary>
    void CloseInZip(OpenFile f)
    {
        if (_zip == null || f.Stream is not MemoryStream m)
            return;
        byte[] data = m.ToArray();
        string path = f.ZipPath;
        if (f.AddExtension && TypeExtension(data) is string ext)
        {
            string dir = ZipFolder.Parent(path);
            string name = path[(dir.Length == 0 ? 0 : dir.Length + 1)..] + ext;
            path = ZipFolder.Join(dir, _zip.FindName(dir, name, false) ?? name);
        }
        _zip.Put(path, data);
        _zip.Save();
    }

    void ZipDirectory(string dir, string mask)
    {
        Regex regex = Mask(mask);
        string[] folders = _zip.Names(dir, true).ToArray();
        string[] files = _zip.Names(dir, false).ToArray();
        Dictionary<string, string> aliases = ShortNames(folders.Concat(files));
        foreach (string d in folders.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            if (regex.IsMatch(d) || regex.IsMatch(aliases[d]))
                _dirEntries.Add([d, aliases[d], "-1", "0"]);
        foreach (string f in files.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            if (regex.IsMatch(f) || regex.IsMatch(aliases[f]))
                _dirEntries.Add([f, aliases[f], _zip.Files[ZipFolder.Join(dir, f)].Length.ToString(), "0"]);
    }

    string EraseInZip(string dir, string mask)
    {
        if (mask.Length == 0)
            return "Bad file name.";
        Regex regex = Mask(mask);
        string[] files = _zip.Names(dir, false).ToArray();
        Dictionary<string, string> aliases = ShortNames(files);
        int count = 0;
        foreach (string f in files.Where(f => regex.IsMatch(f) || regex.IsMatch(aliases[f])))
        {
            _zip.Remove(ZipFolder.Join(dir, f));
            count++;
        }
        // an empty folder can be erased too
        if (count == 0 && _zip.FindName(dir, mask, true) is string d && !_zip.Names(ZipFolder.Join(dir, d), null).Any())
        {
            _zip.Folders.Remove(ZipFolder.Join(dir, d));
            count++;
        }
        return count == 0 ? $"{mask} not found." : _zip.Save();
    }

    string RenameInZip(string d1, string n1, string d2, string n2)
    {
        string r1 = _zip.FindName(d1, n1);
        string r2 = _zip.FindName(d2, n2);
        (string fromDir, string from, string toDir, string to) = r1 != null && r2 == null ? (d1, r1, d2, n2)
            : r2 != null && r1 == null ? (d2, r2, d1, n1)
            : (null, null, null, null);
        if (from == null)
            return r1 == null ? $"{n1} not found." : $"{n2} already exists.";
        string src = ZipFolder.Join(fromDir, from);
        string dst = ZipFolder.Join(toDir, to);
        if (_zip.Files.TryGetValue(src, out byte[] data))
        {
            _zip.Remove(src);
            _zip.Put(dst, data);
        }
        else
            _zip.MoveFolder(src, dst);
        return _zip.Save();
    }

    string MakeDirectoryInZip(string dir, string name)
    {
        if (name.Length == 0)
            return "Bad directory name.";
        if (_zip.FindName(dir, name) != null)
            return $"{name} already exists.";
        _zip.Folders.Add(ZipFolder.Join(dir, name));
        return _zip.Save();
    }

    // ------------------------------------------------------------------ a file of the card or of the archive
    /// <summary>Where a file is (the card, or the ZIP archive entered); null when its folder is missing.</summary>
    Located? Locate(string path)
    {
        if (_zip != null)
        {
            switch (ZipSplit(path))
            {
                case null:
                    return null;
                case (false, string zd, string zn):
                    return zn.Length == 0 ? null : new Located(true, zd, zn, _zip.FindName(zd, zn, false));
                case (true, _, string rest):
                    path = rest;
                    break;
            }
        }
        if (Split(path) is not (string dir, string name) || name.Length == 0)
            return null;
        return new Located(false, dir, name, FindName(dir, name, false));
    }

    byte[] ReadLocated(Located l) => l.Zip ? _zip.Files[ZipFolder.Join(l.Dir, l.Real)]
        : File.ReadAllBytes(System.IO.Path.Combine(FullDir(l.Dir), l.Real));

    /// <summary>A file written (made or replaced): null, or the error.</summary>
    string WriteLocated(Located l, byte[] data)
    {
        if (l.Zip)
        {
            _zip.Put(ZipFolder.Join(l.Dir, l.Real ?? l.Name), data);
            return _zip.Save();
        }
        File.WriteAllBytes(System.IO.Path.Combine(FullDir(l.Dir), l.Real ?? l.Name), data);
        return null;
    }
}
