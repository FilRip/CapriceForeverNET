// Manual accessors for the only C bit-fields of the engine (Engine/types.h, tRawDouble).
//   struct { tULongLong Mantissa:52; tULongLong Exp:11; tULongLong Sign:1; } s;
namespace CapriceForever.Core;

public unsafe partial struct tRawDouble_anon72_3
{
    [System.Runtime.InteropServices.FieldOffset(0)] public ulong raw;

    public ulong Mantissa
    {
        get => raw & 0xFFFFFFFFFFFFFUL;
        set => raw = (raw & ~0xFFFFFFFFFFFFFUL) | (value & 0xFFFFFFFFFFFFFUL);
    }

    public ulong Exp
    {
        get => (raw >> 52) & 0x7FFUL;
        set => raw = (raw & ~(0x7FFUL << 52)) | ((value & 0x7FFUL) << 52);
    }

    public ulong Sign
    {
        get => raw >> 63;
        set => raw = (raw & ~(1UL << 63)) | ((value & 1UL) << 63);
    }
}
