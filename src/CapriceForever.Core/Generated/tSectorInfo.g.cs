using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 8)]
public unsafe partial struct tSectorInfo
{
    [FieldOffset(0)] public byte track_C;
    [FieldOffset(1)] public byte side_H;
    [FieldOffset(2)] public byte sectorID_R;
    [FieldOffset(3)] public byte size_N;
    [FieldOffset(4)] public byte flags_ST1;
    [FieldOffset(5)] public byte flags_ST2;
    [FieldOffset(6)] public byte size_LSB;
    [FieldOffset(7)] public byte size_MSB;
}
