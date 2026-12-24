// CapriceForever.Core - New formatted disk images (Disquettes > Création d'une disquette), from the table of
// formats of Caprice Forever (Common/disk_format.h) used by Native_DiskFormat.c:
// - Data: "178K Data Format", 40 tracks, 1 side, 9 sectors of 512 bytes (N = 2), IDs &C1 to &C9 interleaved
//   (C1 C6 C2 C7 C3 C8 C4 C9 C5), GAP#3 &52, filled with &E5: the whole disk for the files (178 KB);
// - System (Vendor): "169K Vendor Format", the same with the IDs &41 to &49 (41 46 42 47 43 48 44 49 45): AMSDOS
//   keeps the first 2 tracks for CP/M (169 KB for the files);
// - ROMDOS D10 (DISK_FORMAT_ROMDOS_D10 of the original, read by ROMDOS and ParaDOS): 80 tracks, 2 sides, 10 sectors
//   of 512 bytes, IDs &11 to &1A interleaved (11 16 12 17 13 18 14 19 15 1A), GAP#3 &26 (796 KB for the files).
// The image is a standard DSK ("MV - CPCEMU Disk-File"), as written by the original.
using System;
using System.Text;

namespace CapriceForever.Core.Disk;

public static class BlankDisk
{
    const int SizeCode = 2, SectorSize = 128 << SizeCode;
    const byte Filler = 0xE5;
    static readonly byte[] DataIds = [0xC1, 0xC6, 0xC2, 0xC7, 0xC3, 0xC8, 0xC4, 0xC9, 0xC5];
    static readonly byte[] SystemIds = [0x41, 0x46, 0x42, 0x47, 0x43, 0x48, 0x44, 0x49, 0x45];
    static readonly byte[] RomdosD10Ids = [0x11, 0x16, 0x12, 0x17, 0x13, 0x18, 0x14, 0x19, 0x15, 0x1A];

    /// <summary>DSK image of a new disk, formatted (all the sectors filled with &amp;E5, empty catalogue).</summary>
    public static byte[] Create(BlankDiskFormat format)
    {
        bool d10 = format == BlankDiskFormat.RomdosD10;
        byte[] ids = d10 ? RomdosD10Ids : format == BlankDiskFormat.System ? SystemIds : DataIds;
        int tracks = d10 ? 80 : 40, sides = d10 ? 2 : 1, sectors = ids.Length;
        byte gap3 = d10 ? (byte)0x26 : (byte)0x52;
        int trackSize = 0x100 + sectors * SectorSize;                 // track header + data
        byte[] image = new byte[0x100 + tracks * sides * trackSize];
        // disk header
        Encoding.ASCII.GetBytes("MV - CPCEMU Disk-File\r\nDisk-Info\r\n").CopyTo(image, 0);
        Encoding.ASCII.GetBytes("Caprice .NET").CopyTo(image, 0x22);  // creator (14 bytes)
        image[0x30] = (byte)tracks;
        image[0x31] = (byte)sides;
        image[0x32] = (byte)trackSize;
        image[0x33] = (byte)(trackSize >> 8);
        for (int t = 0; t < tracks; t++)
            for (int h = 0; h < sides; h++)
            {
                int p = 0x100 + (t * sides + h) * trackSize;           // the sides of a track one after the other
                Encoding.ASCII.GetBytes("Track-Info\r\n").CopyTo(image, p);
                image[p + 0x10] = (byte)t;                            // track
                image[p + 0x11] = (byte)h;                            // side
                image[p + 0x14] = SizeCode;
                image[p + 0x15] = (byte)sectors;
                image[p + 0x16] = gap3;
                image[p + 0x17] = Filler;
                for (int s = 0; s < sectors; s++)
                {
                    int info = p + 0x18 + s * 8;
                    image[info] = (byte)t;                            // C
                    image[info + 1] = (byte)h;                        // H
                    image[info + 2] = ids[s];                         // R
                    image[info + 3] = SizeCode;                       // N
                }
                image.AsSpan(p + 0x100, sectors * SectorSize).Fill(Filler);
            }
        return image;
    }
}
