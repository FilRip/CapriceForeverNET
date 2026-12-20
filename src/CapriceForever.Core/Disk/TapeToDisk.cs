// CapriceForever.Core - Files of a cassette copied onto a new disk (Cassette > Convertir en disquette).
//
// The CPC firmware writes a file on tape in blocks of up to 2 KB; each block is two records:
// - a header record: sync byte &2C, then one segment of 256 bytes (64 used) and its CRC: name (16), number of the
//   block, last block flag, type (as in the AMSDOS header: 0 BASIC, 1 protected, 2 binary, 6 ASCII...), length of
//   the data of this block, its address, first block flag, logical length, entry address;
// - a data record: sync byte &16, then the data in segments of 256 bytes, each followed by its CRC (CCITT, initial
//   value &FFFF, inverted, high byte first).
// The records are read from the data blocks of a CDT / TZX (&10, &11, &14; a WAV or CSW is first turned into a CDT
// by TapeConverter), the blocks put together into files, and each file written on the disk with an AMSDOS header
// (type, address, length, entry) except the ASCII ones; a protected BASIC program is encrypted as BASIC does on a
// disk (it is not on a tape). Special loaders (turbo, protected) are not standard records:
// they are not found.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Disk;

public static class TapeToDisk
{
    const byte HeaderSync = 0x2C, DataSync = 0x16;

    // ------------------------------------------------------------------ CDT / TZX
    /// <summary>
    /// Data of the data blocks (&amp;10 standard, &amp;11 turbo, &amp;14 pure data) of a CDT / TZX, in their order;
    /// <paramref name="others"/>: number of blocks of recorded sound (&amp;15, &amp;18, &amp;19) which hold data unread.
    /// </summary>
    public static List<byte[]> CdtDataBlocks(byte[] cdt, out int others)
    {
        others = 0;
        List<byte[]> list = [];
        if (cdt == null || cdt.Length < 10 || Encoding.ASCII.GetString(cdt, 0, 7) != "ZXTape!")
            throw new InvalidDataException(Lang.T("TapeToDisk.ThisNotCDTTZXFile"));
        int p = 10;
        int U16(int o) => cdt[o] | cdt[o + 1] << 8;
        int U24(int o) => cdt[o] | cdt[o + 1] << 8 | cdt[o + 2] << 16;
        int U32(int o) => (int)Math.Min(int.MaxValue, (uint)(cdt[o] | cdt[o + 1] << 8 | cdt[o + 2] << 16) | (uint)cdt[o + 3] << 24);
        while (p < cdt.Length)
        {
            int id = cdt[p++];
            int start = -1, length = 0, size;
            try
            {
                switch (id)
                {
                    case 0x10:
                        length = U16(p + 2);
                        start = p + 4;
                        size = 4 + length;
                        break;
                    case 0x11:
                        length = U24(p + 0x0F);
                        start = p + 0x12;
                        size = 0x12 + length;
                        break;
                    case 0x12:
                        size = 4;
                        break;
                    case 0x13:
                        size = 1 + cdt[p] * 2;
                        break;
                    case 0x14:
                        length = U24(p + 7);
                        start = p + 0x0A;
                        size = 0x0A + length;
                        break;
                    case 0x15:
                        size = 8 + U24(p + 5);
                        others++;
                        break;
                    case 0x18:
                    case 0x19:
                        size = 4 + U32(p);
                        others++;
                        break;
                    case 0x20:
                    case 0x23:
                    case 0x24:
                        size = 2;
                        break;
                    case 0x21:
                    case 0x30:
                        size = 1 + cdt[p];
                        break;
                    case 0x22:
                    case 0x25:
                    case 0x27:
                        size = 0;
                        break;
                    case 0x26:
                        size = 2 + U16(p) * 2;
                        break;
                    case 0x28:
                    case 0x32:
                        size = 2 + U16(p);
                        break;
                    case 0x2A:
                        size = 4 + U32(p);
                        break;
                    case 0x2B:
                        size = 5;
                        break;
                    case 0x31:
                        size = 2 + cdt[p + 1];
                        break;
                    case 0x33:
                        size = 1 + cdt[p] * 3;
                        break;
                    case 0x35:
                        size = 0x14 + U32(p + 0x10);
                        break;
                    case 0x5A:
                        size = 9;
                        break;
                    default:
                        size = 4 + U32(p);
                        break;        // TZX: unknown blocks start with their length
                }
            }
            catch (IndexOutOfRangeException)
            {
                break;
            }
            if (start >= 0 && length > 0 && start + length <= cdt.Length)
                list.Add(cdt.AsSpan(start, length).ToArray());
            if (size < 0)
                break;
            p += size;
        }
        return list;
    }

