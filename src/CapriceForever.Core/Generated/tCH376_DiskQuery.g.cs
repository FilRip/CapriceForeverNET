using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 9)]
public unsafe partial struct tCH376_DiskQuery
{
    [FieldOffset(0)] public fixed byte DISK_TotalSector[4];
    [FieldOffset(4)] public fixed byte DISK_FreeSector[4];
    [FieldOffset(8)] public byte DISK_DiskFat;
}
