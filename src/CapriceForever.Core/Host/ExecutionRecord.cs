// CapriceForever.Core - An instruction of the execution history of the debugger (CpcMachine.History.cs): where it
// was, its bytes as they were when it ran, the registers before it, the cycles since the reset. EiPending: an EI
// was just executed, the interrupts are allowed after this instruction.
namespace CapriceForever.Core.Host;

public readonly record struct ExecutionRecord(ushort Pc, uint Bytes, ushort AF, ushort BC, ushort DE, ushort HL,
    ushort IX, ushort IY, ushort SP, bool Iff1, bool EiPending, ulong Cycles)
{
    /// <summary>The 4 bytes at the address of the instruction (the first one: the opcode).</summary>
    public byte[] Code => [(byte)Bytes, (byte)(Bytes >> 8), (byte)(Bytes >> 16), (byte)(Bytes >> 24)];
}
