// CapriceForever.Core - AMSDOS file system of a disk (Outils > Fichiers): catalogue, free space, map of the
// sectors, reading, writing, copying and deleting files, AMSDOS header.
//
// AMSDOS (CP/M 2.2) on a 3" disk of 40 tracks, 9 sectors of 512 bytes:
// - format DATA: sectors &C1 to &C9, no reserved track; format SYSTEM (Vendor): sectors &41 to &49, 2 tracks
//   reserved for CP/M; the track of the catalogue can also be chosen (other tracks reserved by a program);
// - blocks of 1 KB (2 sectors following in the logical order: track by track, sectors by increasing ID), counted
//   from the first track after the reserved ones; blocks 0 and 1 hold the catalogue: 64 entries of 32 bytes;
// - an entry: user (0 to 15, &E5 = deleted), name (8) and extension (3) in ASCII, bit 7 of the 1st letter of the
//   extension = read only, of the 2nd = hidden (system), extent number, S1, S2, number of records of 128 bytes in
//   this extent (&80 at most), then the numbers of its 16 blocks (one byte each): an extent holds 16 KB;
// - most files start with a header of 128 bytes (binary, BASIC): name, type, load address, length, entry
//   address and a checksum of its first 67 bytes; the ASCII files have none and end with &1A.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Disk;

public enum AmsdosFormat { Data, System }

/// <summary>Sectors of a disk, by track and ID (side 0).</summary>
public interface ISectorDisk
{
    int Tracks { get; }
    bool WriteProtected { get; }
    byte[] Read(int track, byte id);
    bool Write(int track, byte id, byte[] data);
}

/// <summary>Kind of a sector in the map of the disk.</summary>
public enum SectorUse : byte { Free, Directory, Reserved, File, Missing }

/// <summary>A file of the catalogue (all its extents).</summary>
public sealed class AmsdosFile
{
    public int User { get; init; }
    public string Name { get; init; }           // without spaces
    public string Extension { get; init; }
    public bool ReadOnly { get; init; }
    public bool Hidden { get; init; }
    /// <summary>Size in records of 128 bytes (sum of the extents).</summary>
    public int Records { get; init; }
    public IReadOnlyList<int> Blocks { get; init; }
    internal List<int> Entries { get; init; }

    public string FullName => Extension.Length > 0 ? $"{Name}.{Extension}" : Name;
    /// <summary>Size as AMSDOS shows it (blocks of 1 KB).</summary>
    public int SizeKB => Blocks.Count;
    public string Key => $"{User}:{FullName}";
}

/// <summary>AMSDOS header of a file (first 128 bytes), when its checksum is right.</summary>
public sealed record AmsdosHeader(string Name, byte Type, int Load, int Length, int Entry)
{
    public string TypeName => (Type & 0x0E) switch
    {
        0 => "BASIC",
        2 => Lang.T("CdtViewer.Binary"),
        4 => Lang.T("AmsdosFileSystem.Screen"),
        6 => "ASCII",
        _ => Lang.F("CdtViewer.Type2", Type),
    } + ((Type & 1) != 0 ? Lang.T("AmsdosFileSystem.Protected") : "");

    /// <summary>The header of <paramref name="data"/>, or null (no header: checksum wrong).</summary>
    public static AmsdosHeader Read(byte[] data)
    {
        if (data == null || data.Length < 128) return null;
        int sum = 0;
        for (int i = 0; i < 67; i++) sum += data[i];
        if ((sum & 0xFFFF) != (data[67] | data[68] << 8)) return null;
        if (sum == 0) return null;                       // 128 zeros: not a header
        string name = Encoding.ASCII.GetString(data, 1, 8).TrimEnd() + "." + Encoding.ASCII.GetString(data, 9, 3).TrimEnd();
        int length = data[64] | data[65] << 8 | data[66] << 16;
        return new AmsdosHeader(name.TrimEnd('.'), data[18], data[21] | data[22] << 8, length, data[26] | data[27] << 8);
    }

