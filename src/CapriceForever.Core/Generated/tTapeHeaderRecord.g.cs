using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 28)]
public unsafe partial struct tTapeHeaderRecord
{
    [FieldOffset(0)] public fixed sbyte Filename[16];
    [FieldOffset(16)] public byte BlockNumber;
    [FieldOffset(17)] public byte LastBlock;
    [FieldOffset(18)] public byte FileType;
    [FieldOffset(19)] public ushort DataLength;
    [FieldOffset(21)] public ushort DataLocation;
    [FieldOffset(23)] public byte FirstBlock;
    [FieldOffset(24)] public ushort LogicalLength;
    [FieldOffset(26)] public ushort EntryAddress;
}
