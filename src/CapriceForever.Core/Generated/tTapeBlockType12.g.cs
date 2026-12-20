using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tTapeBlockType12
{
    [FieldOffset(0)] public ushort PulseLength;
    [FieldOffset(2)] public ushort NumberPulses;
}
