using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    /// <summary>
    /// A RAR archive entered as a folder (|CD,"GAMES.RAR"): its files and folders read into memory when it is entered
    /// (MediaArchive.ReadAllRar, SharpCompress; a solid archive is read once). Read only: no program writes RAR.
    /// </summary>
    sealed class RarFolder : IArchive
    {
        const long MaxSize = 64L * 1024 * 1024;               // all the files of the archive, uncompressed

        public string Name { get; private init; }
        public string Current { get; set; } = "";
        public bool ReadOnly => true;
        readonly List<string> _order = [];                    // the files, in the order of the archive
        readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
        readonly HashSet<string> _folders = new(StringComparer.Ordinal);

        /// <summary>The files of an archive (null when it cannot be read or is too big).</summary>
        public static RarFolder Load(string file, string name)
        {
            List<(string Path, bool Folder, byte[] Data)> entries = MediaArchive.ReadAllRar(file, MaxSize);
            if (entries == null)
                return null;
            RarFolder r = new() { Name = name };
            foreach ((string p, bool folder, byte[] data) in entries)
            {
                string path = string.Join('/', p.Split('/', StringSplitOptions.RemoveEmptyEntries));
                if (path.Length == 0 || path.StartsWith("__MACOSX", StringComparison.Ordinal))
                    continue;
                if (folder)
                {
                    r.AddFolderOf(path);
                    continue;
                }
                if (!r._files.ContainsKey(path))
                    r._order.Add(path);
                r._files[path] = data;
                r.AddFolderOf(ArchiveParent(path));
            }
            return r;
        }

        void AddFolderOf(string folder)
        {
            for (string d = folder; d.Length > 0; d = ArchiveParent(d))
                _folders.Add(d);
        }

        public bool IsFolder(string path) => path.Length == 0 || _folders.Contains(path);

        public IEnumerable<string> Names(string dir, bool? wantDirectory)
        {
            IEnumerable<string> folders = wantDirectory == false ? [] : _folders.Where(f => ArchiveParent(f) == dir).Select(ArchiveLeaf);
            IEnumerable<string> files = wantDirectory == true ? [] : _order.Where(f => ArchiveParent(f) == dir).Select(ArchiveLeaf);
            return folders.Concat(files).Where(n => !n.StartsWith('.'));
        }

        public long Size(string path) => _files[path].Length;

        public Stream OpenRead(string path) => new MemoryStream(_files[path], false);

        public byte[] ReadAll(string path) => _files[path];

        // read only: the card answers before calling these
        public void Put(string path, byte[] data)
        {
        }

        public void Remove(string path)
        {
        }

        public void AddFolder(string path)
        {
        }

        public void RemoveFolder(string path)
        {
        }

        public void MoveFolder(string from, string to)
        {
        }

        public string Save() => ReadOnlyRar;

        public void Dispose()
        {
        }
    }
}
