// CapriceForever.Core - Import of a source file (.asm) into the memory, in the style of the export (RASM, WinAPE,
// Maxam: AsmExport): two passes, so that a label can be used before it is defined.
//   org expression          the address of what follows (several: several blocks)
//   name: / .name / name    a label at the start of a line (a name alone, without ':', at the start of the line too)
//   name equ expression     a name (also "name: equ", "name = expression")
//   db / defb / dm / defm   bytes and "texts"; dw / defw words; ds / defs count[,value] bytes repeated
//   run expression          the entry point; end: the end of the source
//   instructions            those of the assembler of the debugger (Z80Assembler), the names replaced by their values
//   ; comment               the lines of comments just above an instruction become its comment in the debugger
// Expressions: numbers (&12, #12, $12, 0x12, 12h, %101, 0b101, decimal, 'A'), names, $ (the address), + - * / % ( ),
// & | ^ << >> (and the unary - ~). Not supported (yet): include, incbin, macros, if, repeat.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CapriceForever.Core.Debug;

public static partial class AsmImport
{
    [GeneratedRegex(@"^(?<label>[A-Za-z_.@][\w.@]*):(?<rest>.*)$")]
    private static partial Regex LabelColon();

    [GeneratedRegex(@"^(?<name>[A-Za-z_.@][\w.@]*):?\s+(?:equ|=)\s+(?<value>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex EquLine();

    [GeneratedRegex(@"^(?<name>[A-Za-z_.@][\w.@]*)\s*=\s*(?<value>.+)$")]
    private static partial Regex AssignLine();

    [GeneratedRegex(@"(?<![\w&#$%.@'])[A-Za-z_.@][\w.@]*(?!')")]
    private static partial Regex Identifier();

    static readonly HashSet<string> Directives = new(StringComparer.OrdinalIgnoreCase)
    {
        "org", "equ", "db", "defb", "dm", "defm", "dw", "defw", "ds", "defs", "run", "end", "nolist", "list",
    };

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "b", "c", "d", "e", "h", "l", "i", "r", "f", "af", "bc", "de", "hl", "sp", "ix", "iy", "ixh", "ixl", "iyh", "iyl",
        "nz", "z", "nc", "po", "pe", "p", "m", "af'",
    };

    /// <summary>Assembles a source; nothing is written (the caller writes the chunks when there is no error).</summary>
    public static AsmImportResult Assemble(string source)
    {
        string[] lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        Dictionary<string, int> symbols = new(StringComparer.OrdinalIgnoreCase);
        // pass 1: the addresses of the labels (the names not known yet count as the address of the line)
        Run(lines, symbols, null);
        // pass 2: the bytes, with all the names
        AsmImportResult result = new();
        Run(lines, symbols, result);
        return result;
    }

    /// <summary>One pass over the lines: <paramref name="result"/> null for the first one (the symbols only).</summary>
    static void Run(string[] lines, Dictionary<string, int> symbols, AsmImportResult result)
    {
        bool final = result != null;
        int address = 0;
        List<byte> chunk = [];
        int chunkStart = 0;
        List<string> pendingComment = [];

        void Flush()
        {
            if (final && chunk.Count > 0)
                result.Chunks.Add(((ushort)chunkStart, chunk.ToArray()));
            chunk.Clear();
            chunkStart = address;
        }
        void Emit(byte[] bytes, string comment)
        {
            if (bytes.Length == 0)
                return;
            if (final && comment != null && !result.Comments.ContainsKey((ushort)address))
                result.Comments[(ushort)address] = comment;
            chunk.AddRange(bytes);
            address = (address + bytes.Length) & 0xFFFF;
        }
        void Error(int i, string message)
        {
            if (final)
                result.Errors.Add(new AsmImportError(i + 1, lines[i].Trim(), message));
        }

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            (string code, string comment) = SplitComment(raw);
            string text = code.Trim();
            if (text.Length == 0)
            {
                // a line of comment alone: for the next instruction; an empty line ends it
                if (comment != null && raw.TrimStart().StartsWith(';'))
                    pendingComment.Add(comment);
                else
                    pendingComment.Clear();
                continue;
            }
            try
            {
                // name equ value, name = value
                Match equ = EquLine().Match(text);
                if (!equ.Success)
                    equ = AssignLine().Match(text);
                if (equ.Success)
                {
                    int v = Evaluate(equ.Groups["value"].Value, symbols, address, final);
                    Define(symbols, equ.Groups["name"].Value, v);
                    pendingComment.Clear();
                    continue;
                }
                // label: (a name alone at the start of the line, without ':', too)
                string label = null;
                Match lc = LabelColon().Match(text);
                if (lc.Success)
                {
                    label = lc.Groups["label"].Value;
                    text = lc.Groups["rest"].Value.Trim();
                }
                else if (!char.IsWhiteSpace(raw[0]) && raw[0] != ';')
                {
                    string first = text.Split((char[])[' ', '\t'], 2)[0];
                    if (!Directives.Contains(first) && !IsMnemonic(first))
                    {
                        label = first;
                        text = text[first.Length..].Trim();
                    }
                }
                if (label != null)
                {
                    Define(symbols, label, address);
                    if (final && !label.StartsWith('.') && DebugAnnotations.IsValidLabel(label) && !result.Labels.ContainsKey((ushort)address))
                        result.Labels[(ushort)address] = label;
                    // "name: equ value" written after the label
                    Match after = Regex.Match(text, @"^(?:equ|=)\s+(.+)$", RegexOptions.IgnoreCase);
                    if (after.Success)
                    {
                        symbols[label] = Evaluate(after.Groups[1].Value, symbols, address, final);
                        if (final)
                            result.Labels.Remove((ushort)address);
                        continue;
                    }
                    if (text.Length == 0)
                        continue;
                }
                string mnemonic = text.Split((char[])[' ', '\t'], 2)[0].ToLowerInvariant();
                string args = text.Length > mnemonic.Length ? text[mnemonic.Length..].Trim() : "";
                string note = pendingComment.Count > 0 ? string.Join('\n', pendingComment) : null;
                pendingComment.Clear();
                switch (mnemonic)
                {
                    case "org":
                        Flush();
                        address = Evaluate(args, symbols, address, final) & 0xFFFF;
                        chunkStart = address;
                        continue;
                    case "run":
                        if (final)
                            result.Entry = (ushort)Evaluate(args, symbols, address, final);
                        continue;
                    case "end":
                        i = lines.Length;
                        continue;
                    case "list":
                    case "nolist":
                        continue;
                    case "db":
                    case "defb":
                    case "dm":
                    case "defm":
                        Emit(Bytes(args, symbols, address, final, words: false), note);
                        continue;
                    case "dw":
                    case "defw":
                        Emit(Bytes(args, symbols, address, final, words: true), note);
                        continue;
                    case "ds":
                    case "defs":
                        {
                            string[] parts = SplitArgs(args);
                            int count = Evaluate(parts[0], symbols, address, final);
                            int fill = parts.Length > 1 ? Evaluate(parts[1], symbols, address, final) : 0;
                            if (count < 0 || count > 0x10000)
                                throw new Z80AssemblerException(Lang.F("AsmImport.InvalidCount", count));
                            Emit([.. Enumerable.Repeat((byte)fill, count)], note);
                            continue;
                        }
                }
                // an instruction: the names replaced by their values, then the assembler of the debugger
                string instruction = Substitute(text, symbols, address, final);
                Emit(Z80Assembler.Assemble(instruction, (ushort)address), note);
            }
            catch (Z80AssemblerException ex)
            {
                Error(i, ex.Message);
                // pass 1: the size of an instruction not understood is not known; pass 2 shows the error
            }
        }
        Flush();
    }

