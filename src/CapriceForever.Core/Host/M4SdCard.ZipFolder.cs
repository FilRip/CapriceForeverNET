using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    /// <summary>
    /// A ZIP archive entered as a folder (|CD,"GAMES.ZIP"): its files and folders in memory, written again into the
    /// archive at each change. The paths are those of the archive ("GAMES/X.BAS"), "/" between the folders.
    /// </summary>
    sealed class ZipFolder : IArchive
    {
        const long MaxSize = 64L * 1024 * 1024;               // all the files of the archive, uncompressed

        public string File { get; private init; }             // the archive on the PC
        public string Name { get; private init; }
        public string Current { get; set; } = "";
        public bool ReadOnly => false;
        public readonly List<string> Order = [];              // the files, in the order of the archive
        public readonly Dictionary<string, byte[]> Files = new(StringComparer.Ordinal);
        public readonly HashSet<string> Folders = new(StringComparer.Ordinal);

        /// <summary>The files of an archive (null when it cannot be read or is too big).</summary>
        public static ZipFolder Load(string file, string name)
        {
            ZipFolder z = new() { File = file, Name = name };
            using ZipArchive archive = ZipFile.OpenRead(file);
            long total = 0;
            foreach (ZipArchiveEntry e in archive.Entries)
            {
                string path = string.Join('/', e.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries));
                if (path.Length == 0 || path.StartsWith("__MACOSX", StringComparison.Ordinal))
                    continue;
                if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\'))
                {
                    z.AddFolder(path);
                    continue;
                }
                total += e.Length;
                if (total > MaxSize)
                    return null;
                byte[] data = new byte[e.Length];
                using (Stream s = e.Open())
                    s.ReadExactly(data);
                z.Put(path, data);
            }
            return z;
        }

        /// <summary>The archive written again (null, or the error).</summary>
        public string Save()
        {
            string temp = File + ".tmp";
            try
            {
                using (FileStream fs = new(temp, FileMode.Create, FileAccess.Write))
                using (ZipArchive archive = new(fs, ZipArchiveMode.Create))
                {
                    HashSet<string> implied = new(StringComparer.Ordinal);
                    foreach (string f in Order)
                        for (string d = ArchiveParent(f); d.Length > 0; d = ArchiveParent(d))
                            implied.Add(d);
                    foreach (string d in Folders.Where(d => !implied.Contains(d)).OrderBy(d => d, StringComparer.Ordinal))
                        archive.CreateEntry(d + "/");
                    foreach (string f in Order)
                    {
                        ZipArchiveEntry e = archive.CreateEntry(f, CompressionLevel.Optimal);
                        using Stream s = e.Open();
                        s.Write(Files[f]);
                    }
                }
                System.IO.File.Move(temp, File, true);
                return null;
            }
            catch (Exception ex)
            {
                try
                {
                    System.IO.File.Delete(temp);
                }
                catch (Exception)
                {
                }
                return ex.Message;
            }
        }

                public void AddFolder(string folder)
        {
            for (string d = folder; d.Length > 0; d = ArchiveParent(d))
                Folders.Add(d);
        }

        /// <summary>A file added or replaced (its folders made).</summary>
        public void Put(string path, byte[] data)
        {
            if (!Files.ContainsKey(path))
                Order.Add(path);
            Files[path] = data;
            AddFolder(ArchiveParent(path));
        }

        public void Remove(string path)
        {
            if (Files.Remove(path))
                Order.Remove(path);
        }

        public bool IsFolder(string path) => path.Length == 0 || Folders.Contains(path);

        public void RemoveFolder(string path) => Folders.Remove(path);

        public long Size(string path) => Files[path].Length;

        public Stream OpenRead(string path) => new MemoryStream(Files[path], false);

        public byte[] ReadAll(string path) => Files[path];

        public void Dispose()
        {
        }

        public IEnumerable<string> Names(string dir, bool? wantDirectory)
        {
            IEnumerable<string> folders = wantDirectory == false ? [] : Folders.Where(f => ArchiveParent(f) == dir).Select(ArchiveLeaf);
            IEnumerable<string> files = wantDirectory == true ? [] : Order.Where(f => ArchiveParent(f) == dir).Select(ArchiveLeaf);
            return folders.Concat(files).Where(n => !n.StartsWith('.'));
        }

        /// <summary>A folder renamed or moved, with all it holds.</summary>
        public void MoveFolder(string from, string to)
        {
            string Map(string p) => p == from ? to : p.StartsWith(from + "/", StringComparison.Ordinal) ? to + p[from.Length..] : p;
            for (int i = 0; i < Order.Count; i++)
            {
                string n = Map(Order[i]);
                if (n == Order[i])
                    continue;
                byte[] data = Files[Order[i]];
                Files.Remove(Order[i]);
                Files[n] = data;
                Order[i] = n;
            }
            string[] folders = [.. Folders];
            Folders.Clear();
            foreach (string f in folders)
                Folders.Add(Map(f));
            AddFolder(ArchiveParent(to));
            if (Current == from || Current.StartsWith(from + "/", StringComparison.Ordinal))
                Current = Map(Current);
        }
    }
}
