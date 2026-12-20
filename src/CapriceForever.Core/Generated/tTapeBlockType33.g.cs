using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tTapeBlockType33
{
    [FieldOffset(0)] public byte NumberOfMachines;
    [FieldOffset(1)] public byte FirstHardwareType;
    [FieldOffset(2)] public byte FirstHardwareID;
    [FieldOffset(3)] public byte FirstValue;
}
