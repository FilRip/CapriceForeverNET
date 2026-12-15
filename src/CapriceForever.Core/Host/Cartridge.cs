// CapriceForever.Core - CPC+ / GX4000 cartridges (.cpr), port of TEmulator::LoadCartridge.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CapriceForever.Core.Host;

public static class Cartridge
{
    const int CPR_HEADER_SIZE = 12;
    const int CPR_CHUNK_HEADER_SIZE = 8;

    /// <summary>System cartridge of the CPC+ (BASIC, AMSDOS and Burnin' Rubber), searched in the ROMs folder.</summary>
    public const string SystemCartridge = "CPC_PLUS.CPR";

    /// <summary>
    /// Reads the 16 Ko pages of a cartridge: RIFF "AMS!" file with "cbNN" chunks, otherwise a raw binary
    /// cut into 16 Ko pages (like the original).
    /// </summary>
    public static byte[][] Read(byte[] data)
    {
        if (data == null || data.Length < CPR_HEADER_SIZE) throw new InvalidDataException("Cartouche invalide.");
        var pages = new List<byte[]>();
        if (data.AsSpan(0, 4).SequenceEqual("RIFF"u8) && data.AsSpan(8, 4).SequenceEqual("AMS!"u8))
        {
            long total = Math.Min(ChunkSize(data, 0), data.Length);
            long offset = CPR_HEADER_SIZE;
            while (offset + CPR_CHUNK_HEADER_SIZE <= total)
            {
                int chunk = (int)offset;
                long size = ChunkSize(data, chunk);
                offset += CPR_CHUNK_HEADER_SIZE + size;
                if (data[chunk] == 'c' && data[chunk + 1] == 'b')
                {
                    int index = (data[chunk + 2] - '0') * 10 + (data[chunk + 3] - '0');
                    if (index < 0 || index > 99) continue;
                    while (pages.Count < index + 1) pages.Add(new byte[Native.ROM_SIZE]);
                    int count = (int)Math.Min(Math.Min(size, Native.ROM_SIZE), data.Length - chunk - CPR_CHUNK_HEADER_SIZE);
                    if (count > 0) Array.Copy(data, chunk + CPR_CHUNK_HEADER_SIZE, pages[index], 0, count);
                }
            }
        }
        else
        {
            for (int offset = 0; offset < data.Length; offset += Native.ROM_SIZE)
            {
                var page = new byte[Native.ROM_SIZE];
                Array.Copy(data, offset, page, 0, Math.Min(Native.ROM_SIZE, data.Length - offset));
                pages.Add(page);
            }
        }
        if (pages.Count == 0) throw new InvalidDataException("Cartouche vide.");
        return pages.ToArray();
    }

    static long ChunkSize(byte[] d, int p) =>
        d[p + 4] | (d[p + 5] << 8) | (d[p + 6] << 16) | ((long)d[p + 7] << 24);

    /// <summary>
    /// Finds a cartridge file named in a profile ("Cartridges\Game.cpr", a full path, or a plain name):
    /// searched from the Caprice Forever folder (parent of the ROMs folder), then in the ROMs folder.
    /// </summary>
    public static string Find(string name, string romsDirectory)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Equals("None", StringComparison.OrdinalIgnoreCase)) return null;
        if (MediaArchive.IsInArchive(name)) return MediaArchive.Exists(name) ? name : null;
        name = name.Replace('\\', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(name)) return File.Exists(name) ? name : null;
        var dirs = new List<string>();
        if (!string.IsNullOrEmpty(romsDirectory))
        {
            var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(romsDirectory));
            if (parent != null) dirs.Add(parent.FullName);
            dirs.Add(romsDirectory);
            if (parent != null) dirs.Add(Path.Combine(parent.FullName, "Cartridges"));
        }
        dirs.Add(AppContext.BaseDirectory);
        foreach (var dir in dirs)
        {
            foreach (var candidate in new[] { Path.Combine(dir, name), Path.Combine(dir, Path.GetFileName(name)) })
            {
                if (File.Exists(candidate)) return candidate;
                // case-insensitive search (Linux)
                string folder = Path.GetDirectoryName(candidate);
                if (!Directory.Exists(folder)) continue;
                string file = Path.GetFileName(candidate);
                var found = Directory.EnumerateFiles(folder).FirstOrDefault(f => string.Equals(Path.GetFileName(f), file, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
            }
        }
        return null;
    }
}
