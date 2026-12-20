using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 11)]
public unsafe partial struct tTapeBlockType14
{
    [FieldOffset(0)] public ushort ZeroBitPulseLength;
    [FieldOffset(2)] public ushort OneBitPulseLength;
    [FieldOffset(4)] public byte UsedBitsLastByte;
    [FieldOffset(5)] public ushort PauseLength;
    [FieldOffset(7)] public ushort DataLengthLSB;
    [FieldOffset(9)] public byte DataLengthMSB;
    [FieldOffset(10)] public byte FirstData;
}
