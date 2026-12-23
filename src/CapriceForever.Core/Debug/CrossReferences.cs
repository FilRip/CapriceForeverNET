// CapriceForever.Core - The cross references of the debugger ("who uses this address"): the 64 KB shown are
// disassembled from &0000 to &FFFF as the debugger shows them (data of the user, texts and repeated bytes found by
// the assistant skipped), and each instruction whose operand is the address is kept: CALL, RST, JP, JR, DJNZ, a
// read or a write LD (nn), an address given to a register (LD HL,nn...), a word of data (dw). The addresses computed
// by the program (JP (HL), tables read with an index) cannot be found this way.
using System;
using System.Collections.Generic;
using System.Globalization;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

public static class CrossReferences
{
    /// <summary>The instructions of the 64 KB that use <paramref name="target"/>.</summary>
    public static List<CrossReference> Find(Func<ushort, CpcMachine.DasmLine> one, Func<ushort, byte> peek,
        ushort target, DasmOptions options)
    {
        List<CrossReference> found = [];
        string hex = "#" + target.ToString("X4", CultureInfo.InvariantCulture);
        int a = 0;
        while (a <= 0xFFFF)
        {
            List<CpcMachine.DasmLine> part = DisassemblyAssistant.Disassemble(one, peek, (ushort)a, 256, options);
            foreach (CpcMachine.DasmLine l in part)
            {
                if (a > 0xFFFF)
                    break;
                if (l.Text.Contains(hex, StringComparison.OrdinalIgnoreCase) || IsRst(l.Text, target))
                {
                    string kind = Kind(l.Text, hex);
                    if (kind != null)
                        found.Add(new CrossReference(l.Address, kind, l.Text));
                }
                a += Math.Max(1, l.Length);
            }
        }
        return found;
    }

    /// <summary>
    /// The address an instruction uses (the target of CALL, JP, JR, RST, the address read, written or loaded, the
    /// last word of a dw); null: none (registers only, JP (HL)...).
    /// </summary>
    public static ushort? OperandAddress(string text)
    {
        string t = text.Trim().ToLowerInvariant();
        if (t.StartsWith("rst"))
        {
            string n = t[3..].Trim().Split(',')[0].TrimStart('#', '&');
            return ushort.TryParse(n, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort r) ? r : null;
        }
        ushort? found = null;
        bool quoted = false;
        for (int i = 0; i < t.Length; i++)
        {
            if (t[i] == '"')
                quoted = !quoted;
            else if (!quoted && t[i] == '#' && i + 5 <= t.Length && (i + 5 == t.Length || !Uri.IsHexDigit(t[i + 5]))
                     && ushort.TryParse(t.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort a))
                found = a;
        }
        return found;
    }

    /// <summary>RST n to the target (&amp;0000, &amp;0008 ... &amp;0038).</summary>
    static bool IsRst(string text, ushort target)
    {
        string t = text.Trim().ToLowerInvariant();
        return target <= 0x38 && (target & 7) == 0 && t.StartsWith("rst")
               && int.TryParse(t[3..].Trim().Split(',')[0].TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int n)
               && n == target;
    }

    /// <summary>What the instruction does with the address (null: the address is only a part of another number).</summary>
    static string Kind(string text, string hex)
    {
        string t = text.Trim().ToLowerInvariant();
        string h = hex.ToLowerInvariant();
        int space = t.IndexOf(' ');
        string mnemonic = space < 0 ? t : t[..space];
        string[] ops = space < 0 ? [] : t[(space + 1)..].Split(',');
        for (int i = 0; i < ops.Length; i++)
            ops[i] = ops[i].Trim();
        switch (mnemonic)
        {
            case "rst":
                return "rst";
            case "call":
                return ops.Length > 0 && ops[^1] == h ? "call" : null;
            case "jp" or "jr" or "djnz":
                return ops.Length > 0 && ops[^1] == h ? "jump" : null;
            case "dw":
                return Array.IndexOf(ops, h) >= 0 ? "data" : null;
        }
        for (int i = 0; i < ops.Length; i++)
        {
            if (ops[i] == "(" + h + ")")
                return i == 0 && ops.Length > 1 ? "write" : "read";
            if (ops[i] == h)
                return "address";
        }
        return null;
    }
}
