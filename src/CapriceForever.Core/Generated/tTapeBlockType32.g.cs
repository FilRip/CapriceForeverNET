using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 6)]
public unsafe partial struct tTapeBlockType32
{
    [FieldOffset(0)] public ushort BlockLength;
    [FieldOffset(2)] public byte NumberOfTextStrings;
    [FieldOffset(3)] public byte FirstTextID;
    [FieldOffset(4)] public byte FirstTextLength;
    [FieldOffset(5)] public byte FirstTextChar;
}
