// Paths written on Windows (profiles .ini, scripts of the original: "Roms\Utopia.rom", "C:\Jeux\jeu.dsk") found on
// Linux, where the separator is "/" and the names are case sensitive.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CapriceForever.Core.Host;

public static class PathCase
{
    /// <summary>The separators "\" of a Windows path made "/" (Linux, macOS); unchanged on Windows.</summary>
    public static string Normalize(string path)
    {
        if (string.IsNullOrEmpty(path) || Path.DirectorySeparatorChar == '\\')
            return path;
        return path.Replace('\\', '/');
    }

    /// <summary>A drive letter path of Windows ("C:\...", "C:/...") met on another system (always false on Windows).</summary>
    public static bool IsWindowsRooted(string path) =>
        !OperatingSystem.IsWindows() && path != null && path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/');

    /// <summary>
    /// The existing file <paramref name="relative"/> in <paramref name="baseDir"/>: as it is, otherwise each folder and the
    /// file looked for without regard to the case. Null when there is none.
    /// </summary>
    public static string FindFile(string baseDir, string relative)
    {
        if (string.IsNullOrEmpty(relative))
            return null;
        relative = Normalize(relative);
        if (Path.IsPathRooted(relative) && !IsWindowsRooted(relative))
            return File.Exists(relative) ? relative : FindFrom(Path.GetPathRoot(relative), relative[Path.GetPathRoot(relative).Length..]);
        if (string.IsNullOrEmpty(baseDir) || IsWindowsRooted(relative))
            return null;
        string direct = Path.Combine(baseDir, relative);
        if (File.Exists(direct))
            return direct;
        return FindFrom(baseDir, relative);
    }

    static string FindFrom(string dir, string relative)
    {
        string[] parts = relative.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (!Directory.Exists(dir))
                return null;
            bool last = i == parts.Length - 1;
            string exact = Path.Combine(dir, parts[i]);
            if (last ? File.Exists(exact) : Directory.Exists(exact))
            {
                dir = exact;
                continue;
            }
            string name = parts[i];
            try
            {
                IEnumerable<string> entries = last ? Directory.EnumerateFiles(dir) : Directory.EnumerateDirectories(dir);
                string found = entries.FirstOrDefault(e => string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase));
                if (found == null)
                    return null;
                dir = found;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
        return File.Exists(dir) ? dir : null;
    }
}
