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
    sealed class ZipFolder
    {
        const long MaxSize = 64L * 1024 * 1024;               // all the files of the archive, uncompressed

        public string File;                                   // the archive on the PC
        public string Name;                                   // its name in its folder of the card
        public string Current = "";                           // folder of the archive, "" (its root) or "A/B"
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
                    z.AddFolders(path);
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
                        for (string d = Parent(f); d.Length > 0; d = Parent(d))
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

        public static string Join(string dir, string name) => dir.Length == 0 ? name : dir + "/" + name;

        public static string Parent(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash < 0 ? "" : path[..slash];
        }

        static string Leaf(string path) => path[(path.LastIndexOf('/') + 1)..];

        void AddFolders(string folder)
        {
            for (string d = folder; d.Length > 0; d = Parent(d))
                Folders.Add(d);
        }

        /// <summary>A file added or replaced (its folders made).</summary>
        public void Put(string path, byte[] data)
        {
            if (!Files.ContainsKey(path))
                Order.Add(path);
            Files[path] = data;
            AddFolders(Parent(path));
        }

        public void Remove(string path)
        {
            if (Files.Remove(path))
                Order.Remove(path);
        }

        public bool IsFolder(string path) => path.Length == 0 || Folders.Contains(path);

        /// <summary>The files (false), the folders (true) or both (null) of a folder of the archive: their names.</summary>
        public IEnumerable<string> Names(string dir, bool? wantDirectory)
        {
            IEnumerable<string> folders = wantDirectory == false ? [] : Folders.Where(f => Parent(f) == dir).Select(Leaf);
            IEnumerable<string> files = wantDirectory == true ? [] : Order.Where(f => Parent(f) == dir).Select(Leaf);
            return folders.Concat(files).Where(n => !n.StartsWith('.'));
        }

        /// <summary>The real name of a file or folder of a folder of the archive (any case, or its 8.3 name), null if none.</summary>
        public string FindName(string dir, string name, bool? wantDirectory = null)
        {
            if (!IsFolder(dir) || name.Length == 0)
                return null;
            string[] names = Names(dir, wantDirectory).ToArray();
            string exact = names.FirstOrDefault(n => n == name) ?? names.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
                return exact;
            Dictionary<string, string> aliases = ShortNames(names);
            return aliases.FirstOrDefault(a => string.Equals(a.Value.Replace(" ", "").TrimEnd('.'), name.Replace(" ", "").TrimEnd('.'), StringComparison.OrdinalIgnoreCase)).Key;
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
            AddFolders(Parent(to));
            if (Current == from || Current.StartsWith(from + "/", StringComparison.Ordinal))
                Current = Map(Current);
        }
    }
}
