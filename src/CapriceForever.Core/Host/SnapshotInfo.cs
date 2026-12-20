using System;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

/// <summary>Information read from a snapshot header (to choose the machine before loading it).</summary>
public sealed class SnapshotInfo
{
    public int Version;
    /// <summary>0 = CPC 464, 1 = CPC 664, 2 = CPC 6128, 4 = 6128 Plus, 5 = 464 Plus, 6 = GX4000 (version 2 and above).</summary>
    public int CpcModel = 2;
    public int CrtcType;
    /// <summary>RAM dump size in the header (Ko).</summary>
    public uint DumpSizeKB;
    /// <summary>Total RAM size including the MEM chunks (Ko).</summary>
    public uint RamSizeKB;

    public static SnapshotInfo Read(byte[] f)
    {
        if (f.Length < 0x100 || Encoding.ASCII.GetString(f, 0, 8) != "MV - SNA")
            throw new InvalidDataException(Lang.T("Media.ThisFileNotCPCSnapshotSna"));
        SnapshotInfo info = new()
        {
            Version = f[0x10],
            DumpSizeKB = (uint)((f[0x6B] + f[0x6C] * 256) & ~0x3F),
        };
        if (info.Version >= 2)
            info.CpcModel = f[0x6D];
        if (info.Version >= 3)
            info.CrtcType = f[0xA4];
        info.RamSizeKB = info.DumpSizeKB;
        int p = 0x100 + (int)info.DumpSizeKB * 1024;
        while (p + 8 <= f.Length)
        {
            int size = f[p + 4] | f[p + 5] << 8 | f[p + 6] << 16 | f[p + 7] << 24;
            if (f[p] == 'M' && f[p + 1] == 'E' && f[p + 2] == 'M' && f[p + 3] >= '0' && f[p + 3] <= '8')
                info.RamSizeKB = Math.Max(info.RamSizeKB, (uint)(64 + (f[p + 3] - '0') * 64));
            if (size < 0 || p + 8 + size > f.Length)
                break;
            p += 8 + size;
        }
        return info;
    }
}
