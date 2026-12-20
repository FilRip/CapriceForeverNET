using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 24)]
public unsafe partial struct tBreakpoint
{
    [FieldOffset(0)] public uint pc;
    [FieldOffset(4)] public uint mem_read;
    [FieldOffset(8)] public uint mem_write;
    [FieldOffset(12)] public uint lowerROM;
    [FieldOffset(16)] public uint upperROM;
    [FieldOffset(20)] public uint upperROMindex;
}
