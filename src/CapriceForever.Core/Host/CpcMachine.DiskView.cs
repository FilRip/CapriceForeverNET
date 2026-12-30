// CapriceForever.Core - Content of the disks for Outils > Disquette: geometry, format, the sectors of each
// track (their ID C H R N, ST1 ST2, size) and their bytes, which can be changed (the disk is then modified,
// as if the CPC had written it; it is saved by Enregistrer la disquette, and recorded in an SNR 2 session).
using System;
using System.Collections.Generic;
using System.Linq;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    tTrack* GetTrack(tDrive* drive, int track, int side) => &drive->track_0 + track * Native.DSK_SIDEMAX + side;

    /// <summary>Description of the disk in the drive, null when the drive is empty.</summary>
    public DiskInfo GetDiskInfo(DiskDrive d)
    {
        tDrive* drive = GetDrive(d);
        if (drive->dataP == null || drive->tracks == 0)
            return null;
        bool extended = drive->data_size >= 8 && new ReadOnlySpan<byte>(drive->dataP, 8).SequenceEqual("EXTENDED"u8);
        int sides = drive->sides != 0 ? 2 : 1;
        int tracks = (int)Math.Min(drive->tracks, (uint)Native.DSK_TRACKMAX);
        List<DiskTrackInfo> list = [];
        for (int t = 0; t < tracks; t++)
            for (int s = 0; s < sides; s++)
            {
                tTrack* track = GetTrack(drive, t, s);
                int count = (int)Math.Min(track->sectors, (uint)Native.DSK_SECTORMAX);
                DiskSectorInfo[] sectors = new DiskSectorInfo[count];
                for (int i = 0; i < count; i++)
                {
                    tSector* sector = &track->sector_0 + i;
                    int size = (int)sector->data_size;
                    int copies = size > 0 && sector->size > sector->data_size ? (int)(sector->size / sector->data_size) : 1;
                    sectors[i] = new DiskSectorInfo(i, sector->CHRN[0], sector->CHRN[1], sector->CHRN[2], sector->CHRN[3],
                        sector->flags[0], sector->flags[1], sector->data == null ? 0 : size, (int)sector->declared_size, copies);
                }
                list.Add(new DiskTrackInfo(t, s, sectors));
            }
        return new DiskInfo(_diskNames[(int)d], extended, tracks, sides, GuessFormat(list), drive->write_protected != 0,
            drive->altered != 0, [.. list]);
    }

    /// <summary>Format from the sectors of the first track (AMSDOS Data / System, IBM, or other).</summary>
    static string GuessFormat(List<DiskTrackInfo> tracks)
    {
        DiskSectorInfo[] first = tracks.Count > 0 ? tracks[0].Sectors : [];
        if (first.Length == 0)
            return Lang.T("DiskView.NotFormatted");
        int min = 255;
        foreach (DiskSectorInfo s in first)
            min = Math.Min(min, s.R);
        int sizeCode = first[0].N;
        bool regular = true;
        foreach (DiskTrackInfo t in tracks)
            if (t.Sectors.Length != first.Length || Array.Exists(t.Sectors, s => s.N != sizeCode))
            {
                regular = false;
                break;
            }
        string kind = min switch
        {
            0xC1 => "Data (AMSDOS)",
            0x41 => Lang.T("DiskView.SystemVendorAMSDOS"),
            0x01 => "IBM",
            _ => Lang.F("DiskView.NonStandardFirstSector", min),
        };
        string geometry = Lang.F("DiskView.SectorsBytesPerTrack", first.Length, 128 << Math.Min(sizeCode, (byte)8));
        return regular ? $"{kind}, {geometry}" : Lang.F("DiskView.FirstTrackIrregularTracksProtection", kind, geometry);
    }

    /// <summary>
    /// The bytes of the whole disk (graphics explorer): track after track, side 0 then side 1, the sectors of a track
    /// sorted by ID (R; the first copy of a weak sector). Null when the drive is empty.
    /// </summary>
    public DiskDump ReadWholeDisk(DiskDrive d)
    {
        DiskInfo info = GetDiskInfo(d);
        if (info == null)
            return null;
        List<byte[]> parts = [];
        List<DiskDumpSector> sectors = [];
        int offset = 0;
        foreach (DiskTrackInfo t in info.TrackList)
        {
            DiskSectorInfo[] ordered = [.. t.Sectors];
            Array.Sort(ordered, (x, y) => x.R != y.R ? x.R.CompareTo(y.R) : x.Index.CompareTo(y.Index));
            foreach (DiskSectorInfo s in ordered)
            {
                byte[] data = ReadDiskSector(d, t.Track, t.Side, s.Index);
                if (data == null || data.Length == 0)
                    continue;
                parts.Add(data);
                sectors.Add(new DiskDumpSector(offset, t.Track, t.Side, s.R, data.Length));
                offset += data.Length;
            }
        }
        byte[] all = new byte[offset];
        int pos = 0;
        foreach (byte[] p in parts)
        {
            p.CopyTo(all, pos);
            pos += p.Length;
        }
        return new DiskDump(all, [.. sectors], info.Tracks, info.Sides);
    }

    /// <summary>Data of a sector (first copy for the weak sectors), null when it does not exist.</summary>
    public byte[] ReadDiskSector(DiskDrive d, int track, int side, int index)
    {
        tSector* sector = GetSector(d, track, side, index);
        if (sector == null || sector->data == null)
            return null;
        byte[] data = new byte[sector->data_size];
        new ReadOnlySpan<byte>(sector->data, data.Length).CopyTo(data);
        return data;
    }

    /// <summary>
    /// The bytes of a sector to disassemble or to list (Outils > Disquette): without the AMSDOS header when the sector
    /// starts with one (its checksum is right); the whole file when the sector is the first one of a file of the
    /// catalogue. Null when the sector does not exist.
    /// </summary>
    public SectorContent ReadSectorContent(DiskDrive d, int track, int side, int index)
    {
        byte[] raw = ReadDiskSector(d, track, side, index);
        if (raw == null)
            return null;
        DiskTrackInfo info = GetDiskInfo(d)?.TrackList.FirstOrDefault(x => x.Track == track && x.Side == side);
        byte id = info != null && index < info.Sectors.Length ? info.Sectors[index].R : (byte)0;
        Disk.AmsdosHeader header = raw.Length >= 128 ? Disk.AmsdosHeader.Read(raw) : null;
        if (header == null)
            return new SectorContent(raw, raw, null, null, 1, id);
        Disk.AmsdosFileSystem fs = null;
        try
        {
            fs = OpenFileSystem(d, DetectAmsdosFormat(d));
        }
        catch (Exception)
        {
            // not an AMSDOS disk: the sector alone
        }
        byte[] sector = raw[128..(128 + Math.Min(header.Length, raw.Length - 128))];
        Disk.AmsdosFile file = fs?.FileStartingAt(track, side, id);
        if (file != null)
        {
            byte[] whole = fs.ReadFile(file, false);
            int size = Math.Max(1, raw.Length);
            return new SectorContent(whole, sector, header, file.FullName, (file.Records * 128 + size - 1) / size, id);
        }
        return new SectorContent(sector, sector, header, null, 1, id);
    }

    tSector* GetSector(DiskDrive d, int track, int side, int index)
    {
        tDrive* drive = GetDrive(d);
        if (drive->dataP == null || track < 0 || track >= drive->tracks || track >= Native.DSK_TRACKMAX
            || side < 0 || side >= (drive->sides != 0 ? 2 : 1))
            return null;
        tTrack* t = GetTrack(drive, track, side);
        if (index < 0 || index >= t->sectors || index >= Native.DSK_SECTORMAX)
            return null;
        return &t->sector_0 + index;
    }

    /// <summary>Changes a byte of a sector (the disk becomes modified, as written by the CPC). Recorded in an SNR 2.</summary>
    public bool WriteDiskSectorByte(DiskDrive d, int track, int side, int index, int offset, byte value)
    {
        if (RecDiskByte(d, track, side, index, offset, value))
            return true;
        return Guarded(() => WriteDiskSectorByteCore(d, track, side, index, offset, value));
    }

    /// <summary>Index on the track of the sector of ID R = <paramref name="id"/> (-1: none).</summary>
    public int FindDiskSector(DiskDrive d, int track, int side, byte id)
    {
        tDrive* drive = GetDrive(d);
        if (drive->dataP == null || track < 0 || track >= drive->tracks || track >= Native.DSK_TRACKMAX)
            return -1;
        tTrack* t = GetTrack(drive, track, side);
        for (int i = 0; i < t->sectors && i < Native.DSK_SECTORMAX; i++)
            if ((&t->sector_0)[i].CHRN[2] == id)
                return i;
        return -1;
    }

    /// <summary>Writes the data of a whole sector (the disk becomes modified). Recorded in an SNR 2.</summary>
    public bool WriteDiskSector(DiskDrive d, int track, int side, int index, byte[] data)
    {
        if (RecDiskSector(d, track, side, index, data))
            return true;
        return Guarded(() => WriteDiskSectorCore(d, track, side, index, data));
    }

    bool WriteDiskSectorCore(DiskDrive d, int track, int side, int index, byte[] data)
    {
        tSector* sector = GetSector(d, track, side, index);
        if (sector == null || sector->data == null)
            return false;
        int n = Math.Min(data.Length, (int)sector->data_size);
        data.AsSpan(0, n).CopyTo(new Span<byte>(sector->data, n));
        tDrive* drive = GetDrive(d);
        drive->altered = 1;
        drive->signal_updated++;
        drive->signal_sector_write++;
        return true;
    }

    /// <summary>The AMSDOS file system of the disk (Outils > Fichiers), null when the format is not recognised.</summary>
    public Disk.AmsdosFileSystem OpenFileSystem(DiskDrive d, Disk.AmsdosFormat? format = null, int? directoryTrack = null)
    {
        if (!IsDiskInserted(d))
            return null;
        return Disk.AmsdosFileSystem.Open(new DriveSectors(this, d), format, directoryTrack);
    }

    /// <summary>Format of the disk for AMSDOS (from the IDs of its first track), null when not recognised.</summary>
    public Disk.AmsdosFormat? DetectAmsdosFormat(DiskDrive d) =>
        IsDiskInserted(d) ? Disk.AmsdosFileSystem.Detect(new DriveSectors(this, d)) : null;

    /// <summary>Sectors of a drive, by track and ID, for the file system.</summary>
    sealed class DriveSectors : Disk.ISectorDisk
    {
        readonly CpcMachine _m;
        readonly DiskDrive _d;
        public DriveSectors(CpcMachine m, DiskDrive d)
        {
            _m = m;
            _d = d;
        }
        public int Tracks => _m.GetDrive(_d)->dataP == null ? 0 : (int)_m.GetDrive(_d)->tracks;
        public int Sides => _m.GetDrive(_d)->dataP != null && _m.GetDrive(_d)->sides != 0 ? 2 : 1;
        public bool WriteProtected => _m.IsDiskWriteProtected(_d);
        public byte[] Read(int track, int side, byte id)
        {
            int i = _m.FindDiskSector(_d, track, side, id);
            return i < 0 ? null : _m.ReadDiskSector(_d, track, side, i);
        }
        public bool Write(int track, int side, byte id, byte[] data)
        {
            int i = _m.FindDiskSector(_d, track, side, id);
            return i >= 0 && _m.WriteDiskSector(_d, track, side, i, data);
        }
    }

    bool WriteDiskSectorByteCore(DiskDrive d, int track, int side, int index, int offset, byte value)
    {
        tSector* sector = GetSector(d, track, side, index);
        if (sector == null || sector->data == null || offset < 0 || offset >= sector->data_size)
            return false;
        sector->data[offset] = value;
        tDrive* drive = GetDrive(d);
        drive->altered = 1;
        drive->signal_updated++;
        drive->signal_sector_write++;
        return true;
    }
}

