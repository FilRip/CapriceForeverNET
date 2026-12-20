using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 36)]
public unsafe partial struct tCH376_MountInfo
{
    [FieldOffset(0)] public byte MOUNT_DeviceType;
    [FieldOffset(1)] public byte MOUNT_RemovableMedia;
    [FieldOffset(2)] public byte MOUNT_Versions;
    [FieldOffset(3)] public byte MOUNT_DataFormatAndEtc;
    [FieldOffset(4)] public byte MOUNT_AdditionalLength;
    [FieldOffset(5)] public byte MOUNT_Reserved1;
    [FieldOffset(6)] public byte MOUNT_Reserved2;
    [FieldOffset(7)] public byte MOUNT_MiscFlag;
    [FieldOffset(8)] public fixed byte MOUNT_VendorIdStr[8];
    [FieldOffset(16)] public fixed byte MOUNT_ProductIdStr[16];
    [FieldOffset(32)] public fixed byte MOUNT_ProductRevStr[4];
}
