using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 32)]
public unsafe partial struct tContextHeader
{
    [FieldOffset(0)] public int Flags;
    [FieldOffset(4)] public fixed sbyte version[20];
    [FieldOffset(24)] public byte CPCModel;
    [FieldOffset(25)] public byte ScreenType;
    [FieldOffset(26)] public byte UseParados;
    [FieldOffset(27)] public byte Use64kMemoryExtension;
    [FieldOffset(28)] public byte EmuKeyFxState;
    [FieldOffset(29)] public byte EmuKeyJoystickState;
    [FieldOffset(30)] public byte EmuKeyAutoToggleState;
    [FieldOffset(31)] public byte Mode2AntiAliasing;
}
