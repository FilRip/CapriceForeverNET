using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 32)]
public unsafe partial struct tCH376_FatDirInfo
{
    [FieldOffset(0)] public fixed byte DIR_Name[11];
    [FieldOffset(11)] public byte DIR_Attr;
    [FieldOffset(12)] public byte DIR_NTRes;
    [FieldOffset(13)] public byte DIR_CrtTimeTenth;
    [FieldOffset(14)] public fixed byte DIR_CrtTime[2];
    [FieldOffset(16)] public fixed byte DIR_CrtDate[2];
    [FieldOffset(18)] public fixed byte DIR_LstAccDate[2];
    [FieldOffset(20)] public fixed byte DIR_FstClusHI[2];
    [FieldOffset(22)] public fixed byte DIR_WrtTime[2];
    [FieldOffset(24)] public fixed byte DIR_WrtDate[2];
    [FieldOffset(26)] public fixed byte DIR_FstClusLO[2];
    [FieldOffset(28)] public fixed byte DIR_FileSize[4];
}
