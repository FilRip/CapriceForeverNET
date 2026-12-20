using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 3)]
public unsafe partial struct tTapeBlockType13
{
    [FieldOffset(0)] public byte NumberPulses;
    [FieldOffset(1)] public ushort FirstPulseLength;
}
