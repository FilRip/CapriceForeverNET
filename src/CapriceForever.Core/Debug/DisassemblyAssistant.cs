// CapriceForever.Core - The assistant of the disassembly of the debugger: a small analysis made of rules (not a
// language model), which explains the code shown.
// - The addresses get their names: a CALL / JP to the firmware or to a label of the user shows the name, with the
//   address in hexadecimal after the instruction; the first byte of the screen is SCREEN.
// - The comment of a line tells what is known: the entry of the firmware called, the variable of the system read or
//   written, the place of the screen, the chip reached by an IN / OUT and the meaning of the byte sent (Gate Array:
//   pen, colour, mode and ROMs; CRTC register; ROM selected; PPI; drives), a loop.
// - The registers are followed along the lines (LD BC,&7F00 ... OUT (C),C): from the top of the view, or from their
//   real values at the PC, where the addresses used by (HL), (IX+d), LDIR... are told too.
// - The restarts of the firmware followed by their address (RST &08, &10, &18, &28 of the jumpblocks) are shown as
//   one line with that address, instead of the bytes read as instructions.
// - The data: the bytes marked by the user (db, dw, text) and, with the automatic comments, the texts (ended by 0 or
//   by their last character + &80) and the repeated bytes (ds) are shown as data (DisassemblyAssistant.Data.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

public static partial class DisassemblyAssistant
{
    [GeneratedRegex("#([0-9A-F]{4})\\b")]
    private static partial Regex AddressToken();

    /// <summary>
    /// Disassembles <paramref name="count"/> lines from <paramref name="start"/>; a restart of the firmware that
    /// takes an address after it (RST &amp;08 LOW JUMP, &amp;10 SIDE CALL, &amp;18 FAR CALL, &amp;28 FIRM JUMP:
    /// when the low RAM jumps to the firmware) is one line with its 2 bytes.
    /// </summary>
    public static List<CpcMachine.DasmLine> Disassemble(Func<ushort, CpcMachine.DasmLine> one, Func<ushort, byte> peek,
        ushort start, int count) => Disassemble(one, peek, start, count, DasmOptions.Default);

    /// <summary>One line (see <see cref="Disassemble"/>).</summary>
    public static CpcMachine.DasmLine Line(Func<ushort, CpcMachine.DasmLine> one, Func<ushort, byte> peek, ushort address)
    {
        CpcMachine.DasmLine line = one(address);
        if (line.Length != 1 || !IsInlineRestart(peek(address), peek))
            return line;
        byte lo = peek((ushort)(address + 1)), hi = peek((ushort)(address + 2));
        return new CpcMachine.DasmLine(address, 3, $"{line.Bytes} {lo:X2} {hi:X2}", $"{line.Text},#{hi << 8 | lo:X4}");
    }

    /// <summary>RST &amp;08, &amp;10, &amp;18 or &amp;28 when the restart of the low RAM jumps to the firmware (JP &amp;B9xx-&amp;BAxx).</summary>
    static bool IsInlineRestart(byte opcode, Func<ushort, byte> peek)
    {
        if (opcode is not (0xCF or 0xD7 or 0xDF or 0xEF))
            return false;
        ushort vector = (ushort)(opcode - 0xC7);
        return peek(vector) == 0xC3 && peek((ushort)(vector + 2)) is 0xB9 or 0xBA;
    }