    // ------------------------------------------------------------------ records and files
    static ushort Crc(byte[] d, int offset, int length)
    {
        int crc = 0xFFFF;
        for (int i = 0; i < length; i++)
        {
            crc ^= d[offset + i] << 8;
            for (int b = 0; b < 8; b++)
                crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1;
        }
        return (ushort)(~crc & 0xFFFF);
    }

    /// <summary>The <paramref name="count"/> segments of a record (null when one is missing or its CRC is wrong).</summary>
    static byte[] Segments(byte[] record, int count)
    {
        if (record.Length < 1 + count * 258)
            return null;
        byte[] data = new byte[count * 256];
        for (int s = 0; s < count; s++)
        {
            int o = 1 + s * 258;
            if (Crc(record, o, 256) != (record[o + 256] << 8 | record[o + 257]))
                return null;
            Array.Copy(record, o, data, s * 256, 256);
        }
        return data;
    }

    /// <summary>The files of the records of a tape (the data blocks, in their order).</summary>
    public static List<TapeFile> ReadFiles(IReadOnlyList<byte[]> records)
    {
        List<TapeFile> files = [];
        TapeFile current = null;
        MemoryStream content = null;
        int expected = 0;

        void Finish(string problem)
        {
            if (current == null)
                return;
            if (problem != null)
                current.Problem = problem;
            else
                current.Data = content.ToArray();
            current = null;
            content = null;
        }

        for (int i = 0; i < records.Count; i++)
        {
            byte[] r = records[i];
            if (r.Length == 0 || r[0] != HeaderSync)
                continue;
            byte[] h = Segments(r, 1);
            if (h == null)
                continue;                        // not a header (or unreadable: the next copy is taken)
            string name = TapeName(h);
            int number = h[16], length = h[19] | h[20] << 8;
            bool first = h[23] != 0, last = h[17] != 0;
            // the data record follows its header
            byte[] data = null;
            bool dataFound = false;
            if (i + 1 < records.Count && records[i + 1].Length > 0 && records[i + 1][0] == DataSync)
            {
                dataFound = true;
                i++;
                if (length > 0)
                    data = Segments(records[i], (length + 255) / 256);
                else
                    data = Array.Empty<byte>();
            }
            else if (length == 0)
            {
                data = Array.Empty<byte>();
                dataFound = true;
            }

            if (first || current == null || current.TapeName != name || number != expected)
            {
                if (current != null)
                {
                    // the same block again (a tape with each block twice): skipped
                    if (current.TapeName == name && number == expected - 1 && !first)
                        continue;
                    Finish(Lang.T("TapeToDisk.IncompleteBlocksAreMissing"));
                }
                if (!first && number != 1)
                {
                    // a file whose beginning is missing
                    files.Add(new TapeFile
                    {
                        TapeName = name,
                        Type = h[18],
                        Load = h[21] | h[22] << 8,
                        Entry = h[26] | h[27] << 8,
                        Blocks = 1,
                        Problem = Lang.T("TapeToDisk.IncompleteStartMissing")
                    });
                    // its other blocks are skipped
                    while (i + 1 < records.Count && !(records[i + 1].Length > 0 && records[i + 1][0] == HeaderSync && IsFirst(records[i + 1])))
                        i++;
                    continue;
                }
                current = new TapeFile { TapeName = name, Type = h[18], Load = h[21] | h[22] << 8, Entry = h[26] | h[27] << 8 };
                content = new MemoryStream();
                files.Add(current);
                expected = number;
            }
            current.Blocks++;
            expected = number + 1;
            if (!dataFound || data == null)
            {
                Finish(dataFound ? Lang.T("TapeToDisk.ReadErrorCRC") : Lang.T("TapeToDisk.MissingData"));
                continue;
            }
            content.Write(data, 0, length);
            if (last)
                Finish(null);
        }
        Finish(Lang.T("TapeToDisk.IncompleteLastBlockMissing"));
        return files;
    }

    static bool IsFirst(byte[] record)
    {
        byte[] h = Segments(record, 1);
        return h != null && h[23] != 0;
    }

