// CapriceForever.Core - New disk image for the X-Mass: a DOM (disk on module) of 128 or 512 Mo, with the geometry
// of the engine (IDE_DOM_128M_xxx, IDE_DOM_512M_xxx), ready to use: partition table (MBR) with one FAT32 partition,
// as a card formatted on a PC.
using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

public static class XMassImage
{
    public const long Size128 = (long)Native.IDE_DOM_128M_NB_CYLINDERS * Native.IDE_DOM_128M_NB_HEADS * Native.IDE_DOM_128M_NB_SECTORS * 512;
    public const long Size512 = (long)Native.IDE_DOM_512M_NB_CYLINDERS * Native.IDE_DOM_512M_NB_HEADS * Native.IDE_DOM_512M_NB_SECTORS * 512;

    const int PartitionStart = 2048;          // 1 Mo, as the partitions made by the systems of today

    /// <summary>Makes the image (replacing the file): 128 Mo (<paramref name="big"/> false) or 512 Mo, formatted FAT32.</summary>
    public static void Create(string path, bool big, string label = "CPC X-MASS")
    {
        long size = big ? Size512 : Size128;
        uint total = (uint)(size / 512);
        uint partSectors = total - PartitionStart;
        byte sectorsPerCluster = (byte)(big ? 8 : 2);         // clusters of 4 Ko / 1 Ko: more than 65525 clusters (FAT32)
        const ushort reserved = 32;
        const byte fats = 2;
        // FAT size (Microsoft FAT specification)
        uint tmp1 = partSectors - reserved;
        uint tmp2 = (256u * sectorsPerCluster + fats) / 2;
        uint fatSize = (tmp1 + tmp2 - 1) / tmp2;
        uint dataSectors = partSectors - reserved - fats * fatSize;
        uint clusters = dataSectors / sectorsPerCluster;

        string temp = path + ".tmp";
        using (FileStream f = new(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            f.SetLength(size);
            byte[] sector = new byte[512];

            // MBR: one partition, type &0C (FAT32 LBA)
            (uint cyl, uint heads, uint spt) = CpcMachine.XMassGeometry(size);
            byte[] mbr = new byte[512];
            int e = 446;
            mbr[e] = 0x00;
            Chs(mbr, e + 1, PartitionStart, heads, spt);
            mbr[e + 4] = 0x0C;
            Chs(mbr, e + 5, total - 1, heads, spt);
            BinaryPrimitives.WriteUInt32LittleEndian(mbr.AsSpan(e + 8), PartitionStart);
            BinaryPrimitives.WriteUInt32LittleEndian(mbr.AsSpan(e + 12), partSectors);
            mbr[510] = 0x55;
            mbr[511] = 0xAA;
            Write(f, 0, mbr);

            // boot sector of the partition (and its copy in sector 6)
            byte[] boot = new byte[512];
            boot[0] = 0xEB;
            boot[1] = 0x58;
            boot[2] = 0x90;
            Encoding.ASCII.GetBytes("MSWIN4.1").CopyTo(boot, 3);
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(11), 512);
            boot[13] = sectorsPerCluster;
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(14), reserved);
            boot[16] = fats;
            boot[21] = 0xF8;                                     // fixed disk
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(24), (ushort)spt);
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(26), (ushort)heads);
            BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(28), PartitionStart);
            BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(32), partSectors);
            BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(36), fatSize);
            BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(44), 2);    // root folder: cluster 2
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(48), 1);    // FSInfo
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(50), 6);    // backup boot sector
            boot[64] = 0x80;                                     // drive number
            boot[66] = 0x29;
            BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(67), (uint)Environment.TickCount);
            Encoding.ASCII.GetBytes(Label11(label)).CopyTo(boot, 71);
            Encoding.ASCII.GetBytes("FAT32   ").CopyTo(boot, 82);
            boot[510] = 0x55;
            boot[511] = 0xAA;
            long part = PartitionStart;
            Write(f, part, boot);
            Write(f, part + 6, boot);

            // FSInfo (and its copy): free clusters, next free (cluster 2 is the root folder)
            byte[] info = new byte[512];
            BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(0), 0x41615252);
            BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(484), 0x61417272);
            BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(488), clusters - 1);
            BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(492), 3);
            BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(508), 0xAA550000);
            Write(f, part + 1, info);
            Write(f, part + 7, info);
            // sector 2 (and 8): end of the boot area
            byte[] end = new byte[512];
            end[510] = 0x55;
            end[511] = 0xAA;
            Write(f, part + 2, end);
            Write(f, part + 8, end);

            // the two FATs: media, end of chain, root folder (one cluster)
            byte[] fat = new byte[512];
            BinaryPrimitives.WriteUInt32LittleEndian(fat.AsSpan(0), 0x0FFFFFF8);
            BinaryPrimitives.WriteUInt32LittleEndian(fat.AsSpan(4), 0x0FFFFFFF);
            BinaryPrimitives.WriteUInt32LittleEndian(fat.AsSpan(8), 0x0FFFFFFF);
            for (int i = 0; i < fats; i++)
                Write(f, part + reserved + i * fatSize, fat);

            // root folder: the volume label
            byte[] root = new byte[512];
            Encoding.ASCII.GetBytes(Label11(label)).CopyTo(root, 0);
            root[11] = 0x08;
            Write(f, part + reserved + fats * fatSize, root);
        }
        File.Move(temp, path, overwrite: true);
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

    static void Write(FileStream f, long sector, byte[] data)
    {
        f.Position = sector * 512;
        f.Write(data);
    }
}
