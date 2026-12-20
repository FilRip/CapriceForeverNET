using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 5480)]
public unsafe partial struct tDiskOperation
{
    [FieldOffset(0)] public tNativeCPC* NativeCPC;
    [FieldOffset(8)] public tDrive* Drive;
    [FieldOffset(16)] public uint User;
    [FieldOffset(24)] public tDiskFormat* DiskFormatTableP;
    [FieldOffset(32)] public byte* DiskContentP;
    [FieldOffset(40)] public void* Param;
    [FieldOffset(48)] public uint disk_size;
    [FieldOffset(52)] public uint FormatType;
    [FieldOffset(56)] public uint NbCatalogueEntries;
    [FieldOffset(60)] public uint CatalogueTrack;
    [FieldOffset(64)] public fixed byte CatalogueEntries[3072];  // C: tUChar[256][12]
    [FieldOffset(3136)] public fixed uint CatalogueEntrySize[256];
    [FieldOffset(4160)] public fixed byte CatalogueEntryUser[256];
    [FieldOffset(4416)] public uint CatalogueLastCHRN;
    [FieldOffset(4420)] public byte CatalogueEntryIndex;
    [FieldOffset(4421)] public fixed byte FileName[11];
    [FieldOffset(4432)] public uint FileSize;
    [FieldOffset(4436)] public uint FileStartAddress;
    [FieldOffset(4440)] public byte* FileContentP;
    [FieldOffset(4448)] public byte* CurrentCatEntryP;
    [FieldOffset(4456)] public fixed byte UsedBlocks[1024];
}
