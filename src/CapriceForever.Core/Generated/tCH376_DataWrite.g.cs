using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 35)]
public unsafe partial struct tCH376_DataWrite
{
    [FieldOffset(0)] public tCH376_FatDirInfo WR_FatDirInfo;
    [FieldOffset(32)] public byte WR_Configured;
    [FieldOffset(33)] public byte WR_Offset;
    [FieldOffset(34)] public byte WR_Length;
}
