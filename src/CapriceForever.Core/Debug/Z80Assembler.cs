// CapriceForever.Core - One-line Z80 assembler for the debugger.
// The instruction table is built from the disassembler of the original (z80dasm): every instruction it can show
// can be typed back, with the same syntax (documented and undocumented: sll, ixh, in 0,(c)...).
// Numbers: &1234, #1234, $1234, 0x1234, 1234h (hexadecimal), 1234 (decimal), 'A' (character).
// Directives: db / defb (bytes and "text"), dw / defw (words).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CapriceForever.Core.Debug;

public static unsafe class Z80Assembler
{
    enum Slot
    {
        N,
        NN,
        E,
        D
    }

    /// <summary>Instruction form: opcode bytes, then the operand slots (offset in the instruction).</summary>
    sealed record Template(string Text, byte[] Bytes, (Slot Kind, int Offset)[] Slots);

    static Dictionary<string, Template> _table;
    static readonly object _lock = new();

    // ------------------------------------------------------------------ table
    static byte[] _dasmBuffer = new byte[8];

    static byte ReadBuffer(tNativeCPC* cpc, uint address) => _dasmBuffer[(address - 0x8000) & 7];

    static (string Text, int Length) Dasm(byte[] bytes)
    {
        Array.Clear(_dasmBuffer);
        bytes.CopyTo(_dasmBuffer, 0);
        TZ80dasmParam p = default;
        p.NativeCPC = (tNativeCPC*)0x1;            // only tested for null by z80dasm
        p.ReadFunction = &ReadBuffer;
        p.DummyZ80 = 1;
        uint next = Native.Z80dasmDecodeInstruction(0x8000, &p);
        string text = Marshal.PtrToStringAnsi((nint)p.Instruction) ?? "";
        return (Normalize(text), (int)(next - 0x8000));
    }

    /// <summary>Lower case, one space after the mnemonic, no spaces around the commas.</summary>
    static string Normalize(string text)
    {
        text = Regex.Replace(text.Trim().ToLowerInvariant(), @"\s+", " ");
        text = Regex.Replace(text, @"\s*,\s*", ",");
        text = Regex.Replace(text, @"\(\s*", "(");
        text = Regex.Replace(text, @"\s*\)", ")");
        text = Regex.Replace(text, @"\s*([+-])\s*", "$1");
        return text;
    }

    static readonly Regex NumberToken = new(@"[+-]?#[0-9a-f]+");

    static void Build()
    {
        Dictionary<string, Template> table = [];
        byte[][] probes = [[0x12, 0x34, 0x00, 0x00], [0x56, 0x78, 0x00, 0x00]];

        void Add(byte[] opcode, int operandStart, bool ddcb)
        {
            List<(string Text, int Length, byte[] Ops)> texts = [];
            foreach (byte[] ops in probes)
            {
                byte[] bytes;
                if (ddcb)
                    bytes = [opcode[0], 0xCB, ops[0], opcode[1], 0, 0];
                else
                    bytes = [.. opcode, .. ops];
                (string t, int l) = Dasm(bytes);
                texts.Add((t, l, ops));
            }
            string a = texts[0].Text, b = texts[1].Text;
            if (a.Contains("illegal") || a.Length == 0)
                return;
            int length = texts[0].Length;
            List<string> ta = NumberToken.Matches(a).Select(m => m.Value).ToList();
            List<string> tb = NumberToken.Matches(b).Select(m => m.Value).ToList();
            if (ta.Count != tb.Count)
                return;
            List<(Slot, int)> slots = [];
            StringBuilder template = new();
            int last = 0;
            MatchCollection matches = NumberToken.Matches(a);
            for (int i = 0; i < matches.Count; i++)
            {
                Match m = matches[i];
                template.Append(a, last, m.Index - last);
                last = m.Index + m.Length;
                if (ta[i] == tb[i])
                {
                    template.Append(m.Value);
                    continue;
                }      // constant (rst #38...)
                bool signed = m.Value[0] is '+' or '-';
                int value = int.Parse(m.Value.TrimStart('+', '-').TrimStart('#'), NumberStyles.HexNumber);
                if (m.Value[0] == '-')
                    value = -value;
                byte[] ops = texts[0].Ops;
                if (ddcb)
                {
                    slots.Add((Slot.D, 2));
                    template.Append("{d}");
                }
                else if (signed)
                {
                    int k = Array.FindIndex(ops, o => (sbyte)o == value);
                    slots.Add((Slot.D, operandStart + k));
                    template.Append("{d}");
                }
                else if (value == (ops[0] | ops[1] << 8))
                {
                    slots.Add((Slot.NN, operandStart));
                    template.Append("{v}");
                }
                else if (value == ((0x8000 + length + (sbyte)ops[0]) & 0xFFFF))
                {
                    slots.Add((Slot.E, operandStart));
                    template.Append("{v}");
                }
                else
                {
                    int k = Array.IndexOf(ops, (byte)value);
                    if (k < 0)
                        return;
                    slots.Add((Slot.N, operandStart + k));
                    template.Append("{v}");
                }
            }
            template.Append(a, last, a.Length - last);
            string key = template.ToString();
            // the shortest encoding wins (an instruction behind a useless DD/FD prefix is not taken)
            if (!table.TryGetValue(key, out Template existing) || existing.Bytes.Length > length)
            {
                byte[] encoding = new byte[length];
                if (ddcb)
                {
                    encoding[0] = opcode[0];
                    encoding[1] = 0xCB;
                    encoding[3] = opcode[1];
                }
                else
                    Array.Copy(opcode, encoding, opcode.Length);
                table[key] = new Template(a, encoding, slots.ToArray());
            }
        }

        for (int op = 0; op < 256; op++)
        {
            byte o = (byte)op;
            if (o is 0xCB or 0xED or 0xDD or 0xFD)
                continue;
            Add([o], 1, false);
        }
        for (int op = 0; op < 256; op++)
            Add([0xCB, (byte)op], 2, false);
        for (int op = 0; op < 256; op++)
            Add([0xED, (byte)op], 2, false);
        foreach (byte prefix in new byte[] { 0xDD, 0xFD })
        {
            for (int op = 0; op < 256; op++)
            {
                if (op is 0xCB or 0xED or 0xDD or 0xFD)
                    continue;
                Add([prefix, (byte)op], 2, false);
            }
            for (int op = 0; op < 256; op++)
                Add([prefix, (byte)op], 0, true);
        }
        _table = table;
    }

