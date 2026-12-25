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
// ROMDOS D10 (DISK_FORMAT_ROMDOS_D10 of the original; ParaDOS reads it in place of AMSDOS): 80 tracks, 2 sides,
// 10 sectors of 512 bytes, IDs &11 to &1A, no reserved track; the logical tracks go side 0 then side 1 of each
// track; blocks of 2 KB (4 sectors), 400 blocks: their numbers take 2 bytes in the entries (8 by entry, still
// 16 KB); catalogue of 128 entries (blocks 0 and 1).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Disk;

public sealed class AmsdosFileSystem
{
    const int SectorSize = 512, DirBlocks = 2;

    // geometry of the format
    public int SectorsPerTrack { get; }
    /// <summary>Sides used: the logical tracks are track 0 side 0, track 0 side 1, track 1 side 0...</summary>
    public int Sides { get; }
    public int BlockSize { get; }
    public int DirEntries { get; }
    int SectorsPerBlock => BlockSize / SectorSize;
    /// <summary>The numbers of the blocks take 2 bytes in the entries (more than 256 blocks).</summary>
    bool WideBlocks => BlockCount > 256;
    int BlocksPerEntry => WideBlocks ? 8 : 16;

    readonly ISectorDisk _disk;
    readonly byte[] _directory;                          // 64 or 128 entries of 32 bytes

    public AmsdosFormat Format { get; }
    public byte FirstSectorId { get; }
    /// <summary>Track of the catalogue (block 0); the tracks before it are reserved.</summary>
    public int ReservedTracks { get; }
    public int DirectoryTrack => ReservedTracks;
    /// <summary>Logical tracks (tracks × sides used).</summary>
    public int Tracks { get; }
    /// <summary>Number of blocks of the disk (catalogue included).</summary>
    public int BlockCount { get; }
    public IReadOnlyList<AmsdosFile> Files { get; private set; }
    public int FreeBlocks { get; private set; }
    public int FreeKB => FreeBlocks * BlockSize / 1024;
    public int FreeEntries { get; private set; }
    public bool WriteProtected => _disk.WriteProtected;

    /// <summary>Use of each sector: [logical track * sectors per track + logical sector (ID - first ID)].</summary>
    public SectorUse[] Map { get; private set; }
    /// <summary>File of each sector (index in Files, -1: none), same order as Map.</summary>
    public int[] Owner { get; private set; }

    /// <summary>Format of the disk from the IDs of its first track, null when it is not an AMSDOS one.</summary>
    public static AmsdosFormat? Detect(ISectorDisk disk)
    {
        if (disk.Tracks == 0)
            return null;
        if (disk.Sides >= 2 && disk.Read(0, 0, 0x11) != null && disk.Read(0, 0, 0x1A) != null && disk.Read(0, 1, 0x11) != null)
            return AmsdosFormat.RomdosD10;
        if (disk.Read(0, 0xC1) != null)
            return AmsdosFormat.Data;
        if (disk.Read(0, 0x41) != null)
            return AmsdosFormat.System;
        return null;
    }

    /// <summary>Track of the catalogue of a format: 0 for DATA, 2 for SYSTEM (after the 2 tracks of CP/M).</summary>
    public static int DefaultDirectoryTrack(AmsdosFormat format) => format == AmsdosFormat.System ? 2 : 0;

    /// <summary>
    /// Reads the catalogue (format: detected when not given; track of the catalogue: that of the format when not
    /// given, the tracks before it are reserved). Null when the format does not fit.
    /// </summary>
    public static AmsdosFileSystem Open(ISectorDisk disk, AmsdosFormat? format = null, int? directoryTrack = null)
    {
        format ??= Detect(disk);
        if (format == null)
            return null;
        int track = directoryTrack ?? DefaultDirectoryTrack(format.Value);
        if (track < 0 || track >= disk.Tracks * (format == AmsdosFormat.RomdosD10 ? 2 : 1))
            return null;
        if (format == AmsdosFormat.RomdosD10 && disk.Sides < 2)
            return null;
        AmsdosFileSystem fs = new(disk, format.Value, track);
        return fs._directory == null ? null : fs;
    }

