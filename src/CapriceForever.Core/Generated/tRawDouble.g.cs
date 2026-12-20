using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 8)]
public unsafe partial struct tRawDouble
{
    [FieldOffset(0)] public tRawDouble_anon72_3 s;
    [FieldOffset(0)] public tRawDouble_anon78_3 sl;
    [FieldOffset(0)] public ulong i;
    [FieldOffset(0)] public double d;
}
