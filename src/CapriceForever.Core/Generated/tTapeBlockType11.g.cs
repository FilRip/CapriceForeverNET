using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 19)]
public unsafe partial struct tTapeBlockType11
{
    [FieldOffset(0)] public ushort PilotPulseLength;
    [FieldOffset(2)] public ushort SyncFirstPulseLength;
    [FieldOffset(4)] public ushort SyncSecondPulseLength;
    [FieldOffset(6)] public ushort ZeroBitPulseLength;
    [FieldOffset(8)] public ushort OneBitPulseLength;
    [FieldOffset(10)] public ushort PilotToneLength;
    [FieldOffset(12)] public byte UsedBitsLastByte;
    [FieldOffset(13)] public ushort PauseLength;
    [FieldOffset(15)] public ushort DataLengthLSB;
    [FieldOffset(17)] public byte DataLengthMSB;
    [FieldOffset(18)] public byte FirstData;
}
