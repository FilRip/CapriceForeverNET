using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 1424)]
public unsafe partial struct tZ80
{
    [FieldOffset(0)] public byte* SZ;
    [FieldOffset(8)] public byte* SZ_BIT;
    [FieldOffset(16)] public byte* SZP;
    [FieldOffset(24)] public byte* SZHV_inc;
    [FieldOffset(32)] public byte* SZHV_dec;
    [FieldOffset(40)] public byte* SZHVC_add;
    [FieldOffset(48)] public byte* SZHVC_sub;
    [FieldOffset(56)] public int iCycleCount;
    [FieldOffset(60)] public uint iWSAdjust;
    [FieldOffset(64)] public uint magic;
    [FieldOffset(68)] public tZ80Regs Regs;
    [FieldOffset(140)] public fixed byte cc_op[256];
    [FieldOffset(396)] public fixed byte cc_cb[256];
    [FieldOffset(652)] public fixed byte cc_ed[256];
    [FieldOffset(908)] public fixed byte cc_xy[256];
    [FieldOffset(1164)] public fixed byte cc_xycb[256];
    [FieldOffset(1420)] public byte cc_nmi;
    [FieldOffset(1421)] public byte cc_im1;
    [FieldOffset(1422)] public byte cc_im2;
}
