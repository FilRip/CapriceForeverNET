using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tCRTCflags1
{
    [FieldOffset(0)] public uint combined;
    [FieldOffset(0)] public byte monVSYNC;
    [FieldOffset(1)] public byte inHSYNC;
    [FieldOffset(2)] public tCRTCflags1_anon1279_3_anon1283_5 dt;
}
