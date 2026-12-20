using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 2072)]
public unsafe partial struct tPrinter
{
    [FieldOffset(0)] public int busy_counter;
    [FieldOffset(4)] public uint data_counter;
    [FieldOffset(8)] public uint online;
    [FieldOffset(12)] public uint busy;
    [FieldOffset(16)] public uint connected;
    [FieldOffset(20)] public uint magic;
    [FieldOffset(24)] public fixed byte data_buffer[2048];
}
