// CapriceForever.Core - The disk of a disk game converted to a cartridge (GX4000, "CPR DSK images" of the M4 Board):
// the cartridge has the system, BASIC and a changed AMSDOS in its first pages, then the data area of the AMSDOS disk
// (DATA format), its 1 KB blocks one after the other from the start of a page: blocks 0 and 1 the catalogue, then
// the files (1942: from the page 3). This disk is made again as a DSK image (DATA format, read only for the M4).
using System;

namespace CapriceForever.Core.Disk;

public static class CartridgeDisk
{
    const int Tracks = 40, Sectors = 9, SectorSize = 512, Blocks = Tracks * Sectors * SectorSize / 1024;
    const int PageSize = 16384;

    /// <summary>The DSK image of the disk of a converted cartridge (its 16 KB pages); null when it has none.</summary>
    public static byte[] ToDsk(byte[][] pages)
    {
        int first = FindCatalogue(pages);
        if (first < 0)
            return null;
        byte[] image = BlankDisk.Create(BlankDiskFormat.Data);
        DskImage dsk = new(image);
        byte[] sector = new byte[SectorSize];
        for (int i = 0; i < Tracks * Sectors; i++)
        {
            long offset = (long)i * SectorSize;
            int page = first + (int)(offset / PageSize);
            if (page >= pages.Length)
                break;
            Array.Copy(pages[page], (int)(offset % PageSize), sector, 0, SectorSize);
            dsk.Write(i / Sectors, (byte)(0xC1 + i % Sectors), sector);
        }
        return dsk.Image;
    }

    /// <summary>The first page (after the system one) starting with an AMSDOS catalogue, -1 if none.</summary>
    static int FindCatalogue(byte[][] pages)
    {
        for (int p = 1; p < pages.Length; p++)
            if (IsCatalogue(pages[p]))
                return p;
        return -1;
    }

    /// <summary>
    /// 64 entries of 32 bytes: free (&amp;E5), or a user 0-15 with a name and an extension of letters (bits 7 for
    /// the attributes), a count of records up to &amp;80 and blocks of the disk (2 to 179); at least one file.
    /// </summary>
    static bool IsCatalogue(byte[] page)
    {
        if (page == null || page.Length < 2048)
            return false;
        int files = 0;
        for (int e = 0; e < 64; e++)
        {
            int o = e * 32;
            byte user = page[o];
            if (user == 0xE5)
                continue;
            if (user > 15)
                return false;
            for (int i = 1; i <= 11; i++)
            {
                int c = page[o + i] & 0x7F;
                if (c < 0x20 || c > 0x7E)
                    return false;
            }
            if (page[o + 15] > 0x80)
                return false;
            for (int b = 16; b < 32; b++)
                if (page[o + b] != 0 && (page[o + b] < 2 || page[o + b] >= Blocks))
                    return false;
            files++;
        }
        return files > 0;
    }
}