    AmsdosFileSystem(ISectorDisk disk, AmsdosFormat format, int directoryTrack)
    {
        _disk = disk;
        Format = format;
        bool d10 = format == AmsdosFormat.RomdosD10;
        FirstSectorId = d10 ? (byte)0x11 : format == AmsdosFormat.Data ? (byte)0xC1 : (byte)0x41;
        SectorsPerTrack = d10 ? 10 : 9;
        Sides = d10 ? 2 : 1;
        BlockSize = d10 ? 2048 : 1024;
        DirEntries = d10 ? 128 : 64;
        ReservedTracks = directoryTrack;
        Tracks = Math.Min(disk.Tracks, 255) * Sides;
        BlockCount = Math.Max(0, (Tracks - ReservedTracks) * SectorsPerTrack * SectorSize / BlockSize);
        // catalogue
        byte[] dir = new byte[DirEntries * 32];
        for (int s = 0; s < DirEntries * 32 / SectorSize; s++)
        {
            (int t, int side, byte id) = Sector(s);
            byte[] data = disk.Read(t, side, id);
            if (data == null || data.Length < SectorSize)
            {
                _directory = null;
                Files = Array.Empty<AmsdosFile>();
                Map = [];
                Owner = [];
                return;
            }
            Array.Copy(data, 0, dir, s * SectorSize, SectorSize);
        }
        _directory = dir;
        ReadCatalogue();
    }

