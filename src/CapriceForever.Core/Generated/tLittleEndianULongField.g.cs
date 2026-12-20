using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tLittleEndianULongField
{
    [FieldOffset(0)] public uint ULong;
    [FieldOffset(0)] public tLittleEndianULongField_anon137_3 UShort;
    [FieldOffset(0)] public tLittleEndianULongField_anon138_3 UChar;
}
