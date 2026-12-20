using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 5)]
public unsafe partial struct tTapeBlockType2B
{
    [FieldOffset(0)] public uint BlockLength;
    [FieldOffset(4)] public byte SignalLevel;
}
