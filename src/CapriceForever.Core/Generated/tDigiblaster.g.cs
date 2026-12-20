using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 48)]
public unsafe partial struct tDigiblaster
{
    [FieldOffset(0)] public byte* pbBufferStart;
    [FieldOffset(8)] public byte* pbBufferEnd;
    [FieldOffset(16)] public byte* bufferptr;
    [FieldOffset(24)] public uint FilledBufferSize;
    [FieldOffset(28)] public uint BufferSize;
    [FieldOffset(32)] public uint enabled;
    [FieldOffset(36)] public uint magic;
    [FieldOffset(40)] public byte sample;
}
