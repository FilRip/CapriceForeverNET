using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 9)]
public unsafe partial struct tTapeBlockType15
{
    [FieldOffset(0)] public ushort TStatesPerSampleNumber;
    [FieldOffset(2)] public ushort PauseLength;
    [FieldOffset(4)] public byte UsedBitsLastByte;
    [FieldOffset(5)] public ushort DataLengthLSB;
    [FieldOffset(7)] public byte DataLengthMSB;
    [FieldOffset(8)] public byte FirstData;
}
