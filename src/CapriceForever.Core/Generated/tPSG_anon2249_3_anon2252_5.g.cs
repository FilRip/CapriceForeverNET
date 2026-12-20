using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 16)]
public unsafe partial struct tPSG_anon2249_3_anon2252_5
{
    [FieldOffset(0)] public byte TonALo;
    [FieldOffset(1)] public byte TonAHi;
    [FieldOffset(2)] public byte TonBLo;
    [FieldOffset(3)] public byte TonBHi;
    [FieldOffset(4)] public byte TonCLo;
    [FieldOffset(5)] public byte TonCHi;
    [FieldOffset(6)] public byte Noise;
    [FieldOffset(7)] public byte Mixer;
    [FieldOffset(8)] public byte AmplitudeA;
    [FieldOffset(9)] public byte AmplitudeB;
    [FieldOffset(10)] public byte AmplitudeC;
    [FieldOffset(11)] public byte EnvelopeLo;
    [FieldOffset(12)] public byte EnvelopeHi;
    [FieldOffset(13)] public byte EnvType;
    [FieldOffset(14)] public byte PortA;
    [FieldOffset(15)] public byte PortB;
}
