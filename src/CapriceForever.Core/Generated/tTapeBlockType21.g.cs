using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 2)]
public unsafe partial struct tTapeBlockType21
{
    [FieldOffset(0)] public byte NameLength;
    [FieldOffset(1)] public byte FirstNameChar;
}
