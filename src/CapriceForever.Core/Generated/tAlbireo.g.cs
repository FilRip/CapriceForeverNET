using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 292)]
public unsafe partial struct tAlbireo
{
    [FieldOffset(0)] public tCH376_CommandData ch376_cmd_data;
    [FieldOffset(255)] public byte ch376_nb_bytes_in_cmd_data;
    [FieldOffset(256)] public byte ch376_pos_rw_in_cmd_data;
    [FieldOffset(258)] public ushort ch376_bytes_to_read_write;
    [FieldOffset(260)] public byte ch376_command;
    [FieldOffset(261)] public byte ch376_command_status;
    [FieldOffset(262)] public byte ch376_catalog_index;
    [FieldOffset(263)] public byte ch376_interrupt;
    [FieldOffset(264)] public byte ch376_no_interrupt;
    [FieldOffset(265)] public byte ch376_busy;
    [FieldOffset(266)] public byte ch376_check_byte;
    [FieldOffset(267)] public byte ch376_usb_mode;
    [FieldOffset(268)] public byte connected;
    [FieldOffset(272)] public uint magic;
    [FieldOffset(276)] public byte signal_updated;
    [FieldOffset(277)] public byte signal_read_status;
    [FieldOffset(278)] public byte signal_read_data;
    [FieldOffset(279)] public byte signal_read_data_finished;
    [FieldOffset(280)] public byte signal_write_command;
    [FieldOffset(281)] public byte signal_write_data;
    [FieldOffset(282)] public byte signal_write_data_finished;
    [FieldOffset(283)] public byte signal_finish_operation;
    [FieldOffset(284)] public uint signal_data;
    [FieldOffset(288)] public uint signal_nb_read_write_data;
}
