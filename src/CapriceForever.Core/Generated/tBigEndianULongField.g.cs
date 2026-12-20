using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tBigEndianULongField
{
    [FieldOffset(0)] public uint ULong;
    [FieldOffset(0)] public tBigEndianULongField_anon131_3 UShort;
    [FieldOffset(0)] public tBigEndianULongField_anon132_3 UChar;
}
