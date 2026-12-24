// CapriceForever.Core - The message of a breakpoint that traces (DebugBreakpoint.Trace): a text with values between
// braces, computed at each pass: "vies = {PEEK(vies)}, HL = {HL}". A value is written in hexadecimal (&41, &C000:
// 2 or 4 digits), in decimal with ":d" ({B:d}), as a character with ":c" ({A:c}). The expressions are the ones of the
// conditions (BreakpointCondition: registers, PEEK, DEEK, PORT, VAL, names, operators); "[x]" is the byte at the
// address x (a number, a label, a name of the firmware: {[vies]}, {[&BE00]:d}), "[[x]]" the word there ({[[HL]]}).
// An empty message: the registers.
using System;
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Core.Debug;

public sealed class TraceMessage
{
    const string Registers = "A={A} F={F} BC={BC} DE={DE} HL={HL} IX={IX} IY={IY} SP={SP}";

    static readonly HashSet<string> Words = new(StringComparer.OrdinalIgnoreCase) { "AF", "BC", "DE", "HL", "IX", "IY", "SP", "PC", "AF'", "BC'", "DE'", "HL'", "PORT" };
    static readonly HashSet<string> Bytes = new(StringComparer.OrdinalIgnoreCase) { "A", "B", "C", "D", "E", "H", "L", "F", "I", "R", "IXH", "IXL", "IYH", "IYL", "VAL" };

    readonly List<(string Text, BreakpointCondition Value, char Format)> _parts = [];

    TraceMessage()
    {
    }

    /// <summary>Reads a message; null with <paramref name="error"/> when a value cannot be read.</summary>
    public static TraceMessage Parse(string text, Func<string, int?> names, out string error)
    {
        error = null;
        TraceMessage m = new();
        string s = string.IsNullOrWhiteSpace(text) ? Registers : text;
        StringBuilder literal = new();
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '{' && i + 1 < s.Length && s[i + 1] == '{')
            {
                literal.Append('{');
                i += 2;
                continue;
            }
            if (c == '}' && i + 1 < s.Length && s[i + 1] == '}')
            {
                literal.Append('}');
                i += 2;
                continue;
            }
            if (c != '{')
            {
                literal.Append(c);
                i++;
                continue;
            }
            int end = s.IndexOf('}', i + 1);
            if (end < 0)
            {
                error = s[i..];
                return null;
            }
            string expression = s[(i + 1)..end];
            char format = 'x';
            int colon = expression.LastIndexOf(':');
            if (colon > 0 && expression[(colon + 1)..].Trim() is "d" or "c" or "x")
            {
                format = expression[(colon + 1)..].Trim()[0];
                expression = expression[..colon];
            }
            expression = Shorthand(expression.Trim());
            if (format == 'x')
                format = Size(expression);
            BreakpointCondition value = BreakpointCondition.Parse(expression, names, out string e);
            if (value == null)
            {
                error = e;
                return null;
            }
            m._parts.Add((literal.ToString(), null, ' '));
            literal.Clear();
            m._parts.Add((null, value, format));
            i = end + 1;
        }
        if (literal.Length > 0)
            m._parts.Add((literal.ToString(), null, ' '));
        return m;
    }

    /// <summary>"[x]": the byte at the address x (PEEK), "[[x]]": the word (DEEK); x an address, a label, an expression.</summary>
    static string Shorthand(string expression)
    {
        if (expression.StartsWith("[[", StringComparison.Ordinal) && expression.EndsWith("]]", StringComparison.Ordinal))
            return $"DEEK({expression[2..^2]})";
        if (expression.StartsWith('[') && expression.EndsWith(']'))
            return $"PEEK({expression[1..^1]})";
        return expression;
    }

    /// <summary>The digits of a value in hexadecimal: 'w' a 16 bits register or a word (4), 'b' a byte (2), 'x' by the value.</summary>
    static char Size(string expression)
    {
        string e = expression.Replace(" ", "");
        if (Words.Contains(e) || (e.StartsWith("DEEK(", StringComparison.OrdinalIgnoreCase) && e.EndsWith(')') && e.IndexOf(')') == e.Length - 1))
            return 'w';
        if (Bytes.Contains(e) || (e.StartsWith("PEEK(", StringComparison.OrdinalIgnoreCase) && e.EndsWith(')') && e.IndexOf(')') == e.Length - 1))
            return 'b';
        return 'x';
    }

    /// <summary>The message for this context.</summary>
    public string Format(ConditionContext c)
    {
        StringBuilder sb = new();
        foreach ((string text, BreakpointCondition value, char format) in _parts)
        {
            if (value == null)
            {
                sb.Append(text);
                continue;
            }
            int v = value.Evaluate(c);
            sb.Append(format switch
            {
                'd' => v.ToString(System.Globalization.CultureInfo.InvariantCulture),
                'c' => (v & 0x7F) is >= 0x20 and < 0x7F ? ((char)(v & 0x7F)).ToString() : ".",
                'b' => $"&{v & 0xFF:X2}",
                'w' => $"&{v & 0xFFFF:X4}",
                _ => v is >= 0 and <= 0xFF ? $"&{v:X2}" : $"&{v & 0xFFFF:X4}",
            });
        }
        return sb.ToString();
    }
}
