using System;
using System.Collections.Generic;
using System.Text;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

public static partial class DisassemblyAssistant
{
    const int BytesPerDataLine = 8;
    const int WordsPerDataLine = 4;
    const int CharsPerTextLine = 32;
    const int MinText = 6;            // characters for a text found by the assistant
    const int SureText = 12;          // ... without an end (0, or last character + &80)
    const int MinFill = 8;            // the same byte repeated
    const int MaxFill = 0x100;

    /// <summary>
    /// Disassembles <paramref name="count"/> lines from <paramref name="start"/> with the data: the bytes marked by
    /// the user (db, dw, text), and with the automatic comments the texts and the repeated bytes found by the
    /// assistant, and the restarts of the firmware read with their address.
    /// </summary>
    public static List<CpcMachine.DasmLine> Disassemble(Func<ushort, CpcMachine.DasmLine> one, Func<ushort, byte> peek,
        ushort start, int count, DasmOptions options)
    {
        List<CpcMachine.DasmLine> lines = new(count);
        ushort a = start;
        bool inText = false;
        for (int i = 0; i < count; i++)
        {
            CpcMachine.DasmLine line = Line(one, peek, a, options, inText);
            lines.Add(line);
            // a long text goes on over the next lines (its end, even short, stays text)
            inText = line.Text.StartsWith("db   \"", StringComparison.Ordinal) && !line.Text.Contains(",#00", StringComparison.Ordinal)
                     && !line.Text.Contains("+#80", StringComparison.Ordinal) && IsPrintable(peek((ushort)(a + line.Length)));
            a = (ushort)(a + line.Length);
        }
        return lines;
    }

    /// <summary>One line (see the other Disassemble); <paramref name="inText"/>: the line before was a text that goes on.</summary>
    public static CpcMachine.DasmLine Line(Func<ushort, CpcMachine.DasmLine> one, Func<ushort, byte> peek, ushort address,
        DasmOptions options, bool inText = false)
    {
        options ??= DasmOptions.Default;
        // the data marked by the user
        DataDirective? directive = options.Data?.Invoke(address);
        if (directive is DataDirective d && d.Kind != "code" && d.Contains(address))
            return DirectiveLine(peek, address, d);
        // the code coverage: an instruction that ran is code, whatever its bytes look like
        Func<ushort, bool> executed = options.Executed;
        bool ran = executed?.Invoke(address) == true;
        bool forcedCode = (directive is DataDirective c && c.Kind == "code") || ran;
        AssistantOptions assistant = options.Assistant ?? AssistantOptions.All;
        if (options.Automatic && assistant.Texts && !forcedCode)
        {
            int fill = Math.Min(FillRun(peek, address, options.Pc), FirstExecuted(executed, address, MaxFill));
            if (fill >= MinFill)
                return FillLine(peek, address, fill);
            if (TextLine(peek, address, options.Pc, inText) is CpcMachine.DasmLine text && FirstExecuted(executed, address, text.Length) >= text.Length)
                return text;
        }
        CpcMachine.DasmLine line = options.Automatic && assistant.Firmware ? Line(one, peek, address) : one(address);
        // an instruction that would cover the start of one that ran: the bytes before it are data (the
        // disassembly goes on in step with the code that ran)
        if (!ran && executed != null && line.Length > 1)
        {
            int next = FirstExecuted(executed, address, line.Length);
            if (next < line.Length)
                return Data(peek, address, next, "db   " + ByteOperands(peek, address, next));
        }
        return line;
    }

    /// <summary>The first byte after <paramref name="address"/> (1 to <paramref name="length"/> - 1) where an instruction ran; <paramref name="length"/>: none.</summary>
    static int FirstExecuted(Func<ushort, bool> executed, ushort address, int length)
    {
        if (executed == null)
            return length;
        for (int i = 1; i < length && address + i <= 0xFFFF; i++)
            if (executed((ushort)(address + i)))
                return i;
        return length;
    }

    static string ByteOperands(Func<ushort, byte> peek, ushort address, int length)
    {
        List<string> items = [];
        for (int i = 0; i < length; i++)
            items.Add($"#{peek((ushort)(address + i)):X2}");
        return string.Join(",", items);
    }

    static bool IsPrintable(byte b) => b >= 0x20 && b < 0x7F;

