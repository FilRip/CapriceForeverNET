using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    /// <summary>
    /// An ISO 9660 image (CD, DVD) entered as a folder, read only and read as needed: only the folders seen are kept
    /// in memory, the files are read from the image when they are read. Long names: Joliet when the image has it,
    /// else Rock Ridge (NM), else the ISO 9660 names (without ";1").
    /// </summary>
    sealed class IsoImage : IArchive
    {
        const int SectorSize = 2048;

        readonly string _file;
        readonly FileStream _stream;                          // the image, to read its folders
        readonly bool _joliet;
        readonly IsoEntry _root;
        readonly Dictionary<string, List<IsoEntry>> _folders = new(StringComparer.Ordinal);

        public string Name { get; }
        public string Current { get; set; } = "";
        public bool ReadOnly => true;

        IsoImage(string file, string name, FileStream stream, bool joliet, IsoEntry root)
        {
            _file = file;
            Name = name;
            _stream = stream;
            _joliet = joliet;
            _root = root;
        }

        /// <summary>The image opened (null when it is not an ISO 9660 image).</summary>
        public static IsoImage Open(string file, string name)
        {
            FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                IsoEntry primary = null, joliet = null;
                byte[] d = new byte[SectorSize];
                for (int sector = 16; sector < 64; sector++)
                {
                    stream.Position = (long)sector * SectorSize;
                    if (stream.Read(d, 0, SectorSize) != SectorSize || Encoding.ASCII.GetString(d, 1, 5) != "CD001")
                        break;
                    if (d[0] == 255)
                        break;                                    // terminator
                    if (d[0] == 1 && primary == null)
                        primary = RootOf(d);
                    // supplementary descriptor with the escape sequence of UCS-2 (%/@, %/C, %/E): Joliet
                    else if (d[0] == 2 && joliet == null && d[88] == '%' && d[89] == '/' && d[90] is (byte)'@' or (byte)'C' or (byte)'E')
                        joliet = RootOf(d);
                }
                if (primary == null && joliet == null)
                {
                    stream.Dispose();
                    return null;
                }
                return new IsoImage(file, name, stream, joliet != null, joliet ?? primary);
            }
            catch (Exception)
            {
                stream.Dispose();
                throw;
            }
        }

        static IsoEntry RootOf(byte[] descriptor)
        {
            IsoEntry root = new() { Name = "", IsFolder = true };
            root.Extents.Add((BitConverter.ToUInt32(descriptor, 156 + 2), BitConverter.ToUInt32(descriptor, 156 + 10)));
            return root;
        }

        /// <summary>The entries of a folder of the image (read the first time), null when it is not a folder.</summary>
        List<IsoEntry> Folder(string path)
        {
            if (_folders.TryGetValue(path, out List<IsoEntry> list))
                return list;
            IsoEntry entry = path.Length == 0 ? _root : Entry(path);
            if (entry == null || !entry.IsFolder)
                return null;
            list = ReadFolder(entry);
            _folders[path] = list;
            return list;
        }

        IsoEntry Entry(string path)
        {
            List<IsoEntry> parent = Folder(ArchiveParent(path));
            string leaf = ArchiveLeaf(path);
            return parent?.FirstOrDefault(e => e.Name == leaf);
        }

        List<IsoEntry> ReadFolder(IsoEntry folder)
        {
            (uint lba, uint length) = folder.Extents[0];
            byte[] data = new byte[Math.Min(length, 16u * 1024 * 1024)];
            _stream.Position = (long)lba * SectorSize;
            _stream.ReadExactly(data);
            List<IsoEntry> list = [];
            IsoEntry previous = null;
            int pos = 0;
            while (pos < data.Length)
            {
                int len = data[pos];
                if (len == 0)
                {
                    pos = (pos / SectorSize + 1) * SectorSize;    // the records do not cross the sectors
                    continue;
                }
                if (pos + len > data.Length || len < 34)
                    break;
                uint extent = BitConverter.ToUInt32(data, pos + 2);
                uint size = BitConverter.ToUInt32(data, pos + 10);
                byte flags = data[pos + 25];
                int nameLength = data[pos + 32];
                bool dot = nameLength == 1 && data[pos + 33] is 0 or 1;
                if (!dot && (flags & 1) == 0)                      // not hidden
                {
                    string name = _joliet ? Encoding.BigEndianUnicode.GetString(data, pos + 33, nameLength & ~1)
                        : Encoding.ASCII.GetString(data, pos + 33, nameLength);
                    if (!_joliet)
                    {
                        int su = pos + 33 + nameLength + ((nameLength & 1) == 0 ? 1 : 0);
                        name = RockRidgeName(data, su, pos + len) ?? name;
                    }
                    int semi = name.IndexOf(';');
                    if (semi >= 0)
                        name = name[..semi];
                    if (name.EndsWith('.') && (flags & 2) == 0)
                        name = name.TrimEnd('.');
                    if (previous != null && previous.MoreExtents && previous.Name == name)
                    {
                        previous.Extents.Add((extent, size));         // a file in several extents
                        previous.MoreExtents = (flags & 0x80) != 0;
                    }
                    else
                    {
                        previous = new IsoEntry { Name = name, IsFolder = (flags & 2) != 0, MoreExtents = (flags & 0x80) != 0 };
                        previous.Extents.Add((extent, size));
                        if (name.Length > 0 && !name.StartsWith('.'))
                            list.Add(previous);
                    }
                }
                pos += len;
            }
            return list;
        }

        /// <summary>The name of a Rock Ridge NM entry of the system use area, null when it has none.</summary>
        static string RockRidgeName(byte[] data, int start, int end)
        {
            StringBuilder name = null;
            int pos = start;
            while (pos + 4 <= end)
            {
                int len = data[pos + 2];
                if (len < 4 || pos + len > end)
                    break;
                if (data[pos] == 'N' && data[pos + 1] == 'M' && len >= 5 && (data[pos + 4] & 6) == 0)
                {
                    name ??= new StringBuilder();
                    name.Append(Encoding.UTF8.GetString(data, pos + 5, len - 5));
                }
                pos += len;
            }
            return name?.ToString();
        }

        public bool IsFolder(string path) => Folder(path) != null;

        public IEnumerable<string> Names(string dir, bool? wantDirectory) =>
            (Folder(dir) ?? []).Where(e => wantDirectory == null || e.IsFolder == wantDirectory).Select(e => e.Name);

        public long Size(string path) => Entry(path)?.Size ?? 0;

        public Stream OpenRead(string path)
        {
            IsoEntry e = Entry(path) ?? throw new FileNotFoundException(path);
            return new IsoFileStream(new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.Read),
                e.Extents.Select(x => ((long)x.Lba * SectorSize, (long)x.Length)).ToArray());
        }

        public byte[] ReadAll(string path)
        {
            using Stream s = OpenRead(path);
            byte[] data = new byte[s.Length];
            s.ReadExactly(data);
            return data;
        }

        public void Put(string path, byte[] data) => throw new NotSupportedException();
        public void Remove(string path) => throw new NotSupportedException();
        public void AddFolder(string path) => throw new NotSupportedException();
        public void RemoveFolder(string path) => throw new NotSupportedException();
        public void MoveFolder(string from, string to) => throw new NotSupportedException();
        public string Save() => ReadOnlyIso;

        public void Dispose() => _stream.Dispose();
    }
}
