using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 2)]
public unsafe partial struct tBigEndianUShortField
{
    [FieldOffset(0)] public ushort UShort;
    [FieldOffset(0)] public tBigEndianUShortField_anon158_3 UChar;
}
