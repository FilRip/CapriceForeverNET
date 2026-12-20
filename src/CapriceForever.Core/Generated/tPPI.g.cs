using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 20)]
public unsafe partial struct tPPI
{
    [FieldOffset(0)] public uint control;
    [FieldOffset(4)] public uint portA;
    [FieldOffset(8)] public uint portB;
    [FieldOffset(12)] public uint portC;
    [FieldOffset(16)] public uint magic;
}
