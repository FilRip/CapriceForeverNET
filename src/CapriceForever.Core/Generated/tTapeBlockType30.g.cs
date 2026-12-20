using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 2)]
public unsafe partial struct tTapeBlockType30
{
    [FieldOffset(0)] public byte TextLength;
    [FieldOffset(1)] public byte FirstTextChar;
}
