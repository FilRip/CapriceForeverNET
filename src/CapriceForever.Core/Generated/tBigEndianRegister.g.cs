using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tBigEndianRegister
{
    [FieldOffset(0)] public tBigEndianRegister_anon188_3 UChar;
    [FieldOffset(0)] public tBigEndianRegister_anon189_3 UShort;
    [FieldOffset(0)] public uint ULong;
}
