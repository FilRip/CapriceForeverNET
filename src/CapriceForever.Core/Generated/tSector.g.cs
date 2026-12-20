using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 144)]
public unsafe partial struct tSector
{
    [FieldOffset(0)] public byte* data;
    [FieldOffset(8)] public byte* new_data;
    [FieldOffset(16)] public byte* declared_data;
    [FieldOffset(24)] public byte* gap2;
    [FieldOffset(32)] public byte* gap3;
    [FieldOffset(40)] public byte* chrn_ptr;
    [FieldOffset(48)] public uint size;
    [FieldOffset(52)] public uint declared_size;
    [FieldOffset(56)] public uint data_size;
    [FieldOffset(60)] public uint weak_count;
    [FieldOffset(64)] public uint data_gap3_length;
    [FieldOffset(68)] public uint track_gap3_length;
    [FieldOffset(72)] public uint gap2_length;
    [FieldOffset(76)] public uint gap3_length;
    [FieldOffset(80)] public uint track_offset;
    [FieldOffset(84)] public uint offset_info;
    [FieldOffset(88)] public uint IDAM_offset;
    [FieldOffset(92)] public byte IDAM_revolution;
    [FieldOffset(93)] public byte IDAM_shift;
    [FieldOffset(94)] public ushort IDAM_crc;
    [FieldOffset(96)] public byte IDAM_sync_length;
    [FieldOffset(100)] public uint DATAAM_offset;
    [FieldOffset(104)] public byte DATAAM_revolution;
    [FieldOffset(105)] public byte DATAAM_shift;
    [FieldOffset(106)] public ushort DATAAM_crc;
    [FieldOffset(108)] public byte DATAAM_sync_length;
    [FieldOffset(112)] public uint DATAAM_weak_offset;
    [FieldOffset(116)] public uint DATAAM_weak_revolution;
    [FieldOffset(120)] public uint DATAAM_weak_shift;
    [FieldOffset(124)] public ushort DATAAM_weak_crc;
    [FieldOffset(126)] public fixed byte CHRN[6];
    [FieldOffset(132)] public fixed byte data_crc[2];
    [FieldOffset(134)] public fixed byte flags[4];
    [FieldOffset(138)] public byte gap2_value;
    [FieldOffset(139)] public byte gap3_value;
    [FieldOffset(140)] public byte empty;
}