    /// <summary>A name gets its value (pass 2 meets the labels of pass 1 again: their final values).</summary>
    static void Define(Dictionary<string, int> symbols, string name, int value) => symbols[name] = value;

    static bool IsMnemonic(string word) => Z80Assembler.IsMnemonic(word);

    /// <summary>The code and the comment of a line (";" outside the quotes).</summary>
    static (string Code, string Comment) SplitComment(string line)
    {
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote != '\0')
            {
                if (c == quote)
                    quote = '\0';
                continue;
            }
            if (c == '"' || (c == '\'' && i + 2 < line.Length && line[i + 2] == '\''))
                quote = c;
            else if (c == ';')
                return (line[..i], line[(i + 1)..].Trim());
        }
        return (line, null);
    }

    /// <summary>The arguments separated by commas outside the quotes and the parentheses.</summary>
    static string[] SplitArgs(string args)
    {
        List<string> parts = [];
        StringBuilder sb = new();
        char quote = '\0';
        int depth = 0;
        foreach (char c in args)
        {
            if (quote != '\0')
            {
                sb.Append(c);
                if (c == quote)
                    quote = '\0';
                continue;
            }
            if (c == '"')
                quote = c;
            if (c == '(')
                depth++;
            if (c == ')')
                depth--;
            if (c == ',' && depth == 0)
            {
                parts.Add(sb.ToString().Trim());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        parts.Add(sb.ToString().Trim());
        return [.. parts];
    }

    static byte[] Bytes(string args, Dictionary<string, int> symbols, int address, bool final, bool words)
    {
        List<byte> bytes = [];
        foreach (string item in SplitArgs(args))
        {
            if (item.Length == 0)
                continue;
            if (item.Length >= 2 && item[0] == '"' && item[^1] == '"')
            {
                if (words)
                    throw new Z80AssemblerException(Lang.T("Z80Assembler.DwDoesNotAcceptText"));
                foreach (char ch in item[1..^1])
                    bytes.Add((byte)ch);
                continue;
            }
            int v = Evaluate(item, symbols, address, final);
            bytes.Add((byte)v);
            if (words)
                bytes.Add((byte)(v >> 8));
        }
        return [.. bytes];
    }

    /// <summary>
    /// An instruction with its names replaced by their values (&amp;XXXX), and its expressions between the operands
    /// computed when they need more than + and - (the assembler of the debugger does those).
    /// </summary>
    static string Substitute(string text, Dictionary<string, int> symbols, int address, bool final)
    {
        int space = text.IndexOfAny([' ', '\t']);
        if (space < 0)
            return text;
        string mnemonic = text[..space];
        // each operand that is an expression (or an expression between parentheses: an address) gets its value;
        // the others (registers, (ix+d), conditions) keep their text, their names replaced below
        string[] parts = SplitArgs(text[space..]);
        for (int k = 0; k < parts.Length; k++)
        {
            string op = parts[k];
            bool paren = op.Length > 2 && op[0] == '(' && op[^1] == ')';
            string inner = paren ? op[1..^1] : op;
            if (inner.Length == 0 || char.IsAsciiLetter(inner[0]) && Reserved.Contains(inner.Split((char[])['+', '-', ' '], 2)[0].Trim()))
                continue;
            try
            {
                int v = Evaluate(inner, symbols, address, final);
                string value = v < 0 ? v.ToString(CultureInfo.InvariantCulture) : "&" + (v & 0xFFFF).ToString("X4");
                parts[k] = paren ? "(" + value + ")" : value;
            }
            catch (Z80AssemblerException)
            {
                // not an expression alone: its names replaced one by one
            }
        }
        string operands = " " + string.Join(",", parts);
        string replaced = Identifier().Replace(operands, m =>
        {
            string name = m.Value;
            if (Reserved.Contains(name))
                return name;
            if (symbols.TryGetValue(name, out int v))
                return "&" + (v & 0xFFFF).ToString("X4");
            if (final)
                throw new Z80AssemblerException(Lang.F("AsmImport.UnknownName", name));
            return "&" + (address & 0xFFFF).ToString("X4");      // pass 1: not known yet
        });
        return mnemonic + replaced;
    }

    // ------------------------------------------------------------------ expressions
    /// <summary>The value of an expression; a name not known: an error in pass 2, the address in pass 1.</summary>
    public static int Evaluate(string expression, IReadOnlyDictionary<string, int> symbols, int address, bool final = true)
    {
        Parser p = new(expression, symbols, address, final);
        int v = p.Or();
        p.SkipSpaces();
        if (!p.AtEnd)
            throw new Z80AssemblerException(Lang.F("AsmImport.InvalidExpression", expression.Trim()));
        return v;
    }

    sealed class Parser(string text, IReadOnlyDictionary<string, int> symbols, int address, bool final)
    {
        int _pos;

        public bool AtEnd => _pos >= text.Length;

        public void SkipSpaces()
        {
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos]))
                _pos++;
        }

        bool Take(string op)
        {
            SkipSpaces();
            if (string.CompareOrdinal(text, _pos, op, 0, op.Length) != 0)
                return false;
            _pos += op.Length;
            return true;
        }

        public int Or()
        {
            int v = Xor();
            while (Take("|"))
                v |= Xor();
            return v;
        }

        int Xor()
        {
            int v = And();
            while (Take("^"))
                v ^= And();
            return v;
        }

        int And()
        {
            int v = Shift();
            // "&" is also the start of a hexadecimal number: an operator only after a value, followed by a space or "("
            while (true)
            {
                SkipSpaces();
                if (_pos < text.Length && text[_pos] == '&' && (_pos + 1 >= text.Length || !Uri.IsHexDigit(text[_pos + 1])))
                {
                    _pos++;
                    v &= Shift();
                }
                else
                    return v;
            }
        }

        int Shift()
        {
            int v = Sum();
            while (true)
            {
                if (Take("<<"))
                    v <<= Sum();
                else if (Take(">>"))
                    v >>= Sum();
                else
                    return v;
            }
        }

        int Sum()
        {
            int v = Product();
            while (true)
            {
                if (Take("+"))
                    v += Product();
                else if (Take("-"))
                    v -= Product();
                else
                    return v;
            }
        }

        int Product()
        {
            int v = Unary();
            while (true)
            {
                if (Take("*"))
                    v *= Unary();
                else if (Take("/"))
                {
                    int d = Unary();
                    if (d == 0)
                        throw new Z80AssemblerException(Lang.T("AsmImport.DivisionByZero"));
                    v /= d;
                }
                else if (Take("%") )
                {
                    int d = Unary();
                    if (d == 0)
                        throw new Z80AssemblerException(Lang.T("AsmImport.DivisionByZero"));
                    v %= d;
                }
                else
                    return v;
            }
        }

        int Unary()
        {
            if (Take("-"))
                return -Unary();
            if (Take("+"))
                return Unary();
            if (Take("~"))
                return ~Unary();
            return Primary();
        }

        int Primary()
        {
            SkipSpaces();
            if (Take("("))
            {
                int v = Or();
                if (!Take(")"))
                    throw new Z80AssemblerException(Lang.F("AsmImport.InvalidExpression", text.Trim()));
                return v;
            }
            if (_pos >= text.Length)
                throw new Z80AssemblerException(Lang.F("AsmImport.InvalidExpression", text.Trim()));
            char c = text[_pos];
            // 'A'
            if (c == '\'' && _pos + 2 < text.Length && text[_pos + 2] == '\'')
            {
                _pos += 3;
                return text[_pos - 2];
            }
            // $ alone: the address; &12, #12, $12: hexadecimal; %101: binary
            if ((c == '&' || c == '#' || c == '$') && _pos + 1 < text.Length && Uri.IsHexDigit(text[_pos + 1]))
            {
                int start = ++_pos;
                while (_pos < text.Length && Uri.IsHexDigit(text[_pos]))
                    _pos++;
                return int.Parse(text[start.._pos], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            if (c == '$')
            {
                _pos++;
                return address;
            }
            if (c == '%' && _pos + 1 < text.Length && (text[_pos + 1] == '0' || text[_pos + 1] == '1'))
            {
                int start = ++_pos;
                while (_pos < text.Length && (text[_pos] == '0' || text[_pos] == '1'))
                    _pos++;
                return Convert.ToInt32(text[start.._pos], 2);
            }
            if (char.IsAsciiDigit(c))
            {
                int start = _pos;
                while (_pos < text.Length && char.IsAsciiLetterOrDigit(text[_pos]))
                    _pos++;
                string t = text[start.._pos].ToLowerInvariant();
                try
                {
                    if (t.StartsWith("0x"))
                        return int.Parse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    if (t.StartsWith("0b") && t.Length > 2 && t[2..].All(ch => ch is '0' or '1'))
                        return Convert.ToInt32(t[2..], 2);
                    if (t.EndsWith('h'))
                        return int.Parse(t[..^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    if (t.EndsWith('b') && t[..^1].All(ch => ch is '0' or '1'))
                        return Convert.ToInt32(t[..^1], 2);
                    return int.Parse(t, NumberStyles.Integer, CultureInfo.InvariantCulture);
                }
                catch (FormatException)
                {
                    throw new Z80AssemblerException(Lang.F("Z80Assembler.InvalidNumber", t));
                }
            }
            if (char.IsAsciiLetter(c) || c == '_' || c == '.' || c == '@')
            {
                int start = _pos;
                while (_pos < text.Length && (char.IsAsciiLetterOrDigit(text[_pos]) || text[_pos] is '_' or '.' or '@'))
                    _pos++;
                string name = text[start.._pos];
                if (symbols.TryGetValue(name, out int v))
                    return v;
                if (final)
                    throw new Z80AssemblerException(Lang.F("AsmImport.UnknownName", name));
                return address;
            }
            throw new Z80AssemblerException(Lang.F("AsmImport.InvalidExpression", text.Trim()));
        }
    }
}
