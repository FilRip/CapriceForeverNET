using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 16)]
public unsafe partial struct Z80DASM
{
    [FieldOffset(0)] public byte mnemonic;
    [FieldOffset(8)] public sbyte* arguments;
}
