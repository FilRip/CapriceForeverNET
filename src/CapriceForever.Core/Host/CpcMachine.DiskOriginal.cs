// CapriceForever.Core - The disks as they were inserted or saved: their tracks (sectors: ID and data) kept when the
// disk is inserted and each time it is saved. A disk is modified while one of its sectors differs from them (an ID,
// a byte, a sector more or less): a byte changed then put back to its value is no longer a change, the "*" of the
// status bar goes away. Outils > Disquette shows the bytes that differ in the "modified" colour (ReadDiskSectorOriginal).
using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>The tracks of a disk: key track * 2 + side -> its sectors (ID C, H, R, N and data).</summary>
    sealed class DiskOriginal
    {
        public int Tracks, Sides;
        public readonly Dictionary<int, (byte[] Chrn, byte[] Data)[]> Track = [];
    }

    readonly DiskOriginal[] _diskOriginal = new DiskOriginal[2];
    DiskOriginal _diskCarry;                          // the original of a disk inserted again (swap, USIfAC)

    DiskOriginal TakeDiskOriginal(DiskDrive d)
    {
        tDrive* drive = GetDrive(d);
        if (drive->dataP == null)
            return null;
        DiskOriginal o = new() { Tracks = (int)drive->tracks, Sides = drive->sides != 0 ? 2 : 1 };
        for (int t = 0; t < o.Tracks && t < Native.DSK_TRACKMAX; t++)
        {
            for (int s = 0; s < o.Sides; s++)
            {
                tTrack* track = GetTrack(drive, t, s);
                int n = (int)Math.Min(track->sectors, (uint)Native.DSK_SECTORMAX);
                (byte[], byte[])[] sectors = new (byte[], byte[])[n];
                for (int i = 0; i < n; i++)
                {
                    tSector* sector = &track->sector_0 + i;
                    byte[] data = sector->data == null ? [] : new ReadOnlySpan<byte>(sector->data, (int)sector->data_size).ToArray();
                    sectors[i] = ([sector->CHRN[0], sector->CHRN[1], sector->CHRN[2], sector->CHRN[3]], data);
                }
                o.Track[t * 2 + s] = sectors;
            }
        }
        return o;
    }

    /// <summary>The disk as it is now becomes the one it is compared with (inserted, saved).</summary>
    void KeepDiskOriginal(DiskDrive d) => _diskOriginal[(int)d] = TakeDiskOriginal(d);

    /// <summary>A sector of the disk differs from the disk as inserted or saved.</summary>
    bool DiskDiffers(DiskDrive d)
    {
        DiskOriginal o = _diskOriginal[(int)d];
        tDrive* drive = GetDrive(d);
        if (o == null)
            return true;                  // not known: what the engine says
        if (o.Tracks != (int)drive->tracks || o.Sides != (drive->sides != 0 ? 2 : 1))
            return true;
        for (int t = 0; t < o.Tracks && t < Native.DSK_TRACKMAX; t++)
        {
            for (int s = 0; s < o.Sides; s++)
            {
                tTrack* track = GetTrack(drive, t, s);
                (byte[] Chrn, byte[] Data)[] sectors = o.Track[t * 2 + s];
                if (sectors.Length != (int)Math.Min(track->sectors, (uint)Native.DSK_SECTORMAX))
                    return true;
                for (int i = 0; i < sectors.Length; i++)
                {
                    tSector* sector = &track->sector_0 + i;
                    if (sector->CHRN[0] != sectors[i].Chrn[0] || sector->CHRN[1] != sectors[i].Chrn[1]
                        || sector->CHRN[2] != sectors[i].Chrn[2] || sector->CHRN[3] != sectors[i].Chrn[3])
                        return true;
                    int size = sector->data == null ? 0 : (int)sector->data_size;
                    if (size != sectors[i].Data.Length
                        || (size > 0 && !new ReadOnlySpan<byte>(sector->data, size).SequenceEqual(sectors[i].Data)))
                        return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// The data of a sector as the disk was inserted or saved, to show the bytes changed since: null when not known
    /// (nothing to compare), empty when that sector was not there (another ID, a track formatted again).
    /// </summary>
    public byte[] ReadDiskSectorOriginal(DiskDrive d, int track, int side, int index)
    {
        DiskOriginal o = _diskOriginal[(int)d];
        tSector* sector = GetSector(d, track, side, index);
        if (o == null || sector == null)
            return null;
        if (!o.Track.TryGetValue(track * 2 + side, out (byte[] Chrn, byte[] Data)[] sectors) || index >= sectors.Length)
            return [];
        (byte[] chrn, byte[] data) = sectors[index];
        for (int i = 0; i < 4; i++)
            if (sector->CHRN[i] != chrn[i])
                return [];
        return (byte[])data.Clone();
    }
}
