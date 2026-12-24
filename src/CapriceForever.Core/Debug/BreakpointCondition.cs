// CapriceForever.Core - The condition of a breakpoint of the debugger: an expression read once (Parse) and computed
// at each stop of the engine (IsTrue). Numbers: &41, #41, $41, 0x41 (hexadecimal), %0101 (binary), 65; registers:
// A F B C D E H L I R IXH IXL IYH IYL AF BC DE HL IX IY SP PC AF' BC' DE' HL'; PORT and VAL (the port reached and
// the byte written or read, the byte at the address for a breakpoint on the memory); PEEK(x), DEEK(x) (a byte, a
// word of the memory seen by the Z80); names (labels, firmware) given by the debugger. Operators, from the weakest:
// OR ||, AND &&, NOT !, = == <> != < <= > >=, | (or bits), ^, & (and bits), + -, - ~ (in front). A space after a &
// that is an operator: "A & &0F" (&0F is a number). The result is true when it is not 0.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CapriceForever.Core.Debug;

public sealed class BreakpointCondition
{
    readonly Func<ConditionContext, int> _eval;

    BreakpointCondition(Func<ConditionContext, int> eval) => _eval = eval;

    /// <summary>The condition is true for this context.</summary>
    public bool IsTrue(ConditionContext c)
    {
        try
        {
            return _eval(c) != 0;
        }
        catch (Exception)
        {
            return true;        // a strange value (division...): better a stop than a miss
        }
    }