    /// <summary>A binary header (type 2) for <paramref name="length"/> bytes.</summary>
    public static byte[] CreateBinary(string name, string ext, int length, int load, int entry, int user = 0) =>
        Create(name, ext, 2, length, load, entry, user);

    /// <summary>A header of any type (that of a tape header: 0 BASIC, 1 protected, 2 binary...) for <paramref name="length"/> bytes.</summary>
    public static byte[] Create(string name, string ext, byte type, int length, int load, int entry, int user = 0)
    {
        var h = new byte[128];
        h[0] = (byte)user;
        Encoding.ASCII.GetBytes(name.PadRight(8)[..8]).CopyTo(h, 1);
        Encoding.ASCII.GetBytes(ext.PadRight(3)[..3]).CopyTo(h, 9);
        h[18] = type;
        h[21] = (byte)load; h[22] = (byte)(load >> 8);
        h[23] = 0xFF;                                    // first block
        h[24] = (byte)length; h[25] = (byte)(length >> 8);
        h[26] = (byte)entry; h[27] = (byte)(entry >> 8);
        h[64] = (byte)length; h[65] = (byte)(length >> 8); h[66] = (byte)(length >> 16);
        SetChecksum(h);
        return h;
    }

    /// <summary>Puts another name into a header (then its checksum again).</summary>
    public static void Rename(byte[] data, string name, string ext, int user)
    {
        data[0] = (byte)user;
        Encoding.ASCII.GetBytes(name.PadRight(8)[..8]).CopyTo(data, 1);
        Encoding.ASCII.GetBytes(ext.PadRight(3)[..3]).CopyTo(data, 9);
        SetChecksum(data);
    }

    static void SetChecksum(byte[] h)
    {
        int sum = 0;
        for (int i = 0; i < 67; i++) sum += h[i];
        h[67] = (byte)sum; h[68] = (byte)(sum >> 8);
    }
}

public sealed class AmsdosFileSystem
{
    const int SectorSize = 512, SectorsPerTrack = 9, BlockSize = 1024, DirEntries = 64, DirBlocks = 2;

    readonly ISectorDisk _disk;
    readonly byte[] _directory;                          // 64 entries of 32 bytes

    public AmsdosFormat Format { get; }
    public byte FirstSectorId { get; }
    /// <summary>Track of the catalogue (block 0); the tracks before it are reserved.</summary>
    public int ReservedTracks { get; }
    public int DirectoryTrack => ReservedTracks;
    public int Tracks { get; }
    /// <summary>Number of blocks of the disk (catalogue included).</summary>
    public int BlockCount { get; }
    public IReadOnlyList<AmsdosFile> Files { get; }
    public int FreeBlocks { get; }
    public int FreeKB => FreeBlocks;
    public int FreeEntries { get; }
    public bool WriteProtected => _disk.WriteProtected;

    /// <summary>Use of each sector: [track * 9 + logical sector (ID - first ID)].</summary>
    public SectorUse[] Map { get; }
    /// <summary>File of each sector (index in Files, -1: none), same order as Map.</summary>
    public int[] Owner { get; }

    /// <summary>Format of the disk from the IDs of its first track, null when it is not an AMSDOS one.</summary>
    public static AmsdosFormat? Detect(ISectorDisk disk)
    {
        if (disk.Tracks == 0) return null;
        if (disk.Read(0, 0xC1) != null) return AmsdosFormat.Data;
        if (disk.Read(0, 0x41) != null) return AmsdosFormat.System;
        return null;
    }

    /// <summary>Track of the catalogue of a format: 0 for DATA, 2 for SYSTEM (after the 2 tracks of CP/M).</summary>
    public static int DefaultDirectoryTrack(AmsdosFormat format) => format == AmsdosFormat.Data ? 0 : 2;

    /// <summary>
    /// Reads the catalogue (format: detected when not given; track of the catalogue: that of the format when not
    /// given, the tracks before it are reserved). Null when the format does not fit.
    /// </summary>
    public static AmsdosFileSystem Open(ISectorDisk disk, AmsdosFormat? format = null, int? directoryTrack = null)
    {
        format ??= Detect(disk);
        if (format == null) return null;
        int track = directoryTrack ?? DefaultDirectoryTrack(format.Value);
        if (track < 0 || track >= disk.Tracks) return null;
        var fs = new AmsdosFileSystem(disk, format.Value, track);
        return fs._directory == null ? null : fs;
    }

