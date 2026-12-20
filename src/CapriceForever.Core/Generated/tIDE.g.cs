using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 88)]
public unsafe partial struct tIDE
{
    [FieldOffset(0)] public byte* cacheP;
    [FieldOffset(8)] public byte* end_cacheP;
    [FieldOffset(16)] public byte* currentP;
    [FieldOffset(24)] public uint sector_size;
    [FieldOffset(28)] public uint nb_cylinders;
    [FieldOffset(32)] public uint nb_heads;
    [FieldOffset(36)] public uint nb_sectors_per_cylinder;
    [FieldOffset(40)] public uint nb_sectors;
    [FieldOffset(44)] public uint read_address;
    [FieldOffset(48)] public uint read_count;
    [FieldOffset(52)] public uint write_address;
    [FieldOffset(56)] public uint write_count;
    [FieldOffset(60)] public uint display_read_frames;
    [FieldOffset(64)] public uint display_write_frames;
    [FieldOffset(68)] public uint connected;
    [FieldOffset(72)] public fixed byte registers[8];
    [FieldOffset(80)] public byte reg_error;
    [FieldOffset(81)] public byte reg_features;
    [FieldOffset(82)] public byte reg_status;
    [FieldOffset(83)] public byte reg_command;
    [FieldOffset(84)] public uint magic;
}
