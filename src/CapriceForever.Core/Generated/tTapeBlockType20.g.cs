using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 2)]
public unsafe partial struct tTapeBlockType20
{
    [FieldOffset(0)] public ushort PauseLength;
}