    AmsdosFileSystem(ISectorDisk disk, AmsdosFormat format, int directoryTrack)
    {
        _disk = disk;
        Format = format;
        FirstSectorId = format == AmsdosFormat.Data ? (byte)0xC1 : (byte)0x41;
        ReservedTracks = directoryTrack;
        Tracks = Math.Min(disk.Tracks, 255);
        BlockCount = Math.Max(0, (Tracks - ReservedTracks) * SectorsPerTrack * SectorSize / BlockSize);
        // catalogue
        var dir = new byte[DirEntries * 32];
        for (int s = 0; s < DirBlocks * 2; s++)
        {
            var (t, id) = Sector(s);
            var data = disk.Read(t, id);
            if (data == null || data.Length < SectorSize) { _directory = null; Files = Array.Empty<AmsdosFile>(); Map = Array.Empty<SectorUse>(); Owner = Array.Empty<int>(); return; }
            Array.Copy(data, 0, dir, s * SectorSize, SectorSize);
        }
        _directory = dir;
        // files: entries grouped by user and name, extents in order
        var groups = new Dictionary<string, List<int>>();
        int freeEntries = 0;
        for (int e = 0; e < DirEntries; e++)
        {
            int u = dir[e * 32];
            if (u > 15) { freeEntries++; continue; }
            string key = u + ":" + EntryName(e);
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<int>();
            list.Add(e);
        }
        FreeEntries = freeEntries;
        var used = new bool[BlockCount];
        for (int b = 0; b < DirBlocks && b < BlockCount; b++) used[b] = true;
        var files = new List<AmsdosFile>();
        foreach (var (key, entries) in groups)
        {
            entries.Sort((a, b) => (dir[a * 32 + 12] + 32 * dir[a * 32 + 14]).CompareTo(dir[b * 32 + 12] + 32 * dir[b * 32 + 14]));
            var blocks = new List<int>();
            int records = 0;
            foreach (int e in entries)
            {
                records += Math.Min((int)dir[e * 32 + 15], 0x80);
                for (int i = 0; i < 16; i++)
                {
                    int b = dir[e * 32 + 16 + i];
                    if (b >= DirBlocks && b < BlockCount) { blocks.Add(b); used[b] = true; }
                }
            }
            int first = entries[0] * 32;
            string name = EntryName(entries[0]);
            int dot = name.IndexOf('.');
            files.Add(new AmsdosFile
            {
                User = dir[first],
                Name = dot < 0 ? name : name[..dot],
                Extension = dot < 0 ? "" : name[(dot + 1)..],
                ReadOnly = (dir[first + 9] & 0x80) != 0,
                Hidden = (dir[first + 10] & 0x80) != 0,
                Records = records,
                Blocks = blocks,
                Entries = entries,
            });
        }
        files.Sort((a, b) => a.User != b.User ? a.User.CompareTo(b.User) : string.CompareOrdinal(a.FullName, b.FullName));
        Files = files;
        FreeBlocks = used.Count(u => !u);

        // map of the sectors
        Map = new SectorUse[Tracks * SectorsPerTrack];
        Owner = Enumerable.Repeat(-1, Map.Length).ToArray();
        for (int t = 0; t < Tracks; t++)
            for (int s = 0; s < SectorsPerTrack; s++)
                Map[t * SectorsPerTrack + s] = disk.Read(t, (byte)(FirstSectorId + s)) == null ? SectorUse.Missing
                    : t < ReservedTracks ? SectorUse.Reserved : SectorUse.Free;
        for (int b = 0; b < DirBlocks; b++) MarkBlock(b, SectorUse.Directory, -1);
        for (int f = 0; f < files.Count; f++)
            foreach (int b in files[f].Blocks) MarkBlock(b, SectorUse.File, f);
    }