public sealed unsafe partial class CpcMachine
{
    /// <summary>
    /// Search on the whole disk, in the logical order of the data (track by track, side 0 then 1, sectors by
    /// increasing ID R), so that a text spread over two following sectors of a file is found too.
    /// <paramref name="pattern"/>: bytes to find, null = any byte. <paramref name="text"/>: bit 7 ignored (the
    /// view shows it so) and, with <paramref name="ignoreCase"/>, letters in either case.
    /// Starts after (or before, <paramref name="backward"/>; at, with <paramref name="includeFrom"/>) <paramref name="from"/> (null: start or end of the
    /// disk) and goes round the disk. Returns the place of the first byte, or null.
    /// </summary>
    public (DiskPosition Position, bool Wrapped)? FindOnDisk(DiskDrive d, byte?[] pattern, bool text, bool ignoreCase,
        DiskPosition? from, bool backward, bool includeFrom = false)
    {
        tDrive* drive = GetDrive(d);
        if (drive->dataP == null || pattern == null || pattern.Length == 0)
            return null;
        // the data of the disk end to end, with the place of each sector
        List<(DiskPosition Start, int Length)> parts = [];
        List<byte> all = [];
        int sides = drive->sides != 0 ? 2 : 1;
        int tracks = (int)Math.Min(drive->tracks, (uint)Native.DSK_TRACKMAX);
        for (int t = 0; t < tracks; t++)
            for (int s = 0; s < sides; s++)
            {
                tTrack* track = GetTrack(drive, t, s);
                int count = (int)Math.Min(track->sectors, (uint)Native.DSK_SECTORMAX);
                List<int> order = [];
                for (int i = 0; i < count; i++)
                    order.Add(i);
                order.Sort((a, b) => (&track->sector_0)[a].CHRN[2].CompareTo((&track->sector_0)[b].CHRN[2]) is int c && c != 0 ? c : a.CompareTo(b));
                foreach (int i in order)
                {
                    tSector* sector = &track->sector_0 + i;
                    if (sector->data == null || sector->data_size == 0)
                        continue;
                    parts.Add((new DiskPosition(t, s, i, all.Count), (int)sector->data_size));
                    for (int o = 0; o < sector->data_size; o++)
                        all.Add(sector->data[o]);
                }
            }
        int total = all.Count, n = pattern.Length;
        if (total < n)
            return null;

        byte Norm(byte b)
        {
            if (!text)
                return b;
            b &= 0x7F;
            return ignoreCase && b >= 'a' && b <= 'z' ? (byte)(b - 32) : b;
        }
        byte?[] want = new byte?[n];
        for (int i = 0; i < n; i++)
            want[i] = pattern[i] is byte p ? Norm(p) : null;
        bool Match(int at)
        {
            for (int i = 0; i < n; i++)
                if (want[i] is byte w && Norm(all[at + i]) != w)
                    return false;
            return true;
        }
        // global position of the starting point
        int last = total - n;
        int start = backward ? last + 1 : -1;
        if (from is DiskPosition f)
            foreach ((DiskPosition Start, int Length) p in parts)
                if (p.Start.Track == f.Track && p.Start.Side == f.Side && p.Start.Index == f.Index)
                {
                    start = p.Start.Offset + Math.Clamp(f.Offset, 0, p.Length - 1);
                    break;
                }
        int first = includeFrom && from != null ? 0 : 1;
        for (int step = first; step < first + last + 1; step++)
        {
            int at = backward ? start - step : start + step;
            bool wrapped = at < 0 || at > last;
            at = ((at % (last + 1)) + (last + 1)) % (last + 1);
            if (!Match(at))
                continue;
            foreach ((DiskPosition Start, int Length) p in parts)
                if (at >= p.Start.Offset && at < p.Start.Offset + p.Length)
                    return (p.Start with
                    {
                        Offset = at - p.Start.Offset
                    }, wrapped && from != null);
        }
        return null;
    }
}

