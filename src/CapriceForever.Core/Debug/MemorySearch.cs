// CapriceForever.Core - The search of Outils > Mémoire: a text or bytes in hexadecimal ("C3 00 BB", ?? = any
// byte), as typed or as a regular expression (.NET). The memory is read as a text of one character per byte (ISO
// 8859-1: byte &41 = 'A'), so a regular expression works on the bytes; in hexadecimal the pairs of digits become
// those characters (\xC3) and the rest stays the syntax of the expression ("3E (01|02) C9", "CD .. BB"). Optionally
// the bit 7 of the bytes is ignored (the texts of the ROMs end with their last character + &80).
using System;
using System.Text;
using System.Text.RegularExpressions;

namespace CapriceForever.Core.Debug;

public static class MemorySearch
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /// <summary>The expression to look for; null with <paramref name="error"/> when it cannot be read.</summary>
    public static Regex Build(string pattern, bool hex, bool regex, bool matchCase, out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(pattern))
        {
            error = "?";
            return null;
        }
        string expression = hex ? HexPattern(pattern, regex, out error) : regex ? pattern : Regex.Escape(pattern);
        if (expression == null)
            return null;
        RegexOptions options = RegexOptions.Singleline | RegexOptions.CultureInvariant;
        // the case is a matter of letters: in hexadecimal the bytes are compared as they are
        if (!matchCase && !hex)
            options |= RegexOptions.IgnoreCase;
        try
        {
            return new Regex(expression, options, Timeout);
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Hexadecimal: each pair of digits becomes its byte, ?? any byte, the spaces separate; with an expression, the
    /// other characters stay its syntax (a quantifier {12} stays a quantifier).
    /// </summary>
    static string HexPattern(string pattern, bool regex, out string error)
    {
        error = null;
        StringBuilder sb = new();
        int i = 0;
        bool inBraces = false;
        while (i < pattern.Length)
        {
            char c = pattern[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            if (c == '?' && i + 1 < pattern.Length && pattern[i + 1] == '?')
            {
                sb.Append('.');
                i += 2;
                continue;
            }
            if (!inBraces && Uri.IsHexDigit(c) && i + 1 < pattern.Length && Uri.IsHexDigit(pattern[i + 1]))
            {
                sb.Append($"\\x{pattern.Substring(i, 2)}");
                i += 2;
                continue;
            }
            if (!regex)
            {
                error = pattern[i..];
                return null;
            }
            inBraces = c == '{' || (inBraces && c != '}');
            sb.Append(c);
            i++;
        }
        if (sb.Length == 0)
        {
            error = "?";
            return null;
        }
        return sb.ToString();
    }

    /// <summary>The memory as a text of one character per byte (bit 7 removed when asked).</summary>
    public static string AsText(byte[] memory, bool ignoreBit7)
    {
        char[] chars = new char[memory.Length];
        for (int i = 0; i < memory.Length; i++)
            chars[i] = (char)(ignoreBit7 ? memory[i] & 0x7F : memory[i]);
        return new string(chars);
    }

    /// <summary>The first match from <paramref name="from"/> (included); null: none.</summary>
    public static (int Index, int Length)? First(string text, Regex regex, int from)
    {
        if (from < 0 || from >= text.Length)
            return from < 0 ? First(text, regex, 0) : null;
        try
        {
            for (Match m = regex.Match(text, from); m.Success; m = Next(text, regex, m))
                if (m.Length > 0)
                    return (m.Index, m.Length);
        }
        catch (RegexMatchTimeoutException)
        {
            // too long: not found
        }
        return null;
    }

    /// <summary>The last match that starts before <paramref name="before"/>; null: none.</summary>
    public static (int Index, int Length)? Last(string text, Regex regex, int before)
    {
        (int, int)? last = null;
        try
        {
            for (Match m = regex.Match(text); m.Success && m.Index < before; m = Next(text, regex, m))
                if (m.Length > 0)
                    last = (m.Index, m.Length);
        }
        catch (RegexMatchTimeoutException)
        {
            // too long: what was found
        }
        return last;
    }

    static Match Next(string text, Regex regex, Match m)
    {
        int at = m.Index + Math.Max(1, m.Length);
        return at <= text.Length ? regex.Match(text, at) : Match.Empty;
    }
}
