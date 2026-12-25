// CapriceForever.Core - Locomotive BASIC seen from the memory of the CPC (Outils > Débogueur BASIC): the program in
// memory as text (the BASIC tab of the Code explorer of Caprice Forever: tokens from ManageDsk by Ludovic Deplanque),
// the variables, the DEF FNs and the arrays with their values, the free memory and the line being run.
//
// Memory of BASIC (BASIC 1.0 of the 464 / BASIC 1.1 of the 664, 6128 and Plus), from low to high:
// program (lines from &0170: length, number, tokens, 0; a length of 0 ends it), variables and DEF FNs, arrays,
// free memory, strings, HIMEM. The pointers (BASIC 1.1 / 1.0):
//   &AE64 / &AE81  byte before the program        &AE66 / &AE83  end of the program
//   &AE68 / &AE85  variables and DEF FNs          &AE6A / &AE87  arrays
//   &AE6C / &AE89  free memory                    &B071 / &B08D  end of the free memory (strings below HIMEM)
//   &AE5E / &AE7B  HIMEM                          &AE1D / &AE36  number of the line being run (address of the
//                                                                field "number" of the line in the program)
// A variable: link (2 bytes), name (upper case, bit 7 on the last letter), type (&01 integer, &02 string, &04 real;
// &41, &42, &44 for a DEF FN), value (2 bytes, a string descriptor: length + address, 5 bytes for a real, the address
// of the definition for a DEF FN). An array: the same header, then the size of what follows (2 bytes), the number of
// dimensions, the number of elements of each dimension (last dimension first), the elements (first subscript
// varying fastest).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public static class BasicInspector
{
    const int MaxArrayElements = 2000;

    // Code from ManageDsk by Ludovic Deplanque (TFormCodeExplorer of Caprice Forever)
    static readonly string[] Tokens =
    [
        /* 0x80 */ "AFTER", "AUTO", "BORDER", "CALL", "CAT", "CHAIN", "CLEAR", "CLG",
        /* 0x88 */ "CLOSEIN", "CLOSEOUT", "CLS", "CONT", "DATA", "DEF", "DEFINT", "DEFREAL",
        /* 0x90 */ "DEFSTR", "DEG", "DELETE", "DIM", "DRAW", "DRAWR", "EDIT", "ELSE",
        /* 0x98 */ "END", "ENT", "ENV", "ERASE", "ERROR", "EVERY", "FOR", "GOSUB",
        /* 0xA0 */ "GOTO", "IF", "INK", "INPUT", "KEY", "LET", "LINE", "LIST",
        /* 0xA8 */ "LOAD", "LOCATE", "MEMORY", "MERGE", "MID$", "MODE", "MOVE", "MOVER",
        /* 0xB0 */ "NEXT", "NEW", "ON", "ON BREAK", "ON ERROR GOTO", "SQ", "OPENIN", "OPENOUT",
        /* 0xB8 */ "ORIGIN", "OUT", "PAPER", "PEN", "PLOT", "PLOTR", "POKE", "PRINT",
        /* 0xC0 */ "'", "RAD", "RANDOMIZE", "READ", "RELEASE", "REM", "RENUM", "RESTORE",
        /* 0xC8 */ "RESUME", "RETURN", "RUN", "SAVE", "SOUND", "SPEED", "STOP", "SYMBOL",
        /* 0xD0 */ "TAG", "TAGOFF", "TROFF", "TRON", "WAIT", "WEND", "WHILE", "WIDTH",
        /* 0xD8 */ "WINDOW", "WRITE", "ZONE", "DI", "EI", "FILL", "GRAPHICS", "MASK",
        /* 0xE0 */ "FRAME", "CURSOR", "#E2", "ERL", "FN", "SPC", "STEP", "SWAP",
        /* 0xE8 */ "#E8", "#E9", "TAB", "THEN", "TO", "USING", ">", "=",
        /* 0xF0 */ ">=", "<", "<>", "<=", "+", "-", "*", "/",
        /* 0xF8 */ "^", "\\", "AND", "MOD", "OR", "XOR", "NOT", "#FF",
    ];

    static readonly string[] Functions = BuildFunctions();

    static string[] BuildFunctions()
    {
        string[] f = new string[0x80];
        string[] a = ["ABS", "ASC", "ATN", "CHR$", "CINT", "COS", "CREAL", "EXP", "FIX", "FRE", "INKEY", "INP", "INT", "JOY", "LEN", "LOG",
                       "LOG10", "LOWER$", "PEEK", "REMAIN", "SGN", "SIN", "SPACE$", "SQ", "SQR", "STR$", "TAN", "UNT", "UPPER$", "VAL"];
        Array.Copy(a, f, a.Length);
        string[] b = ["EOF", "ERR", "HIMEM", "INKEY$", "PI", "RND", "TIME", "XPOS", "YPOS", "DERR"];
        Array.Copy(b, 0, f, 0x40, b.Length);
        string[] c = ["", "BIN$", "DEC$", "HEX$", "INSTR", "LEFT$", "MAX", "MIN", "POS", "RIGHT$", "ROUND", "STRING$", "TEST", "TESTR", "COPYCHR$", "VPOS"];
        Array.Copy(c, 0, f, 0x70, c.Length);
        return f;
    }

    static readonly HashSet<string> Keywords = BuildKeywords();

    static HashSet<string> BuildKeywords()
    {
        HashSet<string> k = new(StringComparer.Ordinal);
        foreach (string t in Tokens.Concat(Functions))
            if (!string.IsNullOrEmpty(t) && char.IsLetter(t[0]))
                foreach (string w in t.Split(' '))
                    k.Add(w);
        return k;
    }

    /// <summary>A word of BASIC (instruction, function or operator in letters: PRINT, CHR$, AND...), upper case.</summary>
    public static bool IsKeyword(string word) => Keywords.Contains(word);

    // tokens followed by a space (when not followed by the end of the line, ':', ' ', '"' or '-')
    static readonly HashSet<int> Instructions =
    [
        0x80, 0x81, 0x82, 0x83, 0x85, 0x8c, 0x8d, 0x8e, 0x8f, 0x90, 0x92, 0x93, 0x94, 0x95, 0x96, 0x99, 0x9a, 0x9b, 0x9c, 0x9d,
        0x9e, 0x9f, 0xa0, 0xa1, 0xa2, 0xa3, 0xa4, 0xa5, 0xa6, 0xa7, 0xa9, 0xaa, 0xad, 0xae, 0xaf, 0xb0, 0xb2, 0xb3, 0xb4, 0xb5,
        0xb9, 0xba, 0xbb, 0xbc, 0xbd, 0xbe, 0xbf, 0xc2, 0xc3, 0xc4, 0xc6, 0xc7, 0xc8, 0xca, 0xcb, 0xcc, 0xcd, 0xcf, 0xd0, 0xd1,
        0xd4, 0xd6, 0xd9, 0xda, 0xfb, 0xfe,
    ];
    // tokens with a space before and after
    static readonly HashSet<int> Addons = [0x97, 0xe6, 0xeb, 0xec, 0xfa, 0xfc, 0xfd];

    /// <summary>A character of the CPC as text (language of the keyboard).</summary>
    public static string Char(byte c, BasicCharset charset)
    {
        if (charset == BasicCharset.French)
            switch (c)
            {
                case (byte)'{':
                    return "é";
                case (byte)'}':
                    return "è";
                case (byte)'@':
                    return "à";
                case (byte)'\\':
                    return "ç";
                case (byte)'|':
                    return "ù";
            }
        if (charset == BasicCharset.Spanish)
            switch (c)
            {
                case 0xA1:
                    return "Ñ";
                case 0xAB:
                    return "ñ";
                case 0xA3:
                    return "Pt";
            }
        if (c >= 0x20 && c < 0x7F)
            return ((char)c).ToString();
        return $"\\x{c:X2}";
    }

    /// <summary>A real of BASIC (5 bytes) as BASIC writes it.</summary>
    public static double ToDouble(byte b0, byte b1, byte b2, byte b3, byte exp)
    {
        if (exp == 0)
            return 0;
        long mantissa = (long)(b3 & 0x7F) << 24 | (long)b2 << 16 | (long)b1 << 8 | b0;
        double v = (1.0 + mantissa / 2147483648.0) * Math.Pow(2, exp - 129);
        return (b3 & 0x80) != 0 ? -v : v;
    }

    public static string FormatReal(double v)
    {
        if (v == 0)
            return "0";
        string s = v.ToString("G9", CultureInfo.InvariantCulture);
        if (s.Contains('E'))
        {
            // 1.5E+10 → 1.5E+10 ; 1E-05 → 1E-05 as BASIC
            int e = s.IndexOf('E');
            string mant = s[..e], expPart = s[(e + 1)..];
            int ex = int.Parse(expPart, CultureInfo.InvariantCulture);
            s = mant + "E" + (ex < 0 ? "-" : "+") + Math.Abs(ex).ToString("00");
        }
        return s;
    }

    /// <summary>The lines of the program from &amp;0170 (at most <paramref name="maxLines"/>).</summary>
    public static List<BasicLine> ListProgram(Func<int, byte> peek, BasicCharset charset, int start = 0x0170, int maxLines = 10000)
    {
        List<BasicLine> lines = [];
        int address = start;
        int W(int a) => peek(a & 0xFFFF) | peek((a + 1) & 0xFFFF) << 8;
        while (lines.Count < maxLines && address < 0xFFF0)
        {
            int length = W(address);
            if (length == 0)
                break;
            int number = W(address + 2);
            string text;
            try
            {
                text = DecodeLine(peek, address + 4, address + length, charset);
            }
            catch (Exception)
            {
                text = "?";
            }
            lines.Add(new BasicLine(number, address, number.ToString(CultureInfo.InvariantCulture) + " " + text));
            if (length < 5)
                break;                    // not a program
            address += length;
        }
        return lines;
    }

    /// <summary>One line of BASIC from its first token (<paramref name="end"/>: start of the next line).</summary>
    public static string DecodeLine(Func<int, byte> peek, int address, int end, BasicCharset charset)
    {
        StringBuilder sb = new();
        int W(int a) => peek(a & 0xFFFF) | peek((a + 1) & 0xFFFF) << 8;
        byte prev = 0;
        bool inString = false, inRem = false;
        int guard = 0;
        while (address < end && guard++ < 1024)
        {
            byte t = peek(address++ & 0xFFFF);
            // the 0 of the end of the line, also after a string without its closing quote (LOAD "file)
            if (t == 0 && (!inString || address >= end))
                break;
            byte next = peek(address & 0xFFFF);
            if (inString)
            {
                if (t == 0x22)
                    inString = false;
                sb.Append(t == 0x22 ? "\"" : Char(t, charset));
            }
            else if (inRem)
            {
                if (t == 0x01)
                {
                    inRem = false;
                    sb.Append(':');
                }
                else
                    sb.Append(Char(t, charset));
            }
            else if (t == 0x7C)
            {
                // RSX: |, offset, name (bit 7 on the last letter)
                sb.Append(Char(t, charset));
                address++;
                for (int i = 0; i < 40; i++)
                {
                    byte c = peek(address++ & 0xFFFF);
                    sb.Append(Char((byte)(c & 0x7F), charset));
                    if ((c & 0x80) != 0)
                        break;
                }
            }
            else if (t >= 0x23 && t <= 0x7F)
                sb.Append(Char(t, charset));
            else if (t == 0xFF)
            {
                byte f = peek(address++ & 0xFFFF);
                sb.Append(f < 0x80 && !string.IsNullOrEmpty(Functions[f]) ? Functions[f] : $"\\xFF\\x{f:X2}");
                t = f;
            }
            else
                switch (t)
                {
                    case 0x01:
                        if (next == 0xC0)
                        {
                        }                          // :' → '
                        else if (next == 0x97)
                            sb.Append(' ');         // :ELSE → ELSE
                        else
                            sb.Append(':');
                        break;
                    case 0x02:
                    case 0x03:
                    case 0x04:
                    case 0x0B:
                    case 0x0C:
                    case 0x0D:
                        {
                            // variable: offset (2 bytes), name (bit 7 on the last letter)
                            address += 2;
                            for (int i = 0; i < 40; i++)
                            {
                                byte c = peek(address++ & 0xFFFF);
                                sb.Append(Char((byte)(c & 0x7F), charset));
                                if ((c & 0x80) != 0)
                                    break;
                            }
                            if (t == 0x02)
                                sb.Append('%');
                            else if (t == 0x03)
                                sb.Append('$');
                            else if (t == 0x04)
                                sb.Append('!');
                            break;
                        }
                    case >= 0x0E and <= 0x18:
                        sb.Append(t - 0x0E);
                        break;
                    case 0x19:
                        sb.Append(peek(address++ & 0xFFFF));
                        break;
                    case 0x1A:
                    case 0x1E:
                        sb.Append(W(address));
                        address += 2;
                        break;
                    case 0x1B:
                        {
                            int v = W(address);
                            address += 2;
                            sb.Append("&X").Append(v == 0 ? "0" : Convert.ToString(v, 2));
                            break;
                        }
                    case 0x1C:
                        sb.Append('&').Append(W(address).ToString("X"));
                        address += 2;
                        break;
                    case 0x1D:
                        {
                            // line number replaced by the address of the line once run (points to the byte before the line)
                            int a = W(address);
                            address += 2;
                            sb.Append(W(a + 3));
                            break;
                        }
                    case 0x1F:
                        {
                            double v = ToDouble(peek(address & 0xFFFF), peek((address + 1) & 0xFFFF), peek((address + 2) & 0xFFFF),
                                peek((address + 3) & 0xFFFF), peek((address + 4) & 0xFFFF));
                            address += 5;
                            sb.Append(FormatReal(v));
                            break;
                        }
                    case 0x20:
                        sb.Append(' ');
                        break;
                    case 0x21:
                        sb.Append('!');
                        break;
                    case 0x22:
                        inString = true;
                        sb.Append('"');
                        break;
                    case 0xC0:
                    case 0xC5:
                        inRem = true;
                        sb.Append(Tokens[t - 0x80]);
                        break;
                    default:
                        if (t >= 0x80)
                        {
                            string word = Tokens[t - 0x80];
                            if (Addons.Contains(t))
                            {
                                if (prev is not (0x01 or 0x20 or 0x29))
                                    sb.Append(' ');
                                sb.Append(word);
                                if (next is not (0x00 or 0x01 or 0x20 or 0xF5 or 0x28))
                                    sb.Append(' ');
                            }
                            else if (Instructions.Contains(t))
                            {
                                sb.Append(word);
                                if (next is not (0x00 or 0x01 or 0x20 or 0x22 or 0xF5))
                                    sb.Append(' ');
                            }
                            else
                                sb.Append(word);
                        }
                        else
                            sb.Append($"\\x{t:X2}");
                        break;
                }
            prev = t;
        }
        return sb.ToString();
    }

    /// <summary>State of BASIC in memory (<paramref name="basic10"/>: BASIC 1.0 of the CPC 464).</summary>
    public static BasicSnapshot Read(Func<int, byte> peek, bool basic10, BasicCharset charset)
    {
        int W(int a) => peek(a & 0xFFFF) | peek((a + 1) & 0xFFFF) << 8;
        int lineField = W(basic10 ? 0xAE36 : 0xAE1D);
        BasicSnapshot snap = new()
        {
            Basic10 = basic10,
            ProgramStart = W(basic10 ? 0xAE81 : 0xAE64) + 1,
            ProgramEnd = W(basic10 ? 0xAE83 : 0xAE66),
            VariablesStart = W(basic10 ? 0xAE85 : 0xAE68),
            ArraysStart = W(basic10 ? 0xAE87 : 0xAE6A),
            FreeStart = W(basic10 ? 0xAE89 : 0xAE6C),
            FreeEnd = W(basic10 ? 0xB08D : 0xB071),
            Himem = W(basic10 ? 0xAE7B : 0xAE5E),
        };
        // the line being run: the pointer is inside the program
        if (lineField >= snap.ProgramStart + 2 && lineField < snap.ProgramEnd)
            snap = With(snap, W(lineField), lineField - 2);
        if (snap.VariablesStart < snap.ProgramStart || snap.ArraysStart < snap.VariablesStart || snap.FreeStart < snap.ArraysStart
            || snap.FreeStart > 0xC000)
        {
            snap.Error = Lang.T("BasicInspector.BASICPointersAreNotValidBASICNot");
            return snap;
        }
        try
        {
            ReadVariables(peek, snap, charset);
            ReadArrays(peek, snap, charset);
        }
        catch (Exception ex)
        {
            snap.Error = ex.Message;
        }
        return snap;
    }

    static BasicSnapshot With(BasicSnapshot s, int line, int lineAddress) => new()
    {
        Basic10 = s.Basic10,
        ProgramStart = s.ProgramStart,
        ProgramEnd = s.ProgramEnd,
        VariablesStart = s.VariablesStart,
        ArraysStart = s.ArraysStart,
        FreeStart = s.FreeStart,
        FreeEnd = s.FreeEnd,
        Himem = s.Himem,
        CurrentLine = line,
        CurrentLineAddress = lineAddress,
    };

    static (string Name, int Next) ReadName(Func<int, byte> peek, int address, BasicCharset charset)
    {
        StringBuilder sb = new();
        for (int i = 0; i < 41; i++)
        {
            byte c = peek(address++ & 0xFFFF);
            sb.Append(Char((byte)(c & 0x7F), charset));
            if ((c & 0x80) != 0)
                break;
        }
        return (sb.ToString(), address);
    }

    static string Suffix(int type) => (type & 0x07) switch { 1 => "%", 2 => "$", _ => "" };   // a real: no suffix (A = A!)
    static string TypeName(int type) => (type & 0x07) switch { 1 => Lang.T("BasicInspector.Integer"), 2 => Lang.T("BasicInspector.String"), 4 => Lang.T("BasicInspector.Real"), _ => Lang.F("CdtViewer.Type2", type) };

    /// <summary>A number from 0 to 255 also as its character (65 → 'A'), when it is printable.</summary>
    static string WithChar(double v, string text, BasicCharset charset)
    {
        if (v < 32 || v > 255 || v != Math.Floor(v))
            return text;
        byte b = (byte)v;
        string c = Char(b, charset);
        return c.StartsWith("\\x", StringComparison.Ordinal) || b == 0x7F ? text : $"{text}  ('{c}')";
    }

    static string Value(Func<int, byte> peek, int type, int a, BasicCharset charset)
    {
        switch (type & 0x07)
        {
            case 1:
                {
                    short v = (short)(peek(a) | peek(a + 1) << 8);
                    return WithChar(v, v.ToString(CultureInfo.InvariantCulture), charset);
                }
            case 2:
                {
                    int len = peek(a), addr = peek(a + 1) | peek(a + 2) << 8;
                    StringBuilder sb = new("\"");
                    for (int i = 0; i < len; i++)
                        sb.Append(Char(peek((addr + i) & 0xFFFF), charset));
                    return sb.Append('"').ToString();
                }
            case 4:
                {
                    double v = ToDouble(peek(a), peek(a + 1), peek(a + 2), peek(a + 3), peek(a + 4));
                    return WithChar(v, FormatReal(v), charset);
                }
            default:
                return "?";
        }
    }

    static int ValueSize(int type) => (type & 0x07) switch { 1 => 2, 2 => 3, 4 => 5, _ => 0 };

    static void ReadVariables(Func<int, byte> peek, BasicSnapshot snap, BasicCharset charset)
    {
        int a = snap.VariablesStart;
        List<BasicLine> lines = (List<BasicLine>)null;
        while (a < snap.ArraysStart && snap.Variables.Count < 5000)
        {
            int entry = a;
            (string name, int next) = ReadName(peek, a + 2, charset);
            int type = peek(next & 0xFFFF);
            a = next + 1;
            if ((type & 0x40) != 0)
            {
                // DEF FN: address of its definition in the program
                int def = peek(a) | peek(a + 1) << 8;
                a += 2;
                lines ??= ListProgram(peek, charset, snap.ProgramStart);
                int line = -1;
                foreach (BasicLine l in lines)
                    if (l.Address <= def)
                        line = l.Number;
                    else
                        break;
                snap.Variables.Add(new BasicVariable("FN " + name + Suffix(type), "DEF FN " + TypeName(type),
                    line >= 0 ? Lang.F("BasicInspector.DefinedLine", line) : Lang.F("BasicInspector.Defined", def), entry));
                continue;
            }
            int size = ValueSize(type);
            if (size == 0)
                throw new InvalidOperationException(Lang.F("BasicInspector.UnknownVariableType", entry, type));
            snap.Variables.Add(new BasicVariable(name + Suffix(type), TypeName(type), Value(peek, type, a, charset), entry));
            a += size;
        }
    }

    static void ReadArrays(Func<int, byte> peek, BasicSnapshot snap, BasicCharset charset)
    {
        int a = snap.ArraysStart;
        while (a < snap.FreeStart && snap.Arrays.Count < 1000)
        {
            int entry = a;
            (string name, int next) = ReadName(peek, a + 2, charset);
            int type = peek(next & 0xFFFF);
            int size = peek(next + 1) | peek(next + 2) << 8;
            int dimsCount = peek(next + 3);
            int p = next + 4;
            int[] stored = new int[dimsCount];
            for (int i = 0; i < dimsCount; i++)
            {
                stored[i] = peek(p) | peek(p + 1) << 8;
                p += 2;
            }
            int[] dims = new int[dimsCount];               // in the order of the DIM: stored last first
            for (int i = 0; i < dimsCount; i++)
                dims[i] = stored[dimsCount - 1 - i];
            int elemSize = ValueSize(type);
            if (elemSize == 0 || dimsCount == 0)
                throw new InvalidOperationException(Lang.F("BasicInspector.UnknownArrayType", entry, type));
            long count = 1;
            foreach (int d in dims)
                count *= Math.Max(1, d);
            List<(string, string)> elements = [];
            int[] index = new int[dimsCount];
            for (long e = 0; e < count && e < MaxArrayElements; e++)
            {
                // first subscript varying fastest
                long r = e;
                for (int i = 0; i < dimsCount; i++)
                {
                    index[i] = (int)(r % dims[i]);
                    r /= dims[i];
                }
                elements.Add((string.Join(",", index), Value(peek, type, (int)(p + e * elemSize), charset)));
            }
            snap.Arrays.Add(new BasicArray(name + Suffix(type), TypeName(type), dims, entry, size, elements, count > MaxArrayElements));
            a = next + 3 + size;
        }
    }
}
