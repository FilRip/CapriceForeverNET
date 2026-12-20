using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 5)]
public unsafe partial struct tTapeBlockType10
{
    [FieldOffset(0)] public ushort PauseLength;
    [FieldOffset(2)] public ushort DataLength;
    [FieldOffset(4)] public byte FirstData;
}
