using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 88)]
public unsafe partial struct tContextResources
{
    [FieldOffset(0)] public void* BmpOffScreenBits;
    [FieldOffset(8)] public colours_rgb_entry* colours_rgb;
    [FieldOffset(16)] public colours_rgb_entry* colours_green;
    [FieldOffset(24)] public ushort* DAATable;
    [FieldOffset(32)] public void* PNOCPCExecuteP;
    [FieldOffset(40)] public fdc_cmd_table_def* FDCCommandTableP;
    [FieldOffset(48)] public void* colours_rgbH;
    [FieldOffset(56)] public void* colours_greenH;
    [FieldOffset(64)] public void* DAATableH;
    [FieldOffset(72)] public uint BmpOffScreenSizeInBytes;
    [FieldOffset(76)] public uint BmpBitsPerPixel;
    [FieldOffset(80)] public ushort BmpOffScreenBytesRow;
}
