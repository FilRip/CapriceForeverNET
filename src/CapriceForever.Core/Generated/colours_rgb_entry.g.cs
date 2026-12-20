using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 5)]
public unsafe partial struct colours_rgb_entry
{
    [FieldOffset(0)] public byte colour_r;
    [FieldOffset(1)] public byte colour_g;
    [FieldOffset(2)] public byte colour_b;
    [FieldOffset(3)] public byte intensity;
    [FieldOffset(4)] public byte shadow_index;
}
