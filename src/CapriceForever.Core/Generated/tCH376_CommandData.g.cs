using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 255)]
public unsafe partial struct tCH376_CommandData
{
    [FieldOffset(0)] public fixed byte CMD_FileName[14];
    [FieldOffset(0)] public tCH376_MountInfo CMD_MountInfo;
    [FieldOffset(0)] public fixed byte CMD_IOBuffer[255];
    [FieldOffset(0)] public byte CMD_CloseUpdate;
    [FieldOffset(0)] public fixed byte CMD_FileSize[4];
    [FieldOffset(0)] public fixed byte CMD_FileReadWrite[2];
    [FieldOffset(0)] public fixed byte CMD_FileSeek[4];
    [FieldOffset(0)] public tCH376_DiskQuery CMD_DiskQuery;
    [FieldOffset(0)] public tCH376_FatDirInfo CMD_FatDirInfo;
    [FieldOffset(0)] public tCH376_DataWrite CMD_DataWrite;
}
