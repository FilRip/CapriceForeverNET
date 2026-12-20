using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 16)]
public unsafe partial struct tTMPISpeechFilter
{
    [FieldOffset(0)] public ushort fm;
    [FieldOffset(2)] public ushort last_fm;
    [FieldOffset(4)] public ushort bw;
    [FieldOffset(6)] public ushort last_bw;
    [FieldOffset(8)] public int output;
    [FieldOffset(12)] public int last_output;
}