    /// <summary>
    /// Files, free space and map of the sectors from the catalogue: done again after each change (Write, Delete),
    /// so that a second Write does not take the blocks of the first.
    /// </summary>
    void ReadCatalogue()
    {
        byte[] dir = _directory;
        // files: entries grouped by user and name, extents in order
        Dictionary<string, List<int>> groups = [];
        int freeEntries = 0;
        for (int e = 0; e < DirEntries; e++)
        {
            int u = dir[e * 32];
            if (u > 15)
            {
                freeEntries++;
                continue;
            }
            string key = u + ":" + EntryName(e);
            if (!groups.TryGetValue(key, out List<int> list))
                groups[key] = list = [];
            list.Add(e);
        }
        FreeEntries = freeEntries;
        bool[] used = new bool[BlockCount];
        for (int b = 0; b < DirBlocks && b < BlockCount; b++)
            used[b] = true;
        List<AmsdosFile> files = [];
        foreach ((string key, List<int> entries) in groups)
        {
            entries.Sort((a, b) => (dir[a * 32 + 12] + 32 * dir[a * 32 + 14]).CompareTo(dir[b * 32 + 12] + 32 * dir[b * 32 + 14]));
            List<int> blocks = [];
            int records = 0;
            foreach (int e in entries)
            {
                records += Math.Min((int)dir[e * 32 + 15], 0x80);
                for (int i = 0; i < BlocksPerEntry; i++)
                {
                    int b = EntryBlock(e, i);
                    if (b >= DirBlocks && b < BlockCount)
                    {
                        blocks.Add(b);
                        used[b] = true;
                    }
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
                BlockKB = BlockSize / 1024,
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
                Map[t * SectorsPerTrack + s] = _disk.Read(t / Sides, t % Sides, (byte)(FirstSectorId + s)) == null ? SectorUse.Missing
                    : t < ReservedTracks ? SectorUse.Reserved : SectorUse.Free;
        for (int b = 0; b < DirBlocks; b++)
            MarkBlock(b, SectorUse.Directory, -1);
        for (int f = 0; f < files.Count; f++)
            foreach (int b in files[f].Blocks)
                MarkBlock(b, SectorUse.File, f);
    }

    void MarkBlock(int block, SectorUse use, int owner)
    {
        for (int k = 0; k < SectorsPerBlock; k++)
        {
            int n = block * SectorsPerBlock + k;
            int i = (ReservedTracks + n / SectorsPerTrack) * SectorsPerTrack + n % SectorsPerTrack;
            if (i < 0 || i >= Map.Length || Map[i] == SectorUse.Missing)
                continue;
            Map[i] = use;
            Owner[i] = owner;
        }
    }

    /// <summary>
    /// Track, side and ID of the logical sector <paramref name="n"/> (from the first logical track after the reserved
    /// ones; a logical track is a side of a track).
    /// </summary>
    (int Track, int Side, byte Id) Sector(int n)
    {
        int logical = ReservedTracks + n / SectorsPerTrack;
        return (logical / Sides, logical % Sides, (byte)(FirstSectorId + n % SectorsPerTrack));
    }

    /// <summary>The file whose first sector is this one (track, side, ID), null when none starts there.</summary>
    public AmsdosFile FileStartingAt(int track, int side, byte id)
    {
        foreach (AmsdosFile f in Files)
            if (f.Blocks.Count > 0 && Sector(f.Blocks[0] * SectorsPerBlock) == (track, side, id))
                return f;
        return null;
    }

    /// <summary>The block <paramref name="i"/> of the entry <paramref name="e"/> (1 or 2 bytes).</summary>
    int EntryBlock(int e, int i) => WideBlocks
        ? _directory[e * 32 + 16 + i * 2] | _directory[e * 32 + 17 + i * 2] << 8
        : _directory[e * 32 + 16 + i];

    string EntryName(int e)
    {
        StringBuilder sb = new();
        static char Char(byte b)
        {
            b &= 0x7F;
            return b < 32 || b == 127 ? '?' : (char)b;
        }
        for (int i = 1; i <= 8; i++)
            sb.Append(Char(_directory[e * 32 + i]));
        string name = sb.ToString().TrimEnd();
        sb.Clear();
        for (int i = 9; i <= 11; i++)
            sb.Append(Char(_directory[e * 32 + i]));
        string ext = sb.ToString().TrimEnd();
        return ext.Length > 0 ? name + "." + ext : name;
    }

    // ------------------------------------------------------------------ reading
    /// <summary>All the records of the file (multiple of 128 bytes), as on the disk.</summary>
    public byte[] ReadRecords(AmsdosFile file)
    {
        byte[] result = new byte[file.Records * 128];
        int pos = 0;
        foreach (int b in file.Blocks)
        {
            for (int k = 0; k < SectorsPerBlock && pos < result.Length; k++)
            {
                (int t, int side, byte id) = Sector(b * SectorsPerBlock + k);
                byte[] data = _disk.Read(t, side, id) ?? new byte[SectorSize];
                int n = Math.Min(SectorSize, result.Length - pos);
                Array.Copy(data, 0, result, pos, Math.Min(n, data.Length));
                pos += n;
            }
        }
        return result;
    }

    /// <summary>
    /// The bytes of the file: with its AMSDOS header (128 bytes) and the length it gives, or without it (the data
    /// only); a file without header (ASCII) ends at its &amp;1A.
    /// </summary>
    public byte[] ReadFile(AmsdosFile file, bool keepHeader)
    {
        byte[] raw = ReadRecords(file);
        AmsdosHeader header = AmsdosHeader.Read(raw);
        if (header != null)
        {
            int length = Math.Min(header.Length, raw.Length - 128);
            return keepHeader ? raw[..(128 + length)] : raw[128..(128 + length)];
        }
        // ASCII: up to the &1A of the last record
        int end = raw.Length;
        for (int i = Math.Max(0, raw.Length - 128); i < raw.Length; i++)
            if (raw[i] == 0x1A)
            {
                end = i;
                break;
            }
        return raw[..end];
    }

    public AmsdosHeader ReadHeader(AmsdosFile file)
    {
        if (file.Records == 0 || file.Blocks.Count == 0)
            return null;
        (int t, int side, byte id) = Sector(file.Blocks[0] * SectorsPerBlock);
        return AmsdosHeader.Read(_disk.Read(t, side, id));
    }

    // ------------------------------------------------------------------ writing
    /// <summary>Checks a name for AMSDOS: 1 to 8 characters, extension 0 to 3. Returns the error, or null.</summary>
    public static string CheckName(string name, string ext)
    {
        if (string.IsNullOrEmpty(name))
            return Lang.T("AmsdosFileSystem.NameEmpty");
        if (name.Length > 8)
            return Lang.T("AmsdosFileSystem.NameLongerThan8Characters");
        if (ext != null && ext.Length > 3)
            return Lang.T("AmsdosFileSystem.ExtensionLongerThan3Characters");
        foreach (char c in name + ext)
            if (c <= ' ' || c > '~' || "<>.,;:=?*[]\"|/\\".IndexOf(c) >= 0)
                return Lang.F("AmsdosFileSystem.CharacterNotAllowedAMSDOSName", c);
        return null;
    }

    public AmsdosFile Find(int user, string name, string ext) =>
        Files.FirstOrDefault(f => f.User == user && f.Name == name && f.Extension == (ext ?? ""));

    /// <summary>Deletes a file (its entries get the user &amp;E5, as ERA does).</summary>
    public void Delete(AmsdosFile file)
    {
        if (_disk.WriteProtected)
            throw new IOException(Lang.T("AmsdosFileSystem.DiskWriteProtected"));
        foreach (int e in file.Entries)
            _directory[e * 32] = 0xE5;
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
        if (error != null)
            throw new ArgumentException(error);
        if (_disk.WriteProtected)
            throw new IOException(Lang.T("AmsdosFileSystem.DiskWriteProtected"));
        // the blocks and entries of the file replaced are free again
        AmsdosFile old = Find(user, name, ext);
        bool[] freeBlocks = new bool[BlockCount];
        for (int b = DirBlocks; b < BlockCount; b++)
            freeBlocks[b] = true;
        foreach (AmsdosFile f in Files)
            if (f != old)
                foreach (int b in f.Blocks)
                    freeBlocks[b] = false;
        List<int> freeEntries = [];
        for (int e = 0; e < DirEntries; e++)
            if (_directory[e * 32] > 15 || (old != null && old.Entries.Contains(e)))
                freeEntries.Add(e);

        int records = Math.Max(1, (data.Length + 127) / 128);
        int blocks = (records * 128 + BlockSize - 1) / BlockSize;
        int extents = (blocks + BlocksPerEntry - 1) / BlocksPerEntry;
        List<int> blockList = Enumerable.Range(0, BlockCount).Where(b => freeBlocks[b]).Take(blocks).ToList();
        if (blockList.Count < blocks)
            throw new IOException(Lang.F("AmsdosFileSystem.DiskFullKBNeededLeft", blocks * BlockSize / 1024, freeBlocks.Count(x => x) * BlockSize / 1024));
        if (freeEntries.Count < extents)
            throw new IOException(Lang.F("AmsdosFileSystem.CatalogueFullEntries", DirEntries));

        // data, block by block (the end of the last record is filled with &1A)
        byte[] padded = new byte[blocks * BlockSize];
        padded.AsSpan().Fill(0x1A);
        data.CopyTo(padded, 0);
        for (int i = 0; i < blockList.Count; i++)
            for (int k = 0; k < SectorsPerBlock; k++)
            {
                (int t, int side, byte id) = Sector(blockList[i] * SectorsPerBlock + k);
                if (!_disk.Write(t, side, id, padded.AsSpan((i * SectorsPerBlock + k) * SectorSize, SectorSize).ToArray()))
                    throw new IOException(Lang.F("AmsdosFileSystem.SectorTrackNotFound", id, t));
            }
        // entries
        if (old != null)
            foreach (int e in old.Entries)
                _directory[e * 32] = 0xE5;
        string n = name.PadRight(8), x = ext.PadRight(3);
        for (int k = 0; k < extents; k++)
        {
            int e = freeEntries[k] * 32;
            Array.Clear(_directory, e, 32);
            _directory[e] = (byte)user;
            for (int i = 0; i < 8; i++)
                _directory[e + 1 + i] = (byte)n[i];
            for (int i = 0; i < 3; i++)
                _directory[e + 9 + i] = (byte)x[i];
            if (readOnly)
                _directory[e + 9] |= 0x80;
            if (hidden)
                _directory[e + 10] |= 0x80;
            _directory[e + 12] = (byte)(k & 0x1F);
            _directory[e + 14] = (byte)(k >> 5);
            _directory[e + 15] = (byte)Math.Min(0x80, records - k * 0x80);
            for (int i = 0; i < BlocksPerEntry && k * BlocksPerEntry + i < blockList.Count; i++)
            {
                int b = blockList[k * BlocksPerEntry + i];
                if (WideBlocks)
                {
                    _directory[e + 16 + i * 2] = (byte)b;
                    _directory[e + 17 + i * 2] = (byte)(b >> 8);
                }
                else
                    _directory[e + 16 + i] = (byte)b;
            }
        }
        WriteDirectory();
    }

    void WriteDirectory()
    {
        for (int s = 0; s < DirEntries * 32 / SectorSize; s++)
        {
            (int t, int side, byte id) = Sector(s);
            byte[] data = _disk.Read(t, side, id);
            Array.Copy(_directory, s * SectorSize, data, 0, SectorSize);
            _disk.Write(t, side, id, data);
        }
        ReadCatalogue();
    }
}