    /// <summary>
    /// The lines with the names of their addresses and their comments. <paramref name="regs"/>: the registers
    /// of the Z80 when the PC is in the lines (its line uses their real values). Without <paramref name="automatic"/>,
    /// only what the user wrote: the names of his labels, the first line of his comment at the target of a jump.
    /// </summary>
    public static List<AnnotatedLine> Annotate(IReadOnlyList<CpcMachine.DasmLine> lines, Func<ushort, byte> peek,
        DebugSymbols symbols, Z80State? regs, bool automatic = true)
    {
        if (!automatic)
            return UserAnnotate(lines, symbols);
        List<AnnotatedLine> result = new(lines.Count);
        Tracker tracker = new();
        foreach (CpcMachine.DasmLine line in lines)
        {
            bool atPc = regs is Z80State pc && pc.PC == line.Address;
            if (atPc)
            {
                Z80State r = regs.Value;
                tracker.Load(r.AF, r.BC, r.DE, r.HL);
            }
            (string mnemonic, List<string> ops) = Split(line.Text);
            List<string> comments = [];
            try
            {
                Explain(line, mnemonic, ops, peek, symbols, tracker, atPc ? regs : null, comments);
            }
            catch (Exception)
            {
                // an odd line: no comment
            }
            result.Add(new AnnotatedLine(Rename(line.Text, symbols), comments.Count == 0 ? null : string.Join(" ; ", comments)));
            tracker.Step(mnemonic, ops);
        }
        return result;
    }

    /// <summary>The lines with only the labels and the comments of the user.</summary>
    static List<AnnotatedLine> UserAnnotate(IReadOnlyList<CpcMachine.DasmLine> lines, DebugSymbols s)
    {
        List<AnnotatedLine> result = new(lines.Count);
        foreach (CpcMachine.DasmLine line in lines)
        {
            string comment = null;
            (string mnemonic, List<string> ops) = Split(line.Text);
            if (mnemonic is "call" or "jp" or "jr" or "djnz" && ops.Count > 0 && !ops[^1].StartsWith('(')
                && TryAddress(ops[^1], out ushort to))
                comment = s.UserComment(to);
            result.Add(new AnnotatedLine(Rename(line.Text, s, userOnly: true), comment));
        }
        return result;
    }

    /// <summary>The names of the addresses in the text of a line: "call TXT_OUTPUT (#BB5A)" (only the labels of the user).</summary>
    static string Rename(string text, DebugSymbols s, bool userOnly = false)
    {
        List<string> replaced = [];
        string renamed = AddressToken().Replace(text, m =>
        {
            ushort address = ushort.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            string name = userOnly ? s.UserLabel(address) : s.NameAt(address);
            if (name == null)
                return m.Value;
            replaced.Add(m.Value);
            return name;
        });
        return replaced.Count == 0 ? text : renamed + " (" + string.Join(", ", replaced) + ")";
    }

    /// <summary>The mnemonic and the operands of a line ("ld   bc,#7F89" -> "ld", ["bc", "#7f89"]).</summary>
    static (string Mnemonic, List<string> Ops) Split(string text)
    {
        string t = text.Trim().ToLowerInvariant();
        int space = t.IndexOf(' ');
        if (space < 0)
            return (t, []);
        List<string> ops = [];
        foreach (string op in t[(space + 1)..].Split(','))
            ops.Add(op.Trim());
        return (t[..space], ops);
    }

    /// <summary>A number of the disassembler: #12, #1234 (hexadecimal) or 12 (decimal).</summary>
    static bool TryNumber(string s, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(s))
            return false;
        if (s[0] == '#')
            return int.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        return char.IsDigit(s[0]) && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>The address of an operand: #1234, (#1234).</summary>
    static bool TryAddress(string op, out ushort address)
    {
        address = 0;
        string s = op.StartsWith('(') && op.EndsWith(')') ? op[1..^1] : op;
        if (s.Length != 5 || !TryNumber(s, out int v))
            return false;
        address = (ushort)v;
        return true;
    }