    /// <summary>The value of the expression for this context (0 when it cannot be computed).</summary>
    public int Evaluate(ConditionContext c)
    {
        try
        {
            return _eval(c);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Reads a condition; null with <paramref name="error"/> when it cannot be read.</summary>
    public static BreakpointCondition Parse(string text, Func<string, int?> names, out string error)
    {
        error = null;
        try
        {
            Parser p = new(text ?? "", names);
            Func<ConditionContext, int> e = p.Or();
            if (!p.AtEnd)
                throw new FormatException(p.Unexpected());
            return new BreakpointCondition(e);
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    sealed class Parser
    {
        readonly List<string> _tokens = [];
        readonly Func<string, int?> _names;
        int _at;

        public Parser(string text, Func<string, int?> names)
        {
            _names = names;
            Tokenize(text);
            if (_tokens.Count == 0)
                throw new FormatException("?");
        }

        public bool AtEnd => _at >= _tokens.Count;

        public string Unexpected() => AtEnd ? "?" : _tokens[_at];

        string Peek => AtEnd ? null : _tokens[_at];

        bool Take(params string[] ops)
        {
            if (AtEnd)
                return false;
            foreach (string op in ops)
            {
                if (string.Equals(_tokens[_at], op, StringComparison.OrdinalIgnoreCase))
                {
                    _at++;
                    return true;
                }
            }
            return false;
        }

        void Tokenize(string s)
        {
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                int start = i;
                // a number: &41 #41 $41 0x41 %0101 65 (& followed by a hexadecimal digit)
                if ((c is '&' or '#' or '$' && i + 1 < s.Length && Uri.IsHexDigit(s[i + 1])) || char.IsDigit(c)
                    || (c == '%' && i + 1 < s.Length && s[i + 1] is '0' or '1'))
                {
                    i++;
                    while (i < s.Length && char.IsAsciiLetterOrDigit(s[i]))
                        i++;
                }
                else if (char.IsAsciiLetter(c) || c == '_')
                {
                    i++;
                    while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] is '_' or '.'))
                        i++;
                    if (i < s.Length && s[i] == '\'')
                        i++;            // AF' BC' DE' HL'
                }
                else
                {
                    string two = i + 1 < s.Length ? s.Substring(i, 2) : "";
                    i += two is "&&" or "||" or "==" or "!=" or "<>" or "<=" or ">=" ? 2 : 1;
                }
                _tokens.Add(s[start..i]);
            }
        }

        static Func<ConditionContext, int> Bool(Func<ConditionContext, bool> f) => c => f(c) ? 1 : 0;

        public Func<ConditionContext, int> Or()
        {
            Func<ConditionContext, int> left = And();
            while (Take("||", "OR"))
            {
                Func<ConditionContext, int> l = left, r = And();
                left = Bool(c => l(c) != 0 || r(c) != 0);
            }
            return left;
        }

        Func<ConditionContext, int> And()
        {
            Func<ConditionContext, int> left = Not();
            while (Take("&&", "AND"))
            {
                Func<ConditionContext, int> l = left, r = Not();
                left = Bool(c => l(c) != 0 && r(c) != 0);
            }
            return left;
        }

        Func<ConditionContext, int> Not()
        {
            if (Take("!", "NOT"))
            {
                Func<ConditionContext, int> e = Not();
                return Bool(c => e(c) == 0);
            }
            return Compare();
        }

        Func<ConditionContext, int> Compare()
        {
            Func<ConditionContext, int> l = BitOr();
            string op = Peek;
            if (op is "=" or "==" or "<>" or "!=" or "<" or "<=" or ">" or ">=")
            {
                _at++;
                Func<ConditionContext, int> r = BitOr();
                return op switch
                {
                    "=" or "==" => Bool(c => l(c) == r(c)),
                    "<>" or "!=" => Bool(c => l(c) != r(c)),
                    "<" => Bool(c => l(c) < r(c)),
                    "<=" => Bool(c => l(c) <= r(c)),
                    ">" => Bool(c => l(c) > r(c)),
                    _ => Bool(c => l(c) >= r(c)),
                };
            }
            return l;
        }

        Func<ConditionContext, int> BitOr()
        {
            Func<ConditionContext, int> left = BitXor();
            while (Take("|"))
            {
                Func<ConditionContext, int> l = left, r = BitXor();
                left = c => l(c) | r(c);
            }
            return left;
        }

        Func<ConditionContext, int> BitXor()
        {
            Func<ConditionContext, int> left = BitAnd();
            while (Take("^"))
            {
                Func<ConditionContext, int> l = left, r = BitAnd();
                left = c => l(c) ^ r(c);
            }
            return left;
        }

        Func<ConditionContext, int> BitAnd()
        {
            Func<ConditionContext, int> left = Sum();
            while (Take("&"))
            {
                Func<ConditionContext, int> l = left, r = Sum();
                left = c => l(c) & r(c);
            }
            return left;
        }

        Func<ConditionContext, int> Sum()
        {
            Func<ConditionContext, int> left = Unary();
            while (true)
            {
                Func<ConditionContext, int> l = left;
                if (Take("+"))
                {
                    Func<ConditionContext, int> r = Unary();
                    left = c => l(c) + r(c);
                }
                else if (Take("-"))
                {
                    Func<ConditionContext, int> r = Unary();
                    left = c => l(c) - r(c);
                }
                else
                    return left;
            }
        }

        Func<ConditionContext, int> Unary()
        {
            if (Take("-"))
            {
                Func<ConditionContext, int> e = Unary();
                return c => -e(c);
            }
            if (Take("~"))
            {
                Func<ConditionContext, int> e = Unary();
                return c => ~e(c) & 0xFFFF;
            }
            return Primary();
        }

        Func<ConditionContext, int> Primary()
        {
            if (AtEnd)
                throw new FormatException("?");
            if (Take("("))
            {
                Func<ConditionContext, int> e = Or();
                Expect(")");
                return e;
            }
            string t = _tokens[_at++];
            if (TryNumber(t, out int n))
                return _ => n;
            string name = t.ToUpperInvariant();
            if (name is "PEEK" or "DEEK")
            {
                Expect("(");
                Func<ConditionContext, int> a = Or();
                Expect(")");
                if (name == "PEEK")
                    return c => c.Peek((ushort)a(c));
                return c => c.Peek((ushort)a(c)) | c.Peek((ushort)(a(c) + 1)) << 8;
            }
            if (Register(name) is Func<ConditionContext, int> reg)
                return reg;
            if (_names?.Invoke(t) is int value)
                return _ => value;
            throw new FormatException(t);
        }

        void Expect(string token)
        {
            if (!Take(token))
                throw new FormatException(Unexpected());
        }

        static Func<ConditionContext, int> Register(string name) => name switch
        {
            "A" => c => c.Regs.AF >> 8,
            "F" => c => c.Regs.AF & 0xFF,
            "B" => c => c.Regs.BC >> 8,
            "C" => c => c.Regs.BC & 0xFF,
            "D" => c => c.Regs.DE >> 8,
            "E" => c => c.Regs.DE & 0xFF,
            "H" => c => c.Regs.HL >> 8,
            "L" => c => c.Regs.HL & 0xFF,
            "I" => c => c.Regs.I,
            "R" => c => c.Regs.R,
            "IXH" => c => c.Regs.IX >> 8,
            "IXL" => c => c.Regs.IX & 0xFF,
            "IYH" => c => c.Regs.IY >> 8,
            "IYL" => c => c.Regs.IY & 0xFF,
            "AF" => c => c.Regs.AF,
            "BC" => c => c.Regs.BC,
            "DE" => c => c.Regs.DE,
            "HL" => c => c.Regs.HL,
            "IX" => c => c.Regs.IX,
            "IY" => c => c.Regs.IY,
            "SP" => c => c.Regs.SP,
            "PC" => c => c.Regs.PC,
            "AF'" => c => c.Regs.AF2,
            "BC'" => c => c.Regs.BC2,
            "DE'" => c => c.Regs.DE2,
            "HL'" => c => c.Regs.HL2,
            "PORT" => c => c.Port,
            "VAL" or "VALUE" => c => c.Value,
            _ => null,
        };

        static bool TryNumber(string t, out int value)
        {
            value = 0;
            if (t.Length == 0)
                return false;
            if (t[0] is '&' or '#' or '$')
                return int.TryParse(t[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (t[0] == '%')
            {
                foreach (char ch in t[1..])
                {
                    if (ch is not ('0' or '1'))
                        return false;
                    value = value << 1 | (ch - '0');
                }
                return t.Length > 1;
            }
            return char.IsDigit(t[0]) && int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }
    }
}
