using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 208)]
public unsafe partial struct tTMPISpeech
{
    [FieldOffset(0)] public byte* pbBufferStart;
    [FieldOffset(8)] public byte* pbBufferEnd;
    [FieldOffset(16)] public int* cos_table;
    [FieldOffset(24)] public int* exp_table;
    [FieldOffset(32)] public int* exp2_table;
    [FieldOffset(40)] public int* noise_table;
    [FieldOffset(48)] public short* bufferptr;
    [FieldOffset(56)] public tTMPISpeechFilter f_0;
    [FieldOffset(72)] public tTMPISpeechFilter f_1;
    [FieldOffset(88)] public tTMPISpeechFilter f_2;
    [FieldOffset(104)] public tTMPISpeechFilter f_3;
    [FieldOffset(120)] public uint phi;
    [FieldOffset(124)] public uint magic;
    [FieldOffset(128)] public uint FilledBufferSize;
    [FieldOffset(132)] public uint BufferSize;
    [FieldOffset(136)] public uint signal_Sample_Ready;
    [FieldOffset(140)] public uint signal_Write_Command;
    [FieldOffset(144)] public uint signal_Write_Command_Value;
    [FieldOffset(148)] public uint signal_Write_Pitch;
    [FieldOffset(152)] public uint signal_Write_Pitch_Value;
    [FieldOffset(156)] public uint signal_Write_Frame;
    [FieldOffset(160)] public uint signal_Write_Overflow;
    [FieldOffset(164)] public uint signal_Read_Status;
    [FieldOffset(168)] public uint signal_Read_Status_Value;
    [FieldOffset(172)] public int cycle_count;
    [FieldOffset(176)] public int state;
    [FieldOffset(180)] public ushort framelength;
    [FieldOffset(182)] public ushort framepos;
    [FieldOffset(184)] public ushort framelog;
    [FieldOffset(186)] public ushort last_ampl;
    [FieldOffset(188)] public ushort ampl;
    [FieldOffset(190)] public ushort last_pitch;
    [FieldOffset(192)] public ushort pitch;
    [FieldOffset(194)] public short lastsample;
    [FieldOffset(196)] public short sample;
    [FieldOffset(198)] public fixed byte buf[4];
    [FieldOffset(202)] public byte bufpos;
    [FieldOffset(203)] public byte cont;
    [FieldOffset(204)] public byte roe;
    [FieldOffset(205)] public byte noise;
    [FieldOffset(206)] public byte enabled;
}