    static void Explain(CpcMachine.DasmLine line, string mnemonic, List<string> ops, Func<ushort, byte> peek,
        DebugSymbols s, Tracker t, Z80State? regs, List<string> comments)
    {
        string a = ops.Count > 0 ? ops[0] : "", b = ops.Count > 1 ? ops[1] : "";
        switch (mnemonic)
        {
            case "rst" when line.Length == 3:
                comments.Add(InlineRestart(line, peek, s));
                return;
            case "call" or "jp" or "jr" or "djnz":
                {
                    string target = ops.Count > 0 ? ops[^1] : "";
                    if (TryAddress(target, out ushort to) && !target.StartsWith('('))
                    {
                        if (s.FirmwareAt(to) is FirmwareCall call)
                            comments.Add(s.French ? call.French : call.English);
                        else if (s.UserComment(to) is string note)
                            comments.Add(note);
                        if (s.Assistant.Hardware && mnemonic is "jr" or "djnz" && to <= line.Address && line.Address - to < 0x100)
                            comments.Add(s.Text("boucle", "loop"));
                    }
                    else if (s.Assistant.Hardware && target is "(hl)" or "(ix)" or "(iy)" && regs is Z80State r)
                    {
                        ushort to2 = target == "(hl)" ? r.HL : target == "(ix)" ? r.IX : r.IY;
                        comments.Add(s.Text("saut en ", "jump to ") + Named(to2, s));
                    }
                    return;
                }
            case "rst":
                if (TryNumber(a, out int vector) && s.FirmwareAt((ushort)vector) is FirmwareCall restart)
                    comments.Add(restart.Name.Replace('_', ' ') + " : " + (s.French ? restart.French : restart.English));
                return;
            case "out" or "in" or "halt" or "im" or "ldir" or "lddr" or "ldi" or "ldd" when !s.Assistant.Hardware:
                return;
            case "out":
                {
                    if (a == "(c)")
                    {
                        int? value = b == "0" ? 0 : b.Length == 1 ? t.Get(b[0]) : null;
                        if (t.Pair("bc") is int port && DescribePort(port, value, true, t, s) is string d)
                            comments.Add(d);
                    }
                    else if (TryAddress8(a, out int low) && t.Get('a') is int high)
                    {
                        // OUT (n),A: the port is A * 256 + n, the value A
                        if (DescribePort(high << 8 | low, high, true, t, s) is string d)
                            comments.Add(d);
                    }
                    return;
                }
            case "in":
                {
                    if (b == "(c)" && t.Pair("bc") is int port && DescribePort(port, null, false, t, s) is string d)
                        comments.Add(d);
                    else if (TryAddress8(b, out int low) && t.Get('a') is int high && DescribePort(high << 8 | low, null, false, t, s) is string d2)
                        comments.Add(d2);
                    return;
                }
            case "halt":
                comments.Add(s.Text("attend la prochaine interruption", "waits for the next interrupt"));
                return;
            case "im" when a == "2":
                comments.Add(s.Text("interruptions en mode 2 (vecteur en I * 256 + octet du bus)", "interrupt mode 2 (vector at I * 256 + bus byte)"));
                return;
            case "ldir" or "lddr" or "ldi" or "ldd" when regs is Z80State r:
                comments.Add(mnemonic is "ldir" or "lddr"
                    ? s.Text($"copie {r.BC} octets de {Named(r.HL, s)} vers {Named(r.DE, s)}", $"copies {r.BC} bytes from {Named(r.HL, s)} to {Named(r.DE, s)}")
                    : s.Text($"copie un octet de {Named(r.HL, s)} vers {Named(r.DE, s)}", $"copies a byte from {Named(r.HL, s)} to {Named(r.DE, s)}"));
                return;
        }
        // an address in the operands: what it holds (a variable of the system, a place of the screen): a memory
        // operand (#1234), or a value given to a register that points (HL, DE, IX, IY, SP; not BC: a port, a count)
        bool pointer = mnemonic == "ld" && a is "hl" or "de" or "ix" or "iy" or "sp";
        foreach (string op in ops)
        {
            if (TryAddress(op, out ushort address) && (op.StartsWith('(') || pointer) && s.NameAt(address) == null && s.Describe(address) is string d)
                comments.Add(d);
        }
        // at the PC: the memory reached through a register
        if (s.Assistant.Hardware && regs is Z80State pc)
        {
            foreach (string op in ops)
            {
                if (Indirect(op, pc) is ushort at)
                    comments.Add($"{op} = " + Named(at, s));
            }
        }
    }

