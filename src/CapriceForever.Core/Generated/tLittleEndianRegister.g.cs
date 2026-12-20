using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tLittleEndianRegister
{
    [FieldOffset(0)] public tLittleEndianRegister_anon182_3 UChar;
    [FieldOffset(0)] public tLittleEndianRegister_anon183_3 UShort;
    [FieldOffset(0)] public uint ULong;
}
