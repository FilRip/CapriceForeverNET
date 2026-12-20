using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 256)]
public unsafe partial struct tDSKHeader
{
    [FieldOffset(0)] public fixed sbyte id[34];
    [FieldOffset(34)] public fixed sbyte creator[14];
    [FieldOffset(48)] public byte tracks;
    [FieldOffset(49)] public byte sides;
    [FieldOffset(50)] public byte track_size_LSB;
    [FieldOffset(51)] public byte track_size_MSB;
    [FieldOffset(52)] public fixed byte track_size[204];
}