public sealed unsafe partial class CpcMachine
{
    /// <summary>
    /// Disquettes > Inverser les disquettes: the disk of A goes into B and the one of B into A (an empty drive
    /// stays empty on the other side). The changes not saved, the name and the write protection follow the disk.
    /// </summary>
    public void SwapDisks()
    {
        (byte[] Image, string Name, bool WriteProtected, bool Modified, DiskOriginal Original) a = TakeDisk(DiskDrive.A);
        (byte[] Image, string Name, bool WriteProtected, bool Modified, DiskOriginal Original) b = TakeDisk(DiskDrive.B);
        if (a.Image != null)
            EjectDisk(DiskDrive.A);
        if (b.Image != null)
            EjectDisk(DiskDrive.B);
        PutDisk(DiskDrive.A, b);
        PutDisk(DiskDrive.B, a);
    }

    (byte[] Image, string Name, bool WriteProtected, bool Modified, DiskOriginal Original) TakeDisk(DiskDrive d)
    {
        if (!IsDiskInserted(d))
            return default;
        bool modified = IsDiskModified(d);
        return (GetDiskImage(d, saved: false), GetDiskName(d), IsDiskWriteProtected(d), modified, _diskOriginal[(int)d]);
    }

    void PutDisk(DiskDrive d, (byte[] Image, string Name, bool WriteProtected, bool Modified, DiskOriginal Original) disk)
    {
        if (disk.Image == null)
            return;
        _diskCarry = disk.Original;       // the disk is compared with what it was before the swap
        InsertDisk(d, disk.Image, disk.Name, disk.WriteProtected);
        if (disk.Modified)
            GetDrive(d)->altered = 1;      // still to be saved
    }
}
