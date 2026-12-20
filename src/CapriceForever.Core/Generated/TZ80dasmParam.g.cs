using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 120)]
public unsafe partial struct TZ80dasmParam
{
    [FieldOffset(0)] public fixed sbyte MachineCode[30];
    [FieldOffset(30)] public fixed sbyte Instruction[30];
    [FieldOffset(60)] public fixed sbyte MemoryContent[30];
    [FieldOffset(96)] public tNativeCPC* NativeCPC;
    [FieldOffset(104)] public delegate*<tNativeCPC*, uint, byte> ReadFunction;
    [FieldOffset(112)] public uint StartAddress;
    [FieldOffset(116)] public byte DummyZ80;
}
