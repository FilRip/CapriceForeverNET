// CapriceForever.Core - Export of the disassembly of the debugger as a source file (.asm) that can be assembled
// again (RASM, WinAPE, Maxam style: "label:", org, equ, db / dw / ds, run):
// - the lines from the start to the end address, as the debugger shows them (the data marked by the user, and with
//   the automatic comments the texts, the repeated bytes, the restarts of the firmware with their address: "rst #08"
//   then "dw #9B5C");
// - the labels of the user, and a label l_XXXX for each CALL / JP / JR / DJNZ to an instruction of the area that
//   has none; their names in the instructions (the jumps, the addresses of the data...);
// - the names used that are not in the area (firmware entries, labels outside, SCREEN) given by "equ";
// - the comments of the user above their lines, those of the assistant at the end of the lines (automatic comments);
// - "run" with the entry point (its label when it has one).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

public static partial class AsmExport
{
    [GeneratedRegex("#([0-9A-Fa-f]{4})\\b")]
    private static partial Regex AddressToken();

    const string Indent = "        ";

    /// <summary>
    /// The source of the area <paramref name="start"/> - <paramref name="end"/> (included), entry point
    /// <paramref name="entry"/>. <paramref name="labels"/>: the labels of the user; <paramref name="comments"/>: their
    /// comments (all their lines); <paramref name="symbols"/>: the names of the firmware, SCREEN (automatic comments).
    /// </summary>
    public static string Export(Func<ushort, CpcMachine.DasmLine> one, Func<ushort, byte> peek, ushort start, ushort end,
        ushort entry, DasmOptions options, DebugSymbols symbols, IReadOnlyDictionary<ushort, string> labels,
        IReadOnlyDictionary<ushort, string> comments, string title)
    {
        bool automatic = options?.Automatic ?? true;
        List<CpcMachine.DasmLine> lines = Lines(one, peek, start, end, options);
        HashSet<ushort> starts = [.. lines.Select(l => l.Address)];

        // the names: labels of the user, labels of the jumps inside the area, then (automatic) firmware and SCREEN
        Dictionary<ushort, string> names = [];
        foreach (KeyValuePair<ushort, string> p in labels)
            names[p.Key] = p.Value;
        HashSet<string> used = [.. names.Values];
        foreach (CpcMachine.DasmLine l in lines)
        {
            if (JumpTarget(l.Text) is ushort to && starts.Contains(to) && !names.ContainsKey(to))
            {
                string auto = $"l_{to:x4}";
                if (used.Add(auto))
                    names[to] = auto;
            }
        }
        string NameOf(ushort a) => names.TryGetValue(a, out string n) ? n : automatic ? symbols?.NameAt(a) : null;

        // the comments of the assistant (and of the user at the target of a jump)
        List<AnnotatedLine> annotated = DisassemblyAssistant.Annotate(lines, peek, symbols, null, automatic);

        StringBuilder body = new();
        SortedDictionary<string, ushort> outside = new(StringComparer.Ordinal);
        string Rename(string text)
        {
            // the addresses outside the texts between quotes get their names
            string[] parts = text.Split('"');
            for (int i = 0; i < parts.Length; i += 2)
            {
                parts[i] = AddressToken().Replace(parts[i], m =>
                {
                    ushort a = ushort.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    string n = NameOf(a);
                    if (n == null)
                        return m.Value;
                    if (!starts.Contains(a))
                        outside[n] = a;               // not a line of the area: given by equ
                    return n;
                });
            }
            return string.Join("\"", parts);
        }

        for (int i = 0; i < lines.Count; i++)
        {
            CpcMachine.DasmLine l = lines[i];
            // as in the debugger: the label, then the comment of the user, then the instruction
            string label = NameOf(l.Address);
            if (label != null)
            {
                body.Append(label).Append(':');
                if (automatic && !names.ContainsKey(l.Address) && symbols?.FirmwareAt(l.Address) is FirmwareCall call)
                    body.Append("   ; ").Append(symbols.French ? call.French : call.English);
                body.Append('\n');
            }
            if (comments.TryGetValue(l.Address, out string note) && !string.IsNullOrEmpty(note))
                foreach (string c in note.Replace("\r", "").Split('\n'))
                    body.Append(Indent).Append("; ").Append(c).Append('\n');
            string comment = annotated[i].Comment;
            foreach (string instruction in Instructions(l, peek))
            {
                body.Append(Indent).Append(Rename(instruction));
                if (comment != null)
                {
                    body.Append("   ; ").Append(comment);
                    comment = null;
                }
                body.Append('\n');
            }
        }

        StringBuilder sb = new();
        sb.Append("; ").Append(title).Append('\n');
        sb.Append($"; #{start:X4} - #{end:X4}, entry #{entry:X4}\n");
        sb.Append(";\n");
        foreach ((string name, ushort a) in outside.OrderBy(p => p.Value))
            sb.Append(name).Append(' ').Append("equ #").Append(a.ToString("X4")).Append('\n');
        if (outside.Count > 0)
            sb.Append('\n');
        sb.Append(Indent).Append($"org #{start:X4}\n");
        sb.Append(Indent).Append("run ").Append(NameOf(entry) is string e && starts.Contains(entry) ? e : $"#{entry:X4}").Append('\n');
        sb.Append('\n');
        sb.Append(body);
        return sb.ToString();
    }

    /// <summary>The lines of the area (the last one can go past its end).</summary>
    static List<CpcMachine.DasmLine> Lines(Func<ushort, CpcMachine.DasmLine> one, Func<ushort, byte> peek, ushort start,
        ushort end, DasmOptions options)
    {
        List<CpcMachine.DasmLine> lines = [];
        int a = start;
        while (a <= end && lines.Count < 0x10000)
        {
            int left = Math.Min(64, end - a + 1);
            List<CpcMachine.DasmLine> part = DisassemblyAssistant.Disassemble(one, peek, (ushort)a, left, options);
            foreach (CpcMachine.DasmLine l in part)
            {
                if (a > end)
                    break;
                lines.Add(l);
                a += Math.Max(1, l.Length);
            }
        }
        return lines;
    }

    /// <summary>The target of a CALL, JP, JR, DJNZ to an address (not JP (HL)).</summary>
    static ushort? JumpTarget(string text)
    {
        string t = text.Trim().ToLowerInvariant();
        if (!(t.StartsWith("call") || t.StartsWith("jp") || t.StartsWith("jr") || t.StartsWith("djnz")))
            return null;
        Match m = AddressToken().Match(t);
        if (!m.Success || t.Contains('('))
            return null;
        return ushort.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The instructions of a line as an assembler reads them: a restart with its address ("rst #08,#9B5C") is "rst
    /// #08" then "dw #9B5C"; a byte the disassembler does not know (ILLEGAL...) is "db".
    /// </summary>
    static IEnumerable<string> Instructions(CpcMachine.DasmLine l, Func<ushort, byte> peek)
    {
        string text = l.Text.Trim();
        if (text.StartsWith("rst", StringComparison.OrdinalIgnoreCase) && text.Contains(',') && l.Length == 3)
        {
            string[] parts = text.Split(',');
            yield return parts[0].Trim();
            yield return "dw   " + parts[1].Trim();
            yield break;
        }
        if (text.Contains("ILLEGAL", StringComparison.OrdinalIgnoreCase) || text.Length == 0)
        {
            List<string> bytes = [];
            for (int i = 0; i < Math.Max(1, l.Length); i++)
                bytes.Add($"#{peek((ushort)(l.Address + i)):X2}");
            yield return "db   " + string.Join(",", bytes);
            yield break;
        }
        yield return text;
    }
}
