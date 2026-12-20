using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tBigEndianULongField_anon132_3
{
    [FieldOffset(0)] public byte ucHH;
    [FieldOffset(1)] public byte ucHL;
    [FieldOffset(2)] public byte ucLH;
    [FieldOffset(3)] public byte ucLL;
}