    static Dictionary<string, Template> Table
    {
        get
        {
            lock (_lock)
                if (_table == null)
                    Build();
            return _table;
        }
    }

    /// <summary>Number of instruction forms known (for the tests).</summary>
    public static int Count => Table.Count;

    static HashSet<string> _mnemonics;

    /// <summary>The word is a mnemonic of the Z80 (ld, call, jr...) or a data directive (db, dw).</summary>
    public static bool IsMnemonic(string word)
    {
        if (_mnemonics == null)
        {
            HashSet<string> set = new(StringComparer.OrdinalIgnoreCase) { "db", "defb", "dm", "defm", "dw", "defw" };
            foreach (string key in Table.Keys)
                set.Add(key.Split(' ', 2)[0]);
            _mnemonics = set;
        }
        return word != null && _mnemonics.Contains(word);
    }

    // ------------------------------------------------------------------ numbers
    static readonly Regex InputNumber = new(@"(?<![a-z0-9_'])((?<=[ ,(])-)?(&[0-9a-f]+|#[0-9a-f]+|\$[0-9a-f]+|0x[0-9a-f]+|[0-9][0-9a-f]*h|[0-9]+|'.')(?![0-9a-z_])");

    static bool TryParseNumber(string token, out int value)
    {
        value = 0;
        string t = token;
        if (t.StartsWith("-") && t.Length > 1)
        {
            if (!TryParseNumber(t[1..], out int positive))
                return false;
            value = -positive;
            return true;
        }
        try
        {
            if (t.Length == 3 && t[0] == '\'' && t[2] == '\'')
            {
                value = t[1];
                return true;
            }
            if (t.StartsWith("&") || t.StartsWith("#") || t.StartsWith("$"))
            {
                value = int.Parse(t[1..], NumberStyles.HexNumber);
                return true;
            }
            if (t.StartsWith("0x"))
            {
                value = int.Parse(t[2..], NumberStyles.HexNumber);
                return true;
            }
            if (t.EndsWith("h"))
            {
                value = int.Parse(t[..^1], NumberStyles.HexNumber);
                return true;
            }
            value = int.Parse(t, CultureInfo.InvariantCulture);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ assembly
    /// <summary>
    /// Assembles one instruction (or a db/dw directive) at <paramref name="address"/>.
    /// Throws a <see cref="Z80AssemblerException"/> with a message in French when it cannot.
    /// </summary>
    public static byte[] Assemble(string line, ushort address)
    {
        string source = line;
        int comment = source.IndexOf(';');
        if (comment >= 0)
            source = source[..comment];
        if (string.IsNullOrWhiteSpace(source))
            throw new Z80AssemblerException(Lang.T("Z80Assembler.EmptyInstruction"));

        Match directive = Regex.Match(source.Trim(), @"^(db|defb|dm|defm|dw|defw)\s+(.+)$", RegexOptions.IgnoreCase);
        if (directive.Success)
            return Data(directive.Groups[1].Value.ToLowerInvariant(), directive.Groups[2].Value);

        // character constants ('A') before the conversion to lower case; $ = address of the instruction
        source = Regex.Replace(source, @"'(.)'", m => ((int)m.Groups[1].Value[0]).ToString(CultureInfo.InvariantCulture));
        source = Regex.Replace(source, @"\$(?![0-9a-fA-F])", "&" + address.ToString("X4"));
        // simple additions / subtractions of numbers ($-2, &C000+80...)
        const string num = @"(?:&[0-9a-fA-F]+|#[0-9a-fA-F]+|0[xX][0-9a-fA-F]+|[0-9][0-9a-fA-F]*[hH]|[0-9]+)";
        Regex arithmetic = new($@"(?<![\w&#])({num})\s*([+-])\s*({num})(?![\w])");
        for (int guard = 0; guard < 8; guard++)
        {
            Match m = arithmetic.Match(source);
            if (!m.Success)
                break;
            if (!TryParseNumber(m.Groups[1].Value.ToLowerInvariant(), out int x) || !TryParseNumber(m.Groups[3].Value.ToLowerInvariant(), out int y))
                break;
            int r = m.Groups[2].Value == "+" ? x + y : x - y;
            source = source[..m.Index] + (r < 0 ? r.ToString(CultureInfo.InvariantCulture) : "&" + r.ToString("X")) + source[(m.Index + m.Length)..];
        }
        string text = Normalize(source);
        // aliases
        text = Regex.Replace(text, @"^ex af,af'?$", "ex af,af'");
        text = Regex.Replace(text, @"^jp \(?(hl|ix|iy)\)?$", "jp ($1)");
        if (Table.TryGetValue(text, out Template exact))
            return (byte[])exact.Bytes.Clone();

        // (ix+d) / (iy-d) / (ix) -> {d}
        int? displacement = null;
        text = Regex.Replace(text, @"\((ix|iy)(?:([+-])([^)]+))?\)", m =>
        {
            int d = 0;
            if (m.Groups[2].Success)
            {
                if (!TryParseNumber(m.Groups[3].Value, out d))
                    throw new Z80AssemblerException(Lang.F("Z80Assembler.InvalidOffset", m.Groups[3].Value));
                if (m.Groups[2].Value == "-")
                    d = -d;
            }
            if (d < -128 || d > 127)
                throw new Z80AssemblerException(Lang.F("Z80Assembler.OffsetOutRange128127", d));
            displacement = d;
            return $"({m.Groups[1].Value}{{d}})";
        });

        // numbers: each one may be an operand ({v}) or a constant of the instruction (rst #38, im 1, bit 3...)
        List<Match> numbers = InputNumber.Matches(text).Cast<Match>().ToList();
        List<int> values = [];
        foreach (Match n in numbers)
        {
            if (!TryParseNumber(n.Value, out int v))
                throw new Z80AssemblerException(Lang.F("Z80Assembler.InvalidNumber", n.Value));
            values.Add(v);
        }
        if (numbers.Count > 3)
            throw new Z80AssemblerException(Lang.T("Z80Assembler.TooManyNumbersInstruction"));

        int combos = 1;
        for (int i = 0; i < numbers.Count; i++)
            combos *= 4;
        for (int c = 0; c < combos; c++)
        {
            StringBuilder sb = new();
            List<int> operands = [];
            int last = 0, code = c;
            for (int i = 0; i < numbers.Count; i++)
            {
                Match n = numbers[i];
                sb.Append(text, last, n.Index - last);
                last = n.Index + n.Length;
                int choice = code % 4;
                code /= 4;
                int v = values[i];
                switch (choice)
                {
                    case 0:
                        sb.Append("{v}");
                        operands.Add(v);
                        break;
                    case 1:
                        sb.Append(v.ToString(CultureInfo.InvariantCulture));
                        break;
                    case 2:
                        sb.Append('#').Append((v & 0xFF).ToString("x2"));
                        if (v > 0xFF || v < 0)
                            sb.Append('!');
                        break;
                    default:
                        sb.Append('#').Append((v & 0xFFFF).ToString("x4"));
                        break;
                }
            }
            sb.Append(text, last, text.Length - last);
            if (Table.TryGetValue(sb.ToString(), out Template t))
                return Encode(t, operands, displacement, address);
        }
        throw new Z80AssemblerException(Lang.F("Z80Assembler.UnknownInstruction", source.Trim()));
    }

    static byte[] Encode(Template t, List<int> operands, int? displacement, ushort address)
    {
        byte[] bytes = (byte[])t.Bytes.Clone();
        int o = 0;
        foreach ((Slot kind, int offset) in t.Slots)
        {
            switch (kind)
            {
                case Slot.D:
                    bytes[offset] = (byte)(sbyte)(displacement ?? 0);
                    break;
                case Slot.N:
                    {
                        int v = operands[o++];
                        if (v < -128 || v > 255)
                            throw new Z80AssemblerException(Lang.F("Z80Assembler.8BitValueOutRange", v));
                        bytes[offset] = (byte)v;
                        break;
                    }
                case Slot.NN:
                    {
                        int v = operands[o++];
                        if (v < -32768 || v > 0xFFFF)
                            throw new Z80AssemblerException(Lang.F("Z80Assembler.16BitValueOutRange", v));
                        bytes[offset] = (byte)v;
                        bytes[offset + 1] = (byte)(v >> 8);
                        break;
                    }
                case Slot.E:
                    {
                        int target = operands[o++];
                        int jump = target - (address + bytes.Length);
                        if (jump < -128 || jump > 127)
                            throw new Z80AssemblerException(Lang.F("Z80Assembler.RelativeJumpTooFarBytesAway128127", target & 0xFFFF, jump));
                        bytes[offset] = (byte)(sbyte)jump;
                        break;
                    }
            }
        }
        return bytes;
    }

    /// <summary>db "texte",#12,13 / dw #1234,label-free values.</summary>
    static byte[] Data(string directive, string args)
    {
        List<byte> bytes = [];
        bool words = directive is "dw" or "defw";
        foreach (Match m in Regex.Matches(args, "\"([^\"]*)\"|'([^']{2,})'|([^,]+)"))
        {
            string item = m.Value.Trim();
            if (item.Length == 0)
                continue;
            if (m.Groups[1].Success || m.Groups[2].Success)
            {
                if (words)
                    throw new Z80AssemblerException(Lang.T("Z80Assembler.DwDoesNotAcceptText"));
                foreach (char ch in m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
                    bytes.Add((byte)ch);
                continue;
            }
            if (!TryParseNumber(item.ToLowerInvariant(), out int v))
                throw new Z80AssemblerException(Lang.F("Z80Assembler.InvalidValue", item));
            if (words)
            {
                bytes.Add((byte)v);
                bytes.Add((byte)(v >> 8));
            }
            else
            {
                if (v < -128 || v > 255)
                    throw new Z80AssemblerException(Lang.F("Z80Assembler.8BitValueOutRange", v));
                bytes.Add((byte)v);
            }
        }
        if (bytes.Count == 0)
            throw new Z80AssemblerException(Lang.T("Z80Assembler.NoData"));
        return [.. bytes];
    }

    /// <summary>
    /// Self test: every instruction form, disassembled with sample operands, must assemble back to the same bytes.
    /// Returns the list of failures (empty when everything is right).
    /// </summary>
    public static List<string> SelfTest()
    {
        List<string> failures = [];
        Random rnd = new(1);
        foreach ((string key, Template t) in Table)
        {
            for (int k = 0; k < 3; k++)
            {
                byte[] bytes = (byte[])t.Bytes.Clone();
                foreach ((Slot kind, int offset) in t.Slots)
                {
                    bytes[offset] = (byte)rnd.Next(256);
                    if (kind == Slot.NN)
                        bytes[offset + 1] = (byte)rnd.Next(256);
                }
                (string text, int length) = Dasm(t.Bytes.Length >= 4 && t.Bytes[1] == 0xCB && t.Bytes[0] is 0xDD or 0xFD
                    ? [.. bytes, .. new byte[2]] : [.. bytes, .. new byte[4]]);
                try
                {
                    byte[] back = Assemble(text, 0x8000);
                    if (!back.SequenceEqual(bytes.Take(length)))
                        failures.Add($"{text} : {Hex(bytes.Take(length))} -> {Hex(back)}");
                }
                catch (Z80AssemblerException ex)
                {
                    failures.Add($"{text} : {ex.Message}");
                }
            }
        }
        return failures;
    }

    static string Hex(IEnumerable<byte> b) => string.Join(" ", b.Select(x => x.ToString("X2")));
}
