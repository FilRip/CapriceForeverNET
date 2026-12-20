using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 280)]
public unsafe partial struct tGateArray
{
    [FieldOffset(0)] public uint sl_count;
    [FieldOffset(4)] public uint ROM_config;
    [FieldOffset(8)] public uint RAM_bank;
    [FieldOffset(12)] public uint RAM_config;
    [FieldOffset(16)] public uint upper_ROM;
    [FieldOffset(20)] public uint lower_ROM_bank;
    [FieldOffset(24)] public uint pen;
    [FieldOffset(28)] public uint int_delay;
    [FieldOffset(32)] public fixed uint ink_values[17];
    [FieldOffset(100)] public fixed uint palette[33];
    [FieldOffset(232)] public byte* BasicColorsP;
    [FieldOffset(240)] public byte* GateArrayColorsP;
    [FieldOffset(248)] public uint magic;
    [FieldOffset(252)] public uint hs_count;
    [FieldOffset(256)] public uint requested_scr_mode;
    [FieldOffset(260)] public uint scr_mode;
    [FieldOffset(264)] public uint newcolor;
    [FieldOffset(268)] public uint newcolor_delay;
    [FieldOffset(272)] public byte cc_it_hsync_delay;
    [FieldOffset(276)] public uint signal_palette_update;
}
