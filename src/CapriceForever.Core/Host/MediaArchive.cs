// CapriceForever.Core - Media files inside .zip archives (TEmulator: CONTAINER_ZIP_EXT / TZIPContainer).
// A file of an archive is named "<archive.zip>|<entry>" ('|' cannot appear in a Windows file name).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace CapriceForever.Core.Host;

public static class MediaArchive
{
    public const char Separator = '|';

    public static bool IsArchive(string path) =>
        path != null && !path.Contains(Separator) && Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase);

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
