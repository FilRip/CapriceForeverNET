using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 48)]
public unsafe partial struct fdc_cmd_table_def
{
    [FieldOffset(0)] public delegate*<tFDC*, void> cmd_handler;
    [FieldOffset(8)] public uint cmd;
    [FieldOffset(12)] public uint cmd_length;
    [FieldOffset(16)] public uint res_length;
    [FieldOffset(20)] public uint cmd_direction;
    [FieldOffset(24)] public uint first_cmd_delay;
    [FieldOffset(28)] public fixed sbyte label[20];
}
