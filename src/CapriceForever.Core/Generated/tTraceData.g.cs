using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 16)]
public unsafe partial struct tTraceData
{
    [FieldOffset(0)] public tLittleEndianRegister PC;
    [FieldOffset(8)] public ulong time_from_reset;
}
