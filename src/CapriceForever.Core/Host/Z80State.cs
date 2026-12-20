namespace CapriceForever.Core.Host;

/// <summary>Z80 registers (copy).</summary>
public struct Z80State
{
    public ushort AF, BC, DE, HL, IX, IY, SP, PC, AF2, BC2, DE2, HL2;
    public byte I, R, IM;
    public bool IFF1, IFF2, Halt;
}
