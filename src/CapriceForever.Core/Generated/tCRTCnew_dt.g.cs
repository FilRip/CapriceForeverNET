using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 2)]
public unsafe partial struct tCRTCnew_dt
{
    [FieldOffset(0)] public ushort combined;
    [FieldOffset(0)] public byte NewDISPTIMG;
    [FieldOffset(1)] public byte NewHDSPTIMG;
}