    static string TapeName(byte[] h)
    {
        StringBuilder sb = new();
        for (int i = 0; i < 16 && h[i] != 0; i++)
            sb.Append(h[i] >= 32 && h[i] < 127 ? (char)h[i] : '?');
        return sb.ToString().TrimEnd();
    }

    // ------------------------------------------------------------------ disk
    /// <summary>Name and extension for AMSDOS (letters and digits; default extension: BAS or BIN).</summary>
    public static (string Name, string Ext) DiskNameOf(TapeFile f)
    {
        string full = f.TapeName ?? "";
        string ext = "";
        int dot = full.LastIndexOf('.');
        if (dot > 0)
        {
            ext = Clean(full[(dot + 1)..], 3);
            full = full[..dot];
        }
        string name = Clean(full, 8);
        if (name.Length == 0)
            name = "SANSNOM";
        if (ext.Length == 0)
            ext = (f.Type & 0x0E) is 0 or 6 ? Lang.T("Main.DOWN") : "BIN";
        return (name, ext);
    }

    static string Clean(string s, int max)
    {
        StringBuilder sb = new();
        foreach (char ch in s.ToUpperInvariant())
        {
            if (sb.Length == max)
                break;
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '!' or '#' or '$' or '&' or '@')
                sb.Append(ch);
        }
        return sb.ToString();
    }

    // BASIC keeps a protected program on a disk encrypted (not on a tape): each record of 128 bytes is XORed with
    // two tables of 13 and 11 bytes, both restarted at each record.
    static readonly byte[] ProtectKey1 = [0xE2, 0x9D, 0xDB, 0x1A, 0x42, 0x29, 0x39, 0xC6, 0xB3, 0xC6, 0x90, 0x45, 0x8A];
    static readonly byte[] ProtectKey2 = [0x49, 0xB1, 0x36, 0xF0, 0x2E, 0x1E, 0x06, 0x2A, 0x28, 0x19, 0xEA];

    /// <summary>A protected BASIC program of a tape as BASIC writes it on a disk (encrypted).</summary>
    public static byte[] ProtectForDisk(byte[] program)
    {
        byte[] d = (byte[])program.Clone();
        for (int i = 0; i < d.Length; i++)
        {
            int k = i % 128;
            d[i] ^= (byte)(ProtectKey1[k % 13] ^ ProtectKey2[k % 11]);
        }
        return d;
    }

    /// <summary>Names on the disk of the files (DiskName, DiskExt): those of the tape, a number added to the same ones.</summary>
    public static void AssignNames(List<TapeFile> files)
    {
        HashSet<string> used = [];
        foreach (TapeFile f in files)
        {
            (string name, string ext) = DiskNameOf(f);
            string unique = name;
            for (int n = 1; used.Contains($"{unique}.{ext}"); n++)
            {
                string suffix = n.ToString();
                unique = name[..Math.Min(name.Length, 8 - suffix.Length)] + suffix;
            }
            used.Add($"{unique}.{ext}");
            f.DiskName = unique;
            f.DiskExt = ext;
        }
    }

    /// <summary>
    /// A new disk (<paramref name="format"/>) with the readable files of the tape that are selected. Files of the same name get a
    /// number; a file that does not fit is marked and the others are still written.
    /// </summary>
    public static TapeToDiskResult Convert(List<TapeFile> files, BlankDiskFormat format)
    {
        DskImage disk = new(BlankDisk.Create(format));
        AmsdosFileSystem fs = AmsdosFileSystem.Open(disk, format == BlankDiskFormat.System ? AmsdosFormat.System : AmsdosFormat.Data);
        AssignNames(files);
        foreach (TapeFile f in files)
        {
            f.Written = false;
            if (f.Data == null || !f.Selected)
                continue;
            byte[] data = (f.Type & 0x0F) == 1 ? ProtectForDisk(f.Data) : f.Data;
            byte[] content = f.IsAscii
                ? data
                : AmsdosHeader.Create(f.DiskName, f.DiskExt, f.Type, data.Length, f.Load, f.Entry).Concat(data).ToArray();
            try
            {
                fs.Write(0, f.DiskName, f.DiskExt, content);
                fs = AmsdosFileSystem.Open(disk, fs.Format);        // the catalogue read again
                f.Written = true;
                f.Problem = null;
            }
            catch (IOException ex)
            {
                f.Problem = ex.Message;
            }
        }
        return new TapeToDiskResult(disk.Image, files, fs.FreeKB);
    }
}
