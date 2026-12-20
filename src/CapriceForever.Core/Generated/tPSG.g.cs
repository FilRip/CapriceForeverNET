using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 280)]
public unsafe partial struct tPSG
{
    [FieldOffset(0)] public int* Level_PP;
    [FieldOffset(8)] public int* Level_AR;
    [FieldOffset(16)] public int* Level_AL;
    [FieldOffset(24)] public int* Level_BR;
    [FieldOffset(32)] public int* Level_BL;
    [FieldOffset(40)] public int* Level_CR;
    [FieldOffset(48)] public int* Level_CL;
    [FieldOffset(56)] public int* Level_PLAYCITY;
    [FieldOffset(64)] public byte* pbSndBuffer;
    [FieldOffset(72)] public byte* pbSndBufferEnd;
    [FieldOffset(80)] public byte* snd_bufferptr;
    [FieldOffset(88)] public delegate*<tPSG*, void> Case_Env;
    [FieldOffset(96)] public uint cycle_count;
    [FieldOffset(100)] public uint LoopCount;
    [FieldOffset(104)] public tNoise Noise;
    [FieldOffset(108)] public uint FilledBufferSize;
    [FieldOffset(112)] public uint SndBufferSize;
    [FieldOffset(116)] public uint Ton_Counter_A;
    [FieldOffset(120)] public uint Ton_Counter_B;
    [FieldOffset(124)] public uint Ton_Counter_C;
    [FieldOffset(128)] public uint Envelope_Counter;
    [FieldOffset(132)] public uint Noise_Counter;
    [FieldOffset(136)] public uint Channel_EnA;
    [FieldOffset(140)] public uint Channel_EnB;
    [FieldOffset(144)] public uint Channel_EnC;
    [FieldOffset(148)] public uint Ton_EnA;
    [FieldOffset(152)] public uint Ton_EnB;
    [FieldOffset(156)] public uint Ton_EnC;
    [FieldOffset(160)] public uint Noise_EnA;
    [FieldOffset(164)] public uint Noise_EnB;
    [FieldOffset(168)] public uint Noise_EnC;
    [FieldOffset(172)] public uint Envelope_EnA;
    [FieldOffset(176)] public uint Envelope_EnB;
    [FieldOffset(180)] public uint Envelope_EnC;
    [FieldOffset(184)] public uint Ton_A;
    [FieldOffset(188)] public uint Ton_B;
    [FieldOffset(192)] public uint Ton_C;
    [FieldOffset(196)] public uint buffer_full;
    [FieldOffset(200)] public uint snd_volume;
    [FieldOffset(204)] public uint snd_pp_device;
    [FieldOffset(208)] public uint FirstPeriod;
    [FieldOffset(212)] public uint control;
    [FieldOffset(216)] public uint reg_select;
    [FieldOffset(220)] public uint snd_enabled;
    [FieldOffset(224)] public uint magic;
    [FieldOffset(228)] public uint signal_Left_Chan_Ready;
    [FieldOffset(232)] public uint signal_Right_Chan_Ready;
    [FieldOffset(236)] public int Left_Chan_Sample;
    [FieldOffset(240)] public int Right_Chan_Sample;
    [FieldOffset(244)] public int AmplitudeEnv;
    [FieldOffset(248)] public int Left_Chan;
    [FieldOffset(252)] public int Right_Chan;
    [FieldOffset(256)] public int LevelTape;
    [FieldOffset(260)] public tPSG_anon2249_3 RegisterAY;
}
