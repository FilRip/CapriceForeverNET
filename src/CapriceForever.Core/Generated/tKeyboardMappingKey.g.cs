using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 4)]
public unsafe partial struct tKeyboardMappingKey
{
    [FieldOffset(0)] public ushort WindowsKey;
    [FieldOffset(2)] public byte CPCKey;
}