    /// <summary>An 8-bit port number: (#7F).</summary>
    static bool TryAddress8(string op, out int value)
    {
        value = 0;
        return op.StartsWith('(') && op.EndsWith(')') && op.Length == 5 && TryNumber(op[1..^1], out value);
    }

    /// <summary>The address reached by (HL), (DE), (BC), (IX+d), (IY+d), (SP) with the registers of the PC.</summary>
    static ushort? Indirect(string op, Z80State r)
    {
        switch (op)
        {
            case "(hl)":
                return r.HL;
            case "(de)":
                return r.DE;
            case "(bc)":
                return r.BC;
            case "(sp)":
                return r.SP;
        }
        if (op.Length < 5 || !(op.StartsWith("(ix") || op.StartsWith("(iy")) || !op.EndsWith(')'))
            return null;
        ushort index = op[2] == 'x' ? r.IX : r.IY;
        string d = op[3..^1];
        if (d.Length == 0)
            return index;
        int sign = d[0] == '-' ? -1 : 1;
        if (!TryNumber(d[1..], out int offset))
            return null;
        return (ushort)(index + sign * offset);
    }

    /// <summary>An address with its name, or what it holds: "#C000 (SCREEN)".</summary>
    static string Named(ushort address, DebugSymbols s)
    {
        string name = s.NameAt(address) ?? s.Describe(address);
        return name == null ? $"#{address:X4}" : $"#{address:X4} ({name})";
    }

    /// <summary>A restart of the firmware with its address after it: where it goes.</summary>
    static string InlineRestart(CpcMachine.DasmLine line, Func<ushort, byte> peek, DebugSymbols s)
    {
        byte opcode = peek(line.Address);
        int word = peek((ushort)(line.Address + 1)) | peek((ushort)(line.Address + 2)) << 8;
        switch (opcode)
        {
            case 0xCF:
                {
                    ushort to = (ushort)(word & 0x3FFF);
                    return "LOW JUMP " + s.Text("vers ", "to ") + Named(to, s)
                           + s.Text($", ROM basse {((word & 0x4000) != 0 ? "désactivée" : "active")}, ROM haute {((word & 0x8000) != 0 ? "désactivée" : "active")}",
                                    $", lower ROM {((word & 0x4000) != 0 ? "off" : "on")}, upper ROM {((word & 0x8000) != 0 ? "off" : "on")}");
                }
            case 0xD7:
                return "SIDE CALL " + s.Text("vers ", "to ") + $"#{(word & 0x3FFF) + 0xC000:X4}" + s.Text($" (ROM voisine +{word >> 14})", $" (sideways ROM +{word >> 14})");
            case 0xDF:
                {
                    ushort block = (ushort)word;
                    int to = peek(block) | peek((ushort)(block + 1)) << 8;
                    int rom = peek((ushort)(block + 2));
                    string where = rom switch
                    {
                        0xFC => s.Text("ROM basse et haute", "lower and upper ROM"),
                        0xFD => s.Text("ROM haute seule", "upper ROM only"),
                        0xFE => s.Text("ROM basse seule", "lower ROM only"),
                        0xFF => s.Text("RAM seule", "RAM only"),
                        _ => $"ROM {rom}",
                    };
                    return "FAR CALL " + s.Text("vers ", "to ") + Named((ushort)to, s) + $", {where}" + s.Text($" (bloc en #{block:X4})", $" (block at #{block:X4})");
                }
            default:
                return "FIRM JUMP " + s.Text("vers ", "to ") + Named((ushort)word, s);
        }
    }

    /// <summary>The text of a comment of the user: its lines, ";" in front.</summary>
    public static string CommentLines(string comment, string indent)
    {
        if (string.IsNullOrEmpty(comment))
            return "";
        StringBuilder sb = new();
        foreach (string l in comment.Replace("\r", "").Split('\n'))
            sb.Append(indent).Append("; ").Append(l).Append('\n');
        return sb.ToString();
    }
}
