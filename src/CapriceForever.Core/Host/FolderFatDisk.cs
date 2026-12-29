// CapriceForever.Core - A folder of the PC seen by the CPC as an IDE disk (the disk of the Symbiface II): a FAT32
// volume made at the start from the files of the folder (partition table and boot sectors as XMassImage, long names),
// whose sectors are read from the files themselves; what the CPC writes is kept in memory, then written back into
// the folder (new, changed, renamed and deleted files and folders) once the disk has been quiet for a moment.
// Changes made on the PC while the CPC runs are seen at the next start of the machine.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed class FolderFatDisk : IDisposable
{
    const int SectorSize = 512;
    const uint PartitionStart = 2048;
    const ushort Reserved = 32;
    const int Fats = 2;
    const uint EndOfChain = 0x0FFFFFFF;

    readonly string _root;
    readonly uint _total, _partSectors, _fatSize, _clusters, _clusterSize;
    readonly byte _sectorsPerCluster;
    readonly uint _fatStart, _dataStart;            // sectors from the start of the disk
    readonly uint[] _fat;                           // the FAT (both copies on the disk show it)
    readonly Dictionary<uint, byte[]> _system = [];  // MBR, boot sectors, FSInfo: written by the CPC as they come
    readonly Dictionary<uint, byte[]> _written = []; // clusters written by the CPC (or folders made at the start)
    readonly Dictionary<uint, (string Path, long Offset)> _fromFile = []; // clusters read from a file of the folder
    readonly HashSet<uint> _dirty = [];              // clusters written since the last writing back
    Dictionary<string, Known> _known = new(StringComparer.OrdinalIgnoreCase);
    FileStream _open;                                // the last file read
    string _openPath;
    readonly byte[] _bootCopy;

    /// <summary>A file or a folder of the volume, as last written into the folder of the PC.</summary>
    sealed record Known(bool Folder, uint FirstCluster, uint Size);

    /// <summary>An entry of a folder of the volume.</summary>
    sealed record Entry(string Name, bool Folder, uint FirstCluster, uint Size, DateTime Time);

    /// <summary>Size of the disk in bytes.</summary>
    public long Length => (long)_total * SectorSize;

    /// <summary>Folder of the PC.</summary>
    public string Root => _root;

    /// <summary>Files of the folder left out at the start (the disk was full, or a file of 4 GB or more).</summary>
    public int LeftOut { get; private set; }

    /// <summary>The CPC wrote since the last writing back into the folder.</summary>
    public bool Modified => _dirty.Count > 0 || _systemDirty;
    bool _systemDirty;

    /// <summary>What the writing back did or why it stopped (for the log of the machine).</summary>
    public event Action<string> Log;

    /// <summary>The volume made from <paramref name="root"/>, of <paramref name="size"/> bytes (128 MB to 32 GB).</summary>
    public FolderFatDisk(string root, long size, string label = "SYMBIFACE2")
    {
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
        _total = (uint)Math.Clamp(size / SectorSize, 128L * 2048, 64L * 1024 * 1024);
        _partSectors = _total - PartitionStart;
        _sectorsPerCluster = (byte)(_total <= 260L * 2048 ? 2 : _total <= 8L * 1024 * 2048 ? 8 : 16);
        _clusterSize = _sectorsPerCluster * (uint)SectorSize;
        // FAT size (Microsoft FAT specification), as XMassImage
        uint tmp1 = _partSectors - Reserved;
        uint tmp2 = (256u * _sectorsPerCluster + Fats) / 2;
        _fatSize = (tmp1 + tmp2 - 1) / tmp2;
        _clusters = (_partSectors - Reserved - Fats * _fatSize) / _sectorsPerCluster;
        _fatStart = PartitionStart + Reserved;
        _dataStart = _fatStart + Fats * _fatSize;
        _fat = new uint[_clusters + 2];
        _fat[0] = 0x0FFFFFF8;
        _fat[1] = EndOfChain;
        _next = 2;
        uint rootCluster = AllocateFolder(_root, 0, isRoot: true, Label11(label));
        _bootCopy = MakeSystemSectors(label, rootCluster);
    }

    // ------------------------------------------------------------------ sectors

    /// <summary>Reads the sectors at <paramref name="offset"/> (a multiple of 512) into <paramref name="buffer"/>.</summary>
    public void Read(long offset, Span<byte> buffer)
    {
        for (int done = 0; done < buffer.Length; done += SectorSize)
            ReadSector((uint)((offset + done) / SectorSize), buffer.Slice(done, Math.Min(SectorSize, buffer.Length - done)));
    }

    /// <summary>Writes the sectors at <paramref name="offset"/> (a multiple of 512).</summary>
    public void Write(long offset, ReadOnlySpan<byte> buffer)
    {
        for (int done = 0; done < buffer.Length; done += SectorSize)
            WriteSector((uint)((offset + done) / SectorSize), buffer.Slice(done, Math.Min(SectorSize, buffer.Length - done)));
    }

    void ReadSector(uint sector, Span<byte> into)
    {
        into.Clear();
        if (sector >= _total)
            return;
        if (sector < _fatStart)
        {
            if (_system.TryGetValue(sector, out byte[] s))
                s.AsSpan(0, into.Length).CopyTo(into);
            return;
        }
        if (sector < _dataStart)
        {
            // one of the two FATs: 128 entries per sector
            uint first = (sector - _fatStart) % _fatSize * 128;
            for (int i = 0; i < 128 && first + i < _fat.Length && i * 4 < into.Length; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(into.Slice(i * 4), _fat[first + i]);
            return;
        }
        uint cluster = (sector - _dataStart) / _sectorsPerCluster + 2;
        int at = (int)((sector - _dataStart) % _sectorsPerCluster) * SectorSize;
        if (cluster >= _fat.Length)
            return;
        if (_written.TryGetValue(cluster, out byte[] data))
        {
            data.AsSpan(at, into.Length).CopyTo(into);
            return;
        }
        if (_fromFile.TryGetValue(cluster, out (string Path, long Offset) f))
            ReadFile(f.Path, f.Offset + at, into);
    }

    void WriteSector(uint sector, ReadOnlySpan<byte> from)
    {
        if (sector >= _total)
            return;
        if (sector < _fatStart)
        {
            if (!_system.TryGetValue(sector, out byte[] s))
                _system[sector] = s = new byte[SectorSize];
            from.CopyTo(s);
            _systemDirty = true;
            return;
        }
        if (sector < _dataStart)
        {
            uint first = (sector - _fatStart) % _fatSize * 128;
            for (int i = 0; i < 128 && first + i < _fat.Length && i * 4 + 4 <= from.Length; i++)
                _fat[first + i] = BinaryPrimitives.ReadUInt32LittleEndian(from.Slice(i * 4)) & 0x0FFFFFFF;
            return;
        }
        uint cluster = (sector - _dataStart) / _sectorsPerCluster + 2;
        int at = (int)((sector - _dataStart) % _sectorsPerCluster) * SectorSize;
        if (cluster >= _fat.Length)
            return;
        if (!_written.TryGetValue(cluster, out byte[] data))
        {
            // copy on write: the rest of the cluster from its file
            data = new byte[_clusterSize];
            if (_fromFile.TryGetValue(cluster, out (string Path, long Offset) f))
                ReadFile(f.Path, f.Offset, data);
            _written[cluster] = data;
            _fromFile.Remove(cluster);
        }
        from.CopyTo(data.AsSpan(at));
        _dirty.Add(cluster);
    }

    /// <summary>Bytes of a file of the folder (zeros beyond its end, or when it can no longer be read).</summary>
    void ReadFile(string path, long offset, Span<byte> into)
    {
        into.Clear();
        try
        {
            if (_openPath != path)
            {
                _open?.Dispose();
                _open = null;
                _openPath = path;
                _open = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            if (offset >= _open.Length)
                return;
            _open.Position = offset;
            int read, done = 0;
            while (done < into.Length && (read = _open.Read(into.Slice(done))) > 0)
                done += read;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _open?.Dispose();
            _open = null;
            _openPath = null;
        }
    }

    void CloseOpenFile()
    {
        _open?.Dispose();
        _open = null;
        _openPath = null;
    }

    // ------------------------------------------------------------------ the volume made from the folder

    uint _next;

    /// <summary>A chain of <paramref name="count"/> free clusters, one after the other (0 when the disk is full).</summary>
    uint Allocate(uint count)
    {
        if (count == 0 || _next + count > _fat.Length)
            return 0;
        uint first = _next;
        for (uint i = 0; i < count; i++)
            _fat[first + i] = i + 1 < count ? first + i + 1 : EndOfChain;
        _next += count;
        return first;
    }

    /// <summary>A folder of the PC and all it holds: its entries in clusters of their own (returns its first cluster).</summary>
    uint AllocateFolder(string path, uint parent, bool isRoot, string label = null)
    {
        List<(string Name, bool Folder, string Path, long Size, DateTime Time)> items = [];
        try
        {
            foreach (string d in Directory.EnumerateDirectories(path))
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0)
                    items.Add((Path.GetFileName(d), true, d, 0, Directory.GetLastWriteTime(d)));
            foreach (string f in Directory.EnumerateFiles(path))
            {
                FileInfo info = new(f);
                if (info.Length >= 0xFFFFFFFFL)
                {
                    LeftOut++;
                    continue;
                }
                items.Add((info.Name, false, f, info.Length, info.LastWriteTime));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        items.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        // the entries: label or "." and "..", then each item (its long name before its short one)
        List<byte[]> entries = [];
        if (isRoot)
            entries.Add(ShortEntry(Encoding.ASCII.GetBytes(label ?? "NO NAME    "), 0x08, 0, 0, DateTime.Now));
        else
        {
            entries.Add(ShortEntry(Encoding.ASCII.GetBytes(".          "), 0x10, 0, 0, Directory.GetLastWriteTime(path)));
            entries.Add(ShortEntry(Encoding.ASCII.GetBytes("..         "), 0x10, parent, 0, Directory.GetLastWriteTime(path)));
        }
        HashSet<string> shortNames = [];
        List<(int Index, string Name, bool Folder, string Path, long Size)> children = [];
        foreach ((string name, bool folder, string full, long size, DateTime time) in items)
        {
            byte[] shortName = ShortName(name, shortNames, out bool needsLong);
            if (needsLong)
                entries.AddRange(LongEntries(name, shortName));
            children.Add((entries.Count, name, folder, full, size));
            entries.Add(ShortEntry(shortName, (byte)(folder ? 0x10 : 0x20), 0, folder ? 0 : (uint)size, time));
        }
        uint perCluster = _clusterSize / 32;
        uint count = Math.Max(1, ((uint)entries.Count + 1 + perCluster - 1) / perCluster);
        uint first = Allocate(count);
        if (first == 0)
            return 0;
        string rel = Relative(path);
        if (!isRoot)
            _known[rel] = new Known(true, first, 0);
        if (!isRoot)
            BinaryPrimitives.WriteUInt16LittleEndian(entries[0].AsSpan(26), (ushort)first);
        if (!isRoot)
            BinaryPrimitives.WriteUInt16LittleEndian(entries[0].AsSpan(20), (ushort)(first >> 16));
        // the children: their clusters (a folder holds its own entries, a file its bytes, read from the file)
        foreach ((int index, string name, bool folder, string full, long size) in children)
        {
            uint c;
            if (folder)
                c = AllocateFolder(full, isRoot ? 0 : first, false);
            else
            {
                uint n = (uint)((size + _clusterSize - 1) / _clusterSize);
                c = n == 0 ? 0 : Allocate(n);
                if (n > 0 && c == 0)
                {
                    LeftOut++;
                    entries[index][0] = 0xE5;                    // no room: the entry is left as deleted
                    MarkLongDeleted(entries, index);
                    continue;
                }
                for (uint i = 0; i < n; i++)
                    _fromFile[c + i] = (full, (long)i * _clusterSize);
                _known[Relative(full)] = new Known(false, c, (uint)size);
            }
            if (folder && c == 0)
            {
                LeftOut++;
                entries[index][0] = 0xE5;
                MarkLongDeleted(entries, index);
                continue;
            }
            BinaryPrimitives.WriteUInt16LittleEndian(entries[index].AsSpan(26), (ushort)c);
            BinaryPrimitives.WriteUInt16LittleEndian(entries[index].AsSpan(20), (ushort)(c >> 16));
        }
        // the entries written in the clusters of the folder
        for (uint i = 0; i < count; i++)
        {
            byte[] data = new byte[_clusterSize];
            for (int e = 0; e < perCluster; e++)
            {
                int k = (int)(i * perCluster) + e;
                if (k < entries.Count)
                    entries[k].CopyTo(data, e * 32);
            }
            _written[first + i] = data;
        }
        return first;
    }

    static void MarkLongDeleted(List<byte[]> entries, int index)
    {
        for (int i = index - 1; i >= 0 && entries[i][11] == 0x0F; i--)
            entries[i][0] = 0xE5;
    }

    /// <summary>MBR, boot sector of the partition and its copy, FSInfo (returns the boot sector).</summary>
    byte[] MakeSystemSectors(string label, uint rootCluster)
    {
        (uint _, uint heads, uint spt) = CpcMachine.XMassGeometry(Length);
        byte[] mbr = new byte[SectorSize];
        int e = 446;
        Chs(mbr, e + 1, PartitionStart, heads, spt);
        mbr[e + 4] = 0x0C;                                   // FAT32 LBA
        Chs(mbr, e + 5, _total - 1, heads, spt);
        BinaryPrimitives.WriteUInt32LittleEndian(mbr.AsSpan(e + 8), PartitionStart);
        BinaryPrimitives.WriteUInt32LittleEndian(mbr.AsSpan(e + 12), _partSectors);
        mbr[510] = 0x55;
        mbr[511] = 0xAA;
        _system[0] = mbr;

        byte[] boot = new byte[SectorSize];
        boot[0] = 0xEB;
        boot[1] = 0x58;
        boot[2] = 0x90;
        Encoding.ASCII.GetBytes("MSWIN4.1").CopyTo(boot, 3);
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(11), SectorSize);
        boot[13] = _sectorsPerCluster;
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(14), Reserved);
        boot[16] = Fats;
        boot[21] = 0xF8;
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(24), (ushort)spt);
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(26), (ushort)heads);
        BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(28), PartitionStart);
        BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(32), _partSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(36), _fatSize);
        BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(44), rootCluster);
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(48), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(50), 6);
        boot[64] = 0x80;
        boot[66] = 0x29;
        BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(67), (uint)_root.GetHashCode());
        Encoding.ASCII.GetBytes(Label11(label)).CopyTo(boot, 71);
        Encoding.ASCII.GetBytes("FAT32   ").CopyTo(boot, 82);
        boot[510] = 0x55;
        boot[511] = 0xAA;
        _system[PartitionStart] = boot;
        _system[PartitionStart + 6] = (byte[])boot.Clone();

        byte[] info = new byte[SectorSize];
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(0), 0x41615252);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(484), 0x61417272);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(488), (uint)(_fat.Length - _next));
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(492), _next);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(508), 0xAA550000);
        _system[PartitionStart + 1] = info;
        _system[PartitionStart + 7] = (byte[])info.Clone();
        byte[] end = new byte[SectorSize];
        end[510] = 0x55;
        end[511] = 0xAA;
        _system[PartitionStart + 2] = end;
        _system[PartitionStart + 8] = (byte[])end.Clone();
        return (byte[])boot.Clone();
    }

    // ------------------------------------------------------------------ names

    const string ShortChars = "!#$%&'()-@^_`{}~";

    /// <summary>The short name (8.3, 11 bytes) of <paramref name="name"/>, unique in its folder; a long name is
    /// needed when the short one is not the name itself.</summary>
    static byte[] ShortName(string name, HashSet<string> taken, out bool needsLong)
    {
        string upper = name.ToUpperInvariant();
        int dot = upper.LastIndexOf('.');
        string basePart = dot > 0 ? upper[..dot] : upper;
        string ext = dot > 0 ? upper[(dot + 1)..] : "";
        bool lossy = false;
        string Clean(string s, int max)
        {
            StringBuilder b = new();
            foreach (char c in s)
            {
                if (c == ' ' || c == '.')
                {
                    lossy = true;
                    continue;
                }
                bool ok = (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || ShortChars.IndexOf(c) >= 0;
                if (!ok)
                    lossy = true;
                b.Append(ok ? c : '_');
            }
            if (b.Length > max)
            {
                lossy = true;
                b.Length = max;
            }
            return b.ToString();
        }
        string b8 = Clean(basePart, 8), e3 = Clean(ext, 3);
        if (b8.Length == 0)
        {
            b8 = "_";
            lossy = true;
        }
        string candidate = b8.PadRight(8) + e3.PadRight(3);
        needsLong = lossy || name != (e3.Length > 0 ? b8 + "." + e3 : b8);
        if (lossy || taken.Contains(candidate))
        {
            // a tail ~N, as the systems do
            for (int n = 1; n < 1000000; n++)
            {
                string tail = "~" + n;
                string b = b8.Length + tail.Length > 8 ? b8[..(8 - tail.Length)] : b8;
                candidate = (b + tail).PadRight(8) + e3.PadRight(3);
                if (!taken.Contains(candidate))
                    break;
            }
            needsLong = true;
        }
        taken.Add(candidate);
        byte[] bytes = Encoding.ASCII.GetBytes(candidate);
        if (bytes[0] == 0xE5)
            bytes[0] = 0x05;
        return bytes;
    }

    static byte ShortChecksum(byte[] shortName)
    {
        byte sum = 0;
        for (int i = 0; i < 11; i++)
            sum = (byte)(((sum & 1) << 7) + (sum >> 1) + shortName[i]);
        return sum;
    }

    /// <summary>The long name entries, as they come before the short one (last part first).</summary>
    static List<byte[]> LongEntries(string name, byte[] shortName)
    {
        byte sum = ShortChecksum(shortName);
        int parts = (name.Length + 12) / 13;
        List<byte[]> list = [];
        int[] offsets = [1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30];
        for (int p = parts; p >= 1; p--)
        {
            byte[] e = new byte[32];
            e[0] = (byte)(p | (p == parts ? 0x40 : 0));
            e[11] = 0x0F;
            e[13] = sum;
            for (int i = 0; i < 13; i++)
            {
                int k = (p - 1) * 13 + i;
                ushort c = k < name.Length ? name[k] : k == name.Length ? (ushort)0 : (ushort)0xFFFF;
                BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(offsets[i]), c);
            }
            list.Add(e);
        }
        return list;
    }

    static byte[] ShortEntry(byte[] name11, byte attr, uint cluster, uint size, DateTime time)
    {
        byte[] e = new byte[32];
        name11.AsSpan(0, 11).CopyTo(e);
        e[11] = attr;
        (ushort date, ushort t) = DosTime(time);
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(14), t);
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(16), date);
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(18), date);
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(20), (ushort)(cluster >> 16));
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(22), t);
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(24), date);
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(26), (ushort)cluster);
        BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(28), size);
        return e;
    }

    static (ushort Date, ushort Time) DosTime(DateTime t)
    {
        if (t.Year < 1980)
            t = new DateTime(1980, 1, 1);
        if (t.Year > 2107)
            t = new DateTime(2107, 12, 31);
        return ((ushort)((t.Year - 1980) << 9 | t.Month << 5 | t.Day), (ushort)(t.Hour << 11 | t.Minute << 5 | t.Second / 2));
    }

    static DateTime FromDos(ushort date, ushort time)
    {
        try
        {
            return new DateTime(1980 + (date >> 9), Math.Max(1, date >> 5 & 15), Math.Max(1, date & 31), time >> 11, time >> 5 & 63, (time & 31) * 2);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }

    static string Label11(string label)
    {
        StringBuilder s = new();
        foreach (char c in (label ?? "").ToUpperInvariant())
            if (c >= ' ' && c < 127 && "\"*+,./:;<=>?[\\]|".IndexOf(c) < 0 && s.Length < 11)
                s.Append(c);
        return s.ToString().PadRight(11);
    }

    static void Chs(byte[] b, int at, long lba, uint heads, uint spt)
    {
        long c = lba / (heads * spt), h = lba / spt % heads, s = lba % spt + 1;
        if (c > 1023)
        {
            c = 1023;
            h = 254;
            s = 63;
        }
        b[at] = (byte)h;
        b[at + 1] = (byte)(s | (c >> 2 & 0xC0));
        b[at + 2] = (byte)c;
    }

    string Relative(string path) => Path.GetRelativePath(_root, path).Replace('\\', '/');

    // ------------------------------------------------------------------ writing back into the folder

    /// <summary>
    /// What the CPC wrote, into the folder of the PC: the volume is read again (folders, long names), the files new or
    /// changed are written, those gone are deleted. Returns the number of files and folders changed (-1: stopped,
    /// the volume is not the one made at the start, as after a format with other values, or it cannot be read).
    /// </summary>
    public int WriteBack()
    {
        if (!Modified)
            return 0;
        _systemDirty = false;
        if (!SameBoot())
        {
            _dirty.Clear();
            Log?.Invoke("Symbiface II: the disk was formatted again with other values, its files are no longer written into the folder.");
            return -1;
        }
        Dictionary<string, (Entry Entry, List<uint> Chain)> now = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            uint rootCluster = BinaryPrimitives.ReadUInt32LittleEndian(_system[PartitionStart].AsSpan(44));
            ReadFolder(rootCluster, "", now, 0);
        }
        catch (InvalidDataException ex)
        {
            Log?.Invoke("Symbiface II: " + ex.Message);
            return -1;
        }
        HashSet<uint> dirty = [.. _dirty];
        _dirty.Clear();
        int changes = 0;
        // 1. the content of the files new or changed, read before anything is deleted or written (their clusters may
        //    still be read from files that are about to change)
        List<(string Rel, byte[] Data, DateTime Time, List<uint> Chain)> toWrite = [];
        foreach ((string rel, (Entry e, List<uint> chain)) in now)
        {
            if (e.Folder)
                continue;
            bool same = _known.TryGetValue(rel, out Known k) && !k.Folder && k.FirstCluster == e.FirstCluster && k.Size == e.Size
                && !chain.Any(dirty.Contains) && File.Exists(Full(rel));
            if (same)
                continue;
            byte[] data = new byte[e.Size];
            byte[] cluster = new byte[_clusterSize];
            for (int i = 0; i < chain.Count && (long)i * _clusterSize < e.Size; i++)
            {
                ReadCluster(chain[i], cluster);
                int n = (int)Math.Min(_clusterSize, e.Size - (long)i * _clusterSize);
                cluster.AsSpan(0, n).CopyTo(data.AsSpan((int)((long)i * _clusterSize)));
            }
            toWrite.Add((rel, data, e.Time, chain));
        }
        CloseOpenFile();
        // 2. what is gone: files, then folders (the deepest first)
        foreach ((string rel, Known k) in _known.OrderByDescending(p => p.Key.Length))
        {
            if (now.TryGetValue(rel, out (Entry Entry, List<uint> Chain) n) && n.Entry.Folder == k.Folder)
                continue;
            string full = Full(rel);
            try
            {
                if (k.Folder && Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any())
                    Directory.Delete(full);
                else if (!k.Folder && File.Exists(full))
                    File.Delete(full);
                changes++;
                Log?.Invoke("Symbiface II: - " + rel);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log?.Invoke($"Symbiface II: {rel}: {ex.Message}");
            }
        }
        // 3. the new folders, then the files
        foreach ((string rel, (Entry e, List<uint> _)) in now.Where(p => p.Value.Entry.Folder).OrderBy(p => p.Key.Length))
        {
            if (Directory.Exists(Full(rel)))
                continue;
            try
            {
                Directory.CreateDirectory(Full(rel));
                changes++;
                Log?.Invoke("Symbiface II: + " + rel + "/");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log?.Invoke($"Symbiface II: {rel}: {ex.Message}");
            }
        }
        foreach ((string rel, byte[] data, DateTime time, List<uint> chain) in toWrite)
        {
            string full = Full(rel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                string temp = full + ".sf2tmp";
                File.WriteAllBytes(temp, data);
                File.Move(temp, full, overwrite: true);
                if (time != DateTime.MinValue)
                    File.SetLastWriteTime(full, time);
                // its clusters are read from the file again: the memory they took is given back
                for (int i = 0; i < chain.Count; i++)
                {
                    if ((long)i * _clusterSize >= data.Length)
                        break;
                    _written.Remove(chain[i]);
                    _fromFile[chain[i]] = (full, (long)i * _clusterSize);
                }
                changes++;
                Log?.Invoke("Symbiface II: * " + rel);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log?.Invoke($"Symbiface II: {rel}: {ex.Message}");
            }
        }
        _known = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        foreach ((string rel, (Entry e, List<uint> _)) in now)
            _known[rel] = new Known(e.Folder, e.FirstCluster, e.Size);
        return changes;
    }

    string Full(string rel) => Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The boot sector says what the volume made at the start says (no format with other values).</summary>
    bool SameBoot()
    {
        if (!_system.TryGetValue(PartitionStart, out byte[] boot))
            return false;
        return boot.AsSpan(11, 6).SequenceEqual(_bootCopy.AsSpan(11, 6)) && boot.AsSpan(32, 8).SequenceEqual(_bootCopy.AsSpan(32, 8));
    }

    void ReadCluster(uint cluster, byte[] into)
    {
        for (int s = 0; s < _sectorsPerCluster; s++)
            ReadSector(_dataStart + (cluster - 2) * _sectorsPerCluster + (uint)s, into.AsSpan(s * SectorSize, SectorSize));
    }

    List<uint> Chain(uint first)
    {
        List<uint> chain = [];
        HashSet<uint> seen = [];
        for (uint c = first; c >= 2 && c < _fat.Length; c = _fat[c])
        {
            if (!seen.Add(c))
                throw new InvalidDataException($"cluster {c} twice in one chain");
            chain.Add(c);
            if (_fat[c] >= 0x0FFFFFF8 || _fat[c] < 2)
                break;
        }
        return chain;
    }

    /// <summary>The entries of a folder and of all those it holds, by path from the root.</summary>
    void ReadFolder(uint first, string prefix, Dictionary<string, (Entry, List<uint>)> into, int depth)
    {
        if (depth > 32)
            throw new InvalidDataException("folders too deep");
        byte[] cluster = new byte[_clusterSize];
        StringBuilder longName = new();
        byte longSum = 0;
        bool hasLong = false;
        foreach (uint c in Chain(first))
        {
            ReadCluster(c, cluster);
            for (int at = 0; at < cluster.Length; at += 32)
            {
                byte b0 = cluster[at];
                if (b0 == 0)
                    return;
                byte attr = cluster[at + 11];
                if (b0 == 0xE5)
                {
                    hasLong = false;
                    continue;
                }
                if (attr == 0x0F)
                {
                    // a part of a long name: the last part comes first
                    if ((b0 & 0x40) != 0)
                    {
                        longName.Clear();
                        hasLong = true;
                        longSum = cluster[at + 13];
                    }
                    StringBuilder part = new();
                    foreach (int o in new[] { 1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30 })
                    {
                        ushort ch = BinaryPrimitives.ReadUInt16LittleEndian(cluster.AsSpan(at + o));
                        if (ch == 0 || ch == 0xFFFF)
                            break;
                        part.Append((char)ch);
                    }
                    longName.Insert(0, part.ToString());
                    continue;
                }
                if ((attr & 0x08) != 0)
                {
                    hasLong = false;
                    continue;                                         // volume label
                }
                byte[] shortName = cluster.AsSpan(at, 11).ToArray();
                if (shortName[0] == 0x05)
                    shortName[0] = 0xE5;
                string name;
                if (hasLong && longSum == ShortChecksum(cluster.AsSpan(at, 11).ToArray()) && longName.Length > 0)
                    name = longName.ToString();
                else
                    name = ShortToString(shortName, cluster[at + 12]);
                hasLong = false;
                if (name is "." or ".." || name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/') || name.Contains('\\'))
                    continue;
                uint start = (uint)BinaryPrimitives.ReadUInt16LittleEndian(cluster.AsSpan(at + 20)) << 16 | BinaryPrimitives.ReadUInt16LittleEndian(cluster.AsSpan(at + 26));
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(cluster.AsSpan(at + 28));
                DateTime time = FromDos(BinaryPrimitives.ReadUInt16LittleEndian(cluster.AsSpan(at + 24)), BinaryPrimitives.ReadUInt16LittleEndian(cluster.AsSpan(at + 22)));
                bool folder = (attr & 0x10) != 0;
                string rel = prefix.Length == 0 ? name : prefix + "/" + name;
                List<uint> chain = start >= 2 ? Chain(start) : [];
                into[rel] = (new Entry(name, folder, start, folder ? 0 : size, time), chain);
                if (folder && start >= 2)
                    ReadFolder(start, rel, into, depth + 1);
            }
        }
    }

    /// <summary>"NAME.EXT" from a short name (lower case where Windows marks it so: byte 12, bits 3 and 4).</summary>
    static string ShortToString(byte[] s, byte caseFlags)
    {
        string b = Encoding.Latin1.GetString(s, 0, 8).TrimEnd(), e = Encoding.Latin1.GetString(s, 8, 3).TrimEnd();
        if ((caseFlags & 0x08) != 0)
            b = b.ToLowerInvariant();
        if ((caseFlags & 0x10) != 0)
            e = e.ToLowerInvariant();
        return e.Length > 0 ? b + "." + e : b;
    }

    public void Dispose()
    {
        try
        {
            WriteBack();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
        }
        CloseOpenFile();
    }
}