    void MarkBlock(int block, SectorUse use, int owner)
    {
        for (int k = 0; k < 2; k++)
        {
            var (t, id) = Sector(block * 2 + k);
            int i = t * SectorsPerTrack + (id - FirstSectorId);
            if (i < 0 || i >= Map.Length || Map[i] == SectorUse.Missing) continue;
            Map[i] = use;
            Owner[i] = owner;
        }
    }

    /// <summary>Track and ID of the logical sector <paramref name="n"/> (from the first track after the reserved ones).</summary>
    (int Track, byte Id) Sector(int n) => (ReservedTracks + n / SectorsPerTrack, (byte)(FirstSectorId + n % SectorsPerTrack));

    string EntryName(int e)
    {
        var sb = new StringBuilder();
        static char Char(byte b) { b &= 0x7F; return b < 32 || b == 127 ? '?' : (char)b; }
        for (int i = 1; i <= 8; i++) sb.Append(Char(_directory[e * 32 + i]));
        string name = sb.ToString().TrimEnd();
        sb.Clear();
        for (int i = 9; i <= 11; i++) sb.Append(Char(_directory[e * 32 + i]));
        string ext = sb.ToString().TrimEnd();
        return ext.Length > 0 ? name + "." + ext : name;
    }

    // ------------------------------------------------------------------ reading
    /// <summary>All the records of the file (multiple of 128 bytes), as on the disk.</summary>
    public byte[] ReadRecords(AmsdosFile file)
    {
        var result = new byte[file.Records * 128];
        int pos = 0;
        foreach (int b in file.Blocks)
        {
            for (int k = 0; k < 2 && pos < result.Length; k++)
            {
                var (t, id) = Sector(b * 2 + k);
                var data = _disk.Read(t, id) ?? new byte[SectorSize];
                int n = Math.Min(SectorSize, result.Length - pos);
                Array.Copy(data, 0, result, pos, Math.Min(n, data.Length));
                pos += n;
            }
        }
        return result;
    }

    /// <summary>
    /// The bytes of the file: with its AMSDOS header (128 bytes) and the length it gives, or without it (the data
    /// only); a file without header (ASCII) ends at its &1A.
    /// </summary>
    public byte[] ReadFile(AmsdosFile file, bool keepHeader)
    {
        var raw = ReadRecords(file);
        var header = AmsdosHeader.Read(raw);
        if (header != null)
        {
            int length = Math.Min(header.Length, raw.Length - 128);
            return keepHeader ? raw[..(128 + length)] : raw[128..(128 + length)];
        }
        // ASCII: up to the &1A of the last record
        int end = raw.Length;
        for (int i = Math.Max(0, raw.Length - 128); i < raw.Length; i++)
            if (raw[i] == 0x1A) { end = i; break; }
        return raw[..end];
    }

    public AmsdosHeader ReadHeader(AmsdosFile file)
    {
        if (file.Records == 0 || file.Blocks.Count == 0) return null;
        var (t, id) = Sector(file.Blocks[0] * 2);
        return AmsdosHeader.Read(_disk.Read(t, id));
    }

    // ------------------------------------------------------------------ writing
    /// <summary>Checks a name for AMSDOS: 1 to 8 characters, extension 0 to 3. Returns the error, or null.</summary>
    public static string CheckName(string name, string ext)
    {
        if (string.IsNullOrEmpty(name)) return Lang.T("AmsdosFileSystem.NameEmpty");
        if (name.Length > 8) return Lang.T("AmsdosFileSystem.NameLongerThan8Characters");
        if (ext != null && ext.Length > 3) return Lang.T("AmsdosFileSystem.ExtensionLongerThan3Characters");
        foreach (char c in name + ext)
            if (c <= ' ' || c > '~' || "<>.,;:=?*[]\"|/\\".IndexOf(c) >= 0)
                return Lang.F("AmsdosFileSystem.CharacterNotAllowedAMSDOSName", c);
        return null;
    }

    public AmsdosFile Find(int user, string name, string ext) =>
        Files.FirstOrDefault(f => f.User == user && f.Name == name && f.Extension == (ext ?? ""));

