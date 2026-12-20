using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 168)]
public unsafe partial struct tPlayCity
{
    [FieldOffset(0)] public tPSG* PSG_Left;
    [FieldOffset(8)] public tPSG* PSG_Right;
    [FieldOffset(16)] public byte* pbSndBuffer;
    [FieldOffset(24)] public byte* pbSndBufferEnd;
    [FieldOffset(32)] public byte* snd_bufferptr;
    [FieldOffset(40)] public uint Freq;
    [FieldOffset(44)] public uint FilledBufferSize;
    [FieldOffset(48)] public uint SndBufferSize;
    [FieldOffset(52)] public uint LoopCount;
    [FieldOffset(56)] public uint LoopCountInit;
    [FieldOffset(60)] public uint buffer_full;
    [FieldOffset(64)] public uint snd_enabled;
    [FieldOffset(68)] public uint snd_volume;
    [FieldOffset(72)] public uint enabled;
    [FieldOffset(76)] public uint magic;
    [FieldOffset(80)] public int Left_Chan;
    [FieldOffset(84)] public int Right_Chan;
    [FieldOffset(88)] public fixed int CTC_timer[4];
    [FieldOffset(104)] public fixed int CTC_timer_init[4];
    [FieldOffset(120)] public fixed uint CTC_counter[4];
    [FieldOffset(136)] public fixed uint CTC_control_word[4];
    [FieldOffset(152)] public fixed uint CTC_time_constant[4];
}
