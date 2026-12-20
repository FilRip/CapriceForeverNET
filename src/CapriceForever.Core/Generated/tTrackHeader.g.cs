using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 256)]
public unsafe partial struct tTrackHeader
{
    [FieldOffset(0)] public fixed sbyte id[12];
    [FieldOffset(12)] public fixed sbyte unused1[4];
    [FieldOffset(16)] public byte track;
    [FieldOffset(17)] public byte side;
    [FieldOffset(18)] public fixed byte unused2[2];
    [FieldOffset(20)] public byte bps;
    [FieldOffset(21)] public byte sectors;
    [FieldOffset(22)] public byte gap3_length;
    [FieldOffset(23)] public byte filler;
    [FieldOffset(24)] public fixed byte sector[232];  // C: tUChar[29][8]
}