    /// <summary>Deletes a file (its entries get the user &E5, as ERA does).</summary>
    public void Delete(AmsdosFile file)
    {
        if (_disk.WriteProtected) throw new IOException(Lang.T("AmsdosFileSystem.DiskWriteProtected"));
        foreach (int e in file.Entries) _directory[e * 32] = 0xE5;
        WriteDirectory();
    }

    /// <summary>
    /// Writes a file of <paramref name="data"/> (header included, as it is to be on the disk), in the free blocks
    /// and entries. A file of the same name and user is replaced.
    /// </summary>
    public void Write(int user, string name, string ext, byte[] data, bool readOnly = false, bool hidden = false)
    {
        ext ??= "";
        string error = CheckName(name, ext);
        if (error != null) throw new ArgumentException(error);
        if (_disk.WriteProtected) throw new IOException(Lang.T("AmsdosFileSystem.DiskWriteProtected"));
        // the blocks and entries of the file replaced are free again
        var old = Find(user, name, ext);
        var freeBlocks = new bool[BlockCount];
        for (int b = DirBlocks; b < BlockCount; b++) freeBlocks[b] = true;
        foreach (var f in Files)
            if (f != old) foreach (int b in f.Blocks) freeBlocks[b] = false;
        var freeEntries = new List<int>();
        for (int e = 0; e < DirEntries; e++)
            if (_directory[e * 32] > 15 || (old != null && old.Entries.Contains(e))) freeEntries.Add(e);

        int records = Math.Max(1, (data.Length + 127) / 128);
        int blocks = (records * 128 + BlockSize - 1) / BlockSize;
        int extents = (blocks + 15) / 16;
        var blockList = Enumerable.Range(0, BlockCount).Where(b => freeBlocks[b]).Take(blocks).ToList();
        if (blockList.Count < blocks)
            throw new IOException(Lang.F("AmsdosFileSystem.DiskFullKBNeededLeft", blocks, freeBlocks.Count(x => x)));
        if (freeEntries.Count < extents) throw new IOException(Lang.T("AmsdosFileSystem.CatalogueFull64Entries"));

        // data, block by block (the end of the last record is filled with &1A)
        var padded = new byte[blocks * BlockSize];
        padded.AsSpan().Fill(0x1A);
        data.CopyTo(padded, 0);
        for (int i = 0; i < blockList.Count; i++)
            for (int k = 0; k < 2; k++)
            {
                var (t, id) = Sector(blockList[i] * 2 + k);
                if (!_disk.Write(t, id, padded.AsSpan((i * 2 + k) * SectorSize, SectorSize).ToArray()))
                    throw new IOException(Lang.F("AmsdosFileSystem.SectorTrackNotFound", id, t));
            }
        // entries
        if (old != null) foreach (int e in old.Entries) _directory[e * 32] = 0xE5;
        string n = name.PadRight(8), x = ext.PadRight(3);
        for (int k = 0; k < extents; k++)
        {
            int e = freeEntries[k] * 32;
            Array.Clear(_directory, e, 32);
            _directory[e] = (byte)user;
            for (int i = 0; i < 8; i++) _directory[e + 1 + i] = (byte)n[i];
            for (int i = 0; i < 3; i++) _directory[e + 9 + i] = (byte)x[i];
            if (readOnly) _directory[e + 9] |= 0x80;
            if (hidden) _directory[e + 10] |= 0x80;
            _directory[e + 12] = (byte)(k & 0x1F);
            _directory[e + 14] = (byte)(k >> 5);
            _directory[e + 15] = (byte)Math.Min(0x80, records - k * 0x80);
            for (int i = 0; i < 16 && k * 16 + i < blockList.Count; i++) _directory[e + 16 + i] = (byte)blockList[k * 16 + i];
        }
        WriteDirectory();
    }

    void WriteDirectory()
    {
        for (int s = 0; s < DirBlocks * 2; s++)
        {
            var (t, id) = Sector(s);
            var data = _disk.Read(t, id);
            Array.Copy(_directory, s * SectorSize, data, 0, SectorSize);
            _disk.Write(t, id, data);
        }
    }
}
