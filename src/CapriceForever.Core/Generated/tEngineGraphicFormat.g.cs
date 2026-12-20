using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 24)]
public unsafe partial struct tEngineGraphicFormat
{
    [FieldOffset(0)] public uint VisibleScreenWidth;
    [FieldOffset(4)] public uint VisibleScreenHeight;
    [FieldOffset(8)] public uint ScreenWidth;
    [FieldOffset(12)] public uint ScreenHeight;
    [FieldOffset(16)] public uint OffscreenVisibleY;
    [FieldOffset(20)] public uint MaxBitPerPixel;
}
