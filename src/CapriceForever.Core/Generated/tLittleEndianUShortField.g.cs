using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 2)]
public unsafe partial struct tLittleEndianUShortField
{
    [FieldOffset(0)] public ushort UShort;
    [FieldOffset(0)] public tLittleEndianUShortField_anon163_3 UChar;
}
