using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 72)]
public unsafe partial struct tZ80Regs
{
    [FieldOffset(0)] public tLittleEndianRegister AF;
    [FieldOffset(4)] public tLittleEndianRegister BC;
    [FieldOffset(8)] public tLittleEndianRegister DE;
    [FieldOffset(12)] public tLittleEndianRegister HL;
    [FieldOffset(16)] public tLittleEndianRegister PC;
    [FieldOffset(20)] public tLittleEndianRegister SP;
    [FieldOffset(24)] public tLittleEndianRegister AFx;
    [FieldOffset(28)] public tLittleEndianRegister BCx;
    [FieldOffset(32)] public tLittleEndianRegister DEx;
    [FieldOffset(36)] public tLittleEndianRegister HLx;
    [FieldOffset(40)] public tLittleEndianRegister IX;
    [FieldOffset(44)] public tLittleEndianRegister IY;
    [FieldOffset(48)] public tLittleEndianRegister PrevPC;
    [FieldOffset(52)] public tLittleEndianRegister WZ;
    [FieldOffset(56)] public byte I;
    [FieldOffset(57)] public byte R;
    [FieldOffset(58)] public byte Rb7;
    [FieldOffset(59)] public byte IFF1;
    [FieldOffset(60)] public byte IFF2;
    [FieldOffset(61)] public byte IM;
    [FieldOffset(62)] public byte HALT;
    [FieldOffset(63)] public byte ext_HALT;
    [FieldOffset(64)] public byte EI_issued;
    [FieldOffset(65)] public byte int_pending;
    [FieldOffset(66)] public byte nmi_pending;
    [FieldOffset(67)] public byte flags2;
    [FieldOffset(68)] public byte flags1;
}
