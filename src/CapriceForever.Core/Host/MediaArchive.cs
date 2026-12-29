// CapriceForever.Core - Media files inside .zip archives (TEmulator: CONTAINER_ZIP_EXT / TZIPContainer) and .rar
// archives (read with SharpCompress, in C#: RAR 1.5 to 5, solid archives; they are only read).
// A file of an archive is named "<archive.zip>|<entry>" ('|' cannot appear in a Windows file name).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Readers;

namespace CapriceForever.Core.Host;

public static class MediaArchive
{
    public const char Separator = '|';

    public static bool IsArchive(string path) =>
        path != null && !path.Contains(Separator) && (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase) || IsRar(path));

    /// <summary>A .rar archive (read with SharpCompress).</summary>
    public static bool IsRar(string path) => path != null && Path.GetExtension(path).Equals(".rar", StringComparison.OrdinalIgnoreCase);

    /// <summary>The name of an entry of a .rar archive, "/" between its folders.</summary>
    static string RarName(IArchiveEntry e) => (e.Key ?? "").Replace('\\', '/');

    /// <summary>
    /// All the folders and files of a .rar archive, read in one pass (a solid archive is read only once):
    /// path ("/" between the folders), folder or not, bytes (null for a folder). Stops (returns null) beyond
    /// <paramref name="maxSize"/> bytes of files.
    /// </summary>
    public static List<(string Path, bool Folder, byte[] Data)> ReadAllRar(string archive, long maxSize)
    {
        List<(string, bool, byte[])> list = [];
        using IArchive rar = ArchiveFactory.OpenArchive(archive, new ReaderOptions());
        long total = 0;
        if (!rar.IsSolid)
        {
            // each file read alone
            foreach (IArchiveEntry e in rar.Entries)
            {
                if (e.IsDirectory)
                {
                    list.Add((RarName(e).TrimEnd('/'), true, null));
                    continue;
                }
                total += e.Size;
                if (total > maxSize)
                    return null;
                using Stream s = e.OpenEntryStream();
                using MemoryStream m = new((int)Math.Min(e.Size, int.MaxValue));
                s.CopyTo(m);
                list.Add((RarName(e), false, m.ToArray()));
            }
            return list;
        }
        // a solid archive: all its files in one pass (each one depends on those before it)
        using IReader reader = rar.ExtractAllEntries();
        while (reader.MoveToNextEntry())
        {
            string name = (reader.Entry.Key ?? "").Replace('\\', '/');
            if (reader.Entry.IsDirectory)
            {
                list.Add((name.TrimEnd('/'), true, null));
                continue;
            }
            total += reader.Entry.Size;
            if (total > maxSize)
                return null;
            using MemoryStream ms = new((int)Math.Min(reader.Entry.Size, int.MaxValue));
            reader.WriteEntryTo(ms);
            list.Add((name, false, ms.ToArray()));
        }
        return list;
    }

    public static string Combine(string archive, string entry) => archive + Separator + entry;

    /// <summary>Splits "&lt;archive&gt;|&lt;entry&gt;"; false for an ordinary file.</summary>
    public static bool TrySplit(string path, out string archive, out string entry)
    {
        int i = path?.IndexOf(Separator) ?? -1;
        archive = i > 0 ? path[..i] : null;
        entry = i > 0 ? path[(i + 1)..] : null;
        return i > 0;
    }

    public static bool IsInArchive(string path) => TrySplit(path, out _, out _);

    /// <summary>Files of an archive (directories and macOS metadata excluded).</summary>
    public static IReadOnlyList<(string Name, long Size)> List(string archive)
    {
        if (IsRar(archive))
        {
            using IArchive rar = ArchiveFactory.OpenArchive(archive, new ReaderOptions());
            return rar.Entries
                .Where(e => !e.IsDirectory && !RarName(e).StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(RarName(e)).StartsWith("._"))
                .Select(e => (RarName(e), e.Size))
                .ToList();
        }
        using ZipArchive zip = ZipFile.OpenRead(archive);
        return zip.Entries
            .Where(e => e.Name.Length > 0 && !e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase) && !e.Name.StartsWith("._"))
            .Select(e => (e.FullName, e.Length))
            .ToList();
    }

    public static byte[] Read(string path)
    {
        if (!TrySplit(path, out string archive, out string entryName))
            return File.ReadAllBytes(path);
        if (IsRar(archive))
        {
            using IArchive rar = ArchiveFactory.OpenArchive(archive, new ReaderOptions());
            string wanted = entryName.Replace('\\', '/');
            IArchiveEntry e = rar.Entries.FirstOrDefault(x => !x.IsDirectory && RarName(x) == wanted)
                ?? rar.Entries.FirstOrDefault(x => !x.IsDirectory && RarName(x).Equals(wanted, StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException(Lang.F("MediaArchive.MissingFromArchive", entryName, Path.GetFileName(archive)));
            using Stream rs = e.OpenEntryStream();
            using MemoryStream rm = new((int)Math.Min(e.Size, int.MaxValue));
            rs.CopyTo(rm);
            return rm.ToArray();
        }
        using ZipArchive zip = ZipFile.OpenRead(archive);
        ZipArchiveEntry entry = zip.GetEntry(entryName)
            ?? zip.Entries.FirstOrDefault(e => e.FullName.Equals(entryName, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException(Lang.F("MediaArchive.MissingFromArchive", entryName, Path.GetFileName(archive)));
        using Stream st = entry.Open();
        using MemoryStream ms = new((int)Math.Min(entry.Length, int.MaxValue));
        st.CopyTo(ms);
        return ms.ToArray();
    }

    public static bool Exists(string path)
    {
        if (!TrySplit(path, out string archive, out string entryName))
            return File.Exists(path);
        if (!File.Exists(archive))
            return false;
        try
        {
            if (IsRar(archive))
            {
                using IArchive rar = ArchiveFactory.OpenArchive(archive, new ReaderOptions());
                return rar.Entries.Any(e => !e.IsDirectory && RarName(e).Equals(entryName.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
            }
            using ZipArchive zip = ZipFile.OpenRead(archive);
            return zip.Entries.Any(e => e.FullName.Equals(entryName, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>An archive is never written back: its files are read-only for saving.</summary>
    public static bool IsReadOnly(string path) => !IsInArchive(path) && new FileInfo(path).IsReadOnly;

    /// <summary>File name to show: "game.dsk" for "C:\...\games.zip|disks/game.dsk".</summary>
    public static string DisplayName(string path)
    {
        if (path == null)
            return null;
        if (TrySplit(path, out _, out string entry))
            return Path.GetFileName(entry.Replace('\\', '/').Split('/').Last());
        return Path.GetFileName(path);
    }

    /// <summary>Folder where a modified copy can be saved (the folder of the archive).</summary>
    public static string Folder(string path) =>
        Path.GetDirectoryName(TrySplit(path, out string archive, out _) ? archive : path);
}
