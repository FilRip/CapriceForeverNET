using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tNoise
{
    [FieldOffset(0)] public tNoise_anon948_3 s;
    [FieldOffset(0)] public uint Seed;
}
