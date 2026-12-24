// CapriceForever.Core - The call stack of the debugger, found in the stack of the Z80 when it is stopped: each word of
// the stack (from SP) that follows a CALL nn / CALL cc,nn, or a RST of the firmware followed by its address (&08 LOW
// JUMP, &10 SIDE CALL, &18 FAR CALL, &28 FIRM JUMP: the return comes after the 2 bytes), is taken for a return
// address: the call is just before it. The other words (PUSH, data) are left. A word of data can look like a return
// address, and an interrupt leaves no CALL before its return address: the stack is what it is, the calls are probable.
using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Debug;

public static class CallStack
{
    /// <summary>The words of the stack looked at (from SP).</summary>
    public const int MaxWords = 128;

    /// <summary>The calls found, from the last one (the routine running now) to the first one.</summary>
    public static List<CallFrame> Analyze(Func<ushort, byte> peek, ushort sp)
    {
        List<CallFrame> frames = [];
        ushort Deek(ushort a) => (ushort)(peek(a) | (peek((ushort)(a + 1)) << 8));
        for (int i = 0; i < MaxWords; i++)
        {
            int slot = sp + 2 * i;
            if (slot > 0xFFFE)
                break;
            // the stack of the firmware ends at &BFFF: past it, the screen (its bytes would look like calls)
            if (sp < 0xC000 && slot >= 0xC000)
                break;
            ushort ret = Deek((ushort)slot);
            if (ret < 3)
                continue;
            ushort site = (ushort)(ret - 3);
            byte op = peek(site);
            ushort operand = Deek((ushort)(site + 1));
            if (op == 0xCD)
                frames.Add(new CallFrame((ushort)slot, ret, site, operand, $"call #{operand:X4}"));
            else if ((op & 0xC7) == 0xC4)
                frames.Add(new CallFrame((ushort)slot, ret, site, operand, $"call {Condition(op)},#{operand:X4}"));
            else if (op is 0xCF or 0xD7 or 0xDF or 0xEF)
            {
                // LOW JUMP: address in the 14 low bits (the 2 high bits: the ROMs); SIDE CALL: offset in the upper
                // ROM; FAR CALL: the 2 bytes give the address of the far address (address, ROM); FIRM JUMP: the address
                ushort target = op switch
                {
                    0xCF => (ushort)(operand & 0x3FFF),
                    0xD7 => (ushort)(0xC000 | (operand & 0x3FFF)),
                    0xDF => Deek(operand),
                    _ => operand,
                };
                frames.Add(new CallFrame((ushort)slot, ret, site, target, $"rst  #{op & 0x38:X2},#{operand:X4}"));
            }
        }
        return frames;
    }

    static string Condition(byte op) => ((op >> 3) & 7) switch
    {
        0 => "nz",
        1 => "z",
        2 => "nc",
        3 => "c",
        4 => "po",
        5 => "pe",
        6 => "p",
        _ => "m",
    };
}
