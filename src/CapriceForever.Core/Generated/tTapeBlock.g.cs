using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 24)]
public unsafe partial struct tTapeBlock
{
    [FieldOffset(0)] public byte* pbImageData;
    [FieldOffset(8)] public uint length;
    [FieldOffset(12)] public uint duration_ms;
    [FieldOffset(16)] public uint time_offset_ms;
    [FieldOffset(20)] public byte block_id;
}
