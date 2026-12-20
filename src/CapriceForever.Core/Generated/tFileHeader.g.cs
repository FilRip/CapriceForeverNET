using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 24)]
public unsafe partial struct tFileHeader
{
    [FieldOffset(0)] public byte Type;
    [FieldOffset(4)] public uint DataLength;
    [FieldOffset(8)] public uint DataLocation;
    [FieldOffset(12)] public uint ExecutionAddress;
    [FieldOffset(16)] public uint Length;
    [FieldOffset(20)] public uint Checksum;
}
