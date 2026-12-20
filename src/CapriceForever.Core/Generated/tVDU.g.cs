using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 168)]
public unsafe partial struct tVDU
{
    [FieldOffset(0)] public uint* scr_base;
    [FieldOffset(8)] public uint* scr_pos;
    [FieldOffset(16)] public ushort* MAXlate;
    [FieldOffset(24)] public uint* scr_current;
    [FieldOffset(32)] public byte* mode0_table;
    [FieldOffset(40)] public byte* mode1_table;
    [FieldOffset(48)] public byte* pbRAM;
    [FieldOffset(56)] public uint* palette;
    [FieldOffset(64)] public uint vcount;
    [FieldOffset(68)] public uint scr_line;
    [FieldOffset(72)] public uint hdelay;
    [FieldOffset(76)] public uint vdelay;
    [FieldOffset(80)] public uint frame_completed;
    [FieldOffset(84)] public uint char_count;
    [FieldOffset(88)] public uint hcount;
    [FieldOffset(92)] public uint ram_addr;
    [FieldOffset(96)] public uint border;
    [FieldOffset(100)] public uint raster_length;
    [FieldOffset(104)] public uint flag_drawing;
    [FieldOffset(108)] public uint antialiased_color;
    [FieldOffset(112)] public uint vhold_min;
    [FieldOffset(116)] public uint vhold_max;
    [FieldOffset(120)] public uint vhold_mid;
    [FieldOffset(124)] public uint vhold_range_min;
    [FieldOffset(128)] public uint vhold_range_max;
    [FieldOffset(132)] public uint magic;
    [FieldOffset(136)] public int scr_line_offs;
    [FieldOffset(140)] public int scrln;
    [FieldOffset(144)] public int scanline;
    [FieldOffset(148)] public int hsw;
    [FieldOffset(152)] public int hsw_active;
    [FieldOffset(156)] public int hsw_count;
    [FieldOffset(160)] public int vsw_count;
}