    /// <summary>A line of the data of the user: 8 bytes, 4 words or 32 characters (less at the end).</summary>
    static CpcMachine.DasmLine DirectiveLine(Func<ushort, byte> peek, ushort address, DataDirective d)
    {
        int left = d.Length - (ushort)(address - d.Start);
        switch (d.Kind)
        {
            case "dw" when left >= 2:
                {
                    int words = Math.Min(WordsPerDataLine, left / 2);
                    List<string> items = [];
                    for (int i = 0; i < words; i++)
                        items.Add($"#{peek((ushort)(address + 2 * i)) | peek((ushort)(address + 2 * i + 1)) << 8:X4}");
                    return Data(peek, address, words * 2, "dw   " + string.Join(",", items));
                }
            case "text":
                {
                    int n = Math.Min(CharsPerTextLine, left);
                    return Data(peek, address, n, "db   " + TextOperands(peek, address, n, false));
                }
            default:
                {
                    int n = Math.Min(BytesPerDataLine, left);
                    List<string> items = [];
                    for (int i = 0; i < n; i++)
                        items.Add($"#{peek((ushort)(address + i)):X2}");
                    return Data(peek, address, n, "db   " + string.Join(",", items));
                }
        }
    }

    /// <summary>A line of data: its bytes (the first 4 shown) and its text.</summary>
    static CpcMachine.DasmLine Data(Func<ushort, byte> peek, ushort address, int length, string text)
    {
        StringBuilder bytes = new();
        for (int i = 0; i < Math.Min(length, 4); i++)
            bytes.Append(i > 0 ? " " : "").Append(peek((ushort)(address + i)).ToString("X2"));
        if (length > 4)
            bytes.Append('…');
        return new CpcMachine.DasmLine(address, length, bytes.ToString(), text);
    }

    /// <summary>The bytes as a text: "Ready",#0D,#0A ; the last one + &amp;80 when <paramref name="lastHigh"/>.</summary>
    static string TextOperands(Func<ushort, byte> peek, ushort address, int length, bool lastHigh)
    {
        List<string> items = [];
        StringBuilder run = new();
        void Flush()
        {
            if (run.Length > 0)
                items.Add("\"" + run + "\"");
            run.Clear();
        }
        for (int i = 0; i < length; i++)
        {
            byte b = peek((ushort)(address + i));
            if (lastHigh && i == length - 1 && IsPrintable((byte)(b & 0x7F)) && (b & 0x80) != 0)
            {
                Flush();
                items.Add($"\"{(char)(b & 0x7F)}\"+#80");
            }
            else if (IsPrintable(b) && b != (byte)'"')
                run.Append((char)b);
            else
            {
                Flush();
                items.Add($"#{b:X2}");
            }
        }
        Flush();
        return string.Join(",", items);
    }

    /// <summary>The number of times the byte at the address repeats (not over the PC).</summary>
    static int FillRun(Func<ushort, byte> peek, ushort address, ushort? pc)
    {
        byte b = peek(address);
        int n = 1;
        while (n < MaxFill && address + n <= 0xFFFF && peek((ushort)(address + n)) == b)
            n++;
        if (pc is ushort p && (ushort)(p - address) < n)
            return 0;
        return n;
    }

    static CpcMachine.DasmLine FillLine(Func<ushort, byte> peek, ushort address, int length)
    {
        byte b = peek(address);
        return Data(peek, address, length, $"ds   {length},#{b:X2}");
    }

    /// <summary>
    /// A text found by the assistant: at least 6 characters mostly letters (3 different ones at least), ended by 0 or by its last character +
    /// &amp;80 (12 characters: no end needed); <paramref name="inText"/>: the end of a longer text, any length.
    /// </summary>
    static CpcMachine.DasmLine? TextLine(Func<ushort, byte> peek, ushort address, ushort? pc, bool inText)
    {
        int n = 0, letters = 0;
        HashSet<char> distinct = [];
        while (n < 0x100 && address + n <= 0xFFFF && IsPrintable(peek((ushort)(address + n))))
        {
            char ch = (char)peek((ushort)(address + n));
            if (char.IsLetter(ch) || ch == ' ')
                letters++;
            distinct.Add(ch);
            n++;
        }
        if (n == 0)
            return null;
        byte after = address + n <= 0xFFFF ? peek((ushort)(address + n)) : (byte)0xFF;
        bool zero = after == 0;
        bool high = (after & 0x80) != 0 && IsPrintable((byte)(after & 0x7F)) && char.IsLetterOrDigit((char)(after & 0x7F));
        int total = n + (zero || high ? 1 : 0);
        if (!inText)
        {
            bool ended = zero || high;
            // (3 different characters at least: not the bytes of a drawing, "ffffff")
            if (n + (high ? 1 : 0) < MinText || letters * 10 < n * 7 || distinct.Count < 3 || (!ended && n < SureText))
                return null;
        }
        if (pc is ushort p && (ushort)(p - address) < total)
            return null;
        // one line: 32 characters at most (the rest on the next lines), with its end when it is there
        if (n > CharsPerTextLine)
            return Data(peek, address, CharsPerTextLine, "db   " + TextOperands(peek, address, CharsPerTextLine, false));
        return Data(peek, address, total, "db   " + TextOperands(peek, address, total, high));
    }
}
