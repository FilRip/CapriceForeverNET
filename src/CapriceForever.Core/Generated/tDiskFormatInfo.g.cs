using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 20)]
public unsafe partial struct tDiskFormatInfo
{
    [FieldOffset(0)] public uint NbSectors;
    [FieldOffset(4)] public uint MaxTracks;
    [FieldOffset(8)] public uint MaxSides;
    [FieldOffset(12)] public byte SectorSize;
    [FieldOffset(13)] public byte SectorIDMask;
    [FieldOffset(14)] public byte ExpectedCatalogueTrack;
    [FieldOffset(16)] public uint FormatType;
}
