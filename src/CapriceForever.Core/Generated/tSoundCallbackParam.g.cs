using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 48)]
public unsafe partial struct tSoundCallbackParam
{
    [FieldOffset(0)] public byte* SoundBufferStartP;
    [FieldOffset(8)] public byte* SoundBufferEndP;
    [FieldOffset(16)] public byte** CurrentPosPP;
    [FieldOffset(24)] public uint* CurrentSizeP;
    [FieldOffset(32)] public byte* LastPosP;
    [FieldOffset(40)] public uint BufferRead;
    [FieldOffset(44)] public uint StreamRef;
}
