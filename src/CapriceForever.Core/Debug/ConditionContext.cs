using System;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

/// <summary>
/// What a condition of a breakpoint can read: the registers, the memory seen by the Z80, the port reached and the
/// byte written or read (a breakpoint on a port; the byte at the address for a breakpoint on the memory).
/// </summary>
public sealed class ConditionContext
{
    public Z80State Regs { get; init; }
    public Func<ushort, byte> Peek { get; init; }
    public int Port { get; init; }
    public int Value { get; init; }
}
