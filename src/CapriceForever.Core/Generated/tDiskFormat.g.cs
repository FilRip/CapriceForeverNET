using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 96)]
public unsafe partial struct tDiskFormat
{
    [FieldOffset(0)] public fixed byte label[40];
    [FieldOffset(40)] public uint tracks;
    [FieldOffset(44)] public uint sides;
    [FieldOffset(48)] public uint sectors;
    [FieldOffset(52)] public uint sector_size;
    [FieldOffset(56)] public uint gap3_length;
    [FieldOffset(60)] public byte filler_byte;
    [FieldOffset(61)] public fixed byte sector_ids[32];  // C: tUChar[2][16]
}
