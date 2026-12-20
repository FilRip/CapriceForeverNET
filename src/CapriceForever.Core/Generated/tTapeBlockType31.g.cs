using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 3)]
public unsafe partial struct tTapeBlockType31
{
    [FieldOffset(0)] public byte DisplayDuration;
    [FieldOffset(1)] public byte MessageLength;
    [FieldOffset(2)] public byte FirstMessageChar;
}
