// CapriceForever.Core - The files of the symbols of the assistant of the debugger, in the folder "symbols" next to
// the program (or built in when they are not there: Android, iOS, RetroArch): firmware.txt (the entries of the
// firmware: address | NAME | French | English | 664+) and system_variables.txt (the variables of the system:
// address 664/6128 | address 464 | size | French | English). The columns are separated by " | " (a bar between
// spaces: a bar against a word, as |TAPE, is text); the lines starting with ; are comments. The user changes them to
// make the assistant his own: they are read again when the debugger opens (Reload).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CapriceForever.Core.Debug;

public static class SymbolFiles
{
    public const string FirmwareFile = "firmware.txt";
    public const string VariablesFile = "system_variables.txt";
    const string Separator = " | ";

    /// <summary>Folder of the files: "symbols" next to the program.</summary>
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "symbols");

    sealed class Data
    {
        public List<FirmwareCall> Firmware = [];
        public Dictionary<ushort, FirmwareCall> FirmwareByAddress = [];
        public List<SystemVariable> Variables = [];
        public List<string> Errors = [];
    }

    static Data s_data;

    static Data Current => s_data ??= Load();

    /// <summary>The entries of the firmware, in the order of the file.</summary>
    public static IReadOnlyList<FirmwareCall> Firmware => Current.Firmware;

    /// <summary>The entry of the firmware at an address (null: none).</summary>
    public static FirmwareCall? FirmwareAt(ushort address) => Current.FirmwareByAddress.TryGetValue(address, out FirmwareCall c) ? c : null;

    /// <summary>The variables of the system, in the order of the file.</summary>
    public static IReadOnlyList<SystemVariable> Variables => Current.Variables;

    /// <summary>The lines that could not be read at the last loading ("firmware.txt, line 12: ...").</summary>
    public static IReadOnlyList<string> Errors => Current.Errors;

    /// <summary>Reads the files again (the user may have changed them).</summary>
    public static void Reload() => s_data = Load();

    static Data Load()
    {
        Data d = new();
        int line = 0;
        foreach (string text in Lines(FirmwareFile))
        {
            line++;
            if (Skip(text))
                continue;
            if (ParseFirmware(text) is FirmwareCall c)
            {
                if (d.FirmwareByAddress.ContainsKey(c.Address))
                    d.Firmware.RemoveAll(x => x.Address == c.Address);
                d.Firmware.Add(c);
                d.FirmwareByAddress[c.Address] = c;
            }
            else
                d.Errors.Add($"{FirmwareFile}, {line} : {text.Trim()}");
        }
        line = 0;
        foreach (string text in Lines(VariablesFile))
        {
            line++;
            if (Skip(text))
                continue;
            if (ParseVariable(text) is SystemVariable v)
                d.Variables.Add(v);
            else
                d.Errors.Add($"{VariablesFile}, {line} : {text.Trim()}");
        }
        return d;
    }

    static bool Skip(string text)
    {
        string t = text.Trim();
        return t.Length == 0 || t.StartsWith(';');
    }

    /// <summary>The lines of a file of the folder, or of the one built in.</summary>
    static string[] Lines(string file)
    {
        try
        {
            string path = Folder == null ? null : Path.Combine(Folder, file);
            if (path != null && File.Exists(path))
                return File.ReadAllLines(path);
        }
        catch (Exception)
        {
            // unreadable: the file built in
        }
        using Stream stream = typeof(SymbolFiles).Assembly.GetManifestResourceStream("Symbols." + file);
        if (stream == null)
            return [];
        using StreamReader reader = new(stream);
        return reader.ReadToEnd().Replace("\r", "").Split('\n');
    }

    /// <summary>The columns of a line (a tab also separates them).</summary>
    static string[] Columns(string text)
    {
        string[] parts = text.Replace("\t", Separator).Split(Separator);
        for (int i = 0; i < parts.Length; i++)
            parts[i] = parts[i].Trim();
        return parts;
    }

    /// <summary>"&amp;B900 | KL_U_ROM_ENABLE | française | English | 664+".</summary>
    static FirmwareCall? ParseFirmware(string text)
    {
        string[] c = Columns(text);
        if (c.Length < 3 || !TryNumber(c[0], out int address) || address > 0xFFFF || !IsName(c[1]))
            return null;
        string french = c[2];
        string english = c.Length > 3 && c[3].Length > 0 ? c[3] : french;
        bool not464 = c.Length > 4 && c[4].Equals("664+", StringComparison.OrdinalIgnoreCase);
        return new FirmwareCall((ushort)address, c[1], french, english, not464);
    }

    /// <summary>"&amp;A701 | &amp;A701 | 1 | française | English" (- : not on that machine).</summary>
    static SystemVariable? ParseVariable(string text)
    {
        string[] c = Columns(text);
        if (c.Length < 4 || !TryAddress(c[0], out int a6128) || !TryAddress(c[1], out int a464) || (a6128 == 0 && a464 == 0)
            || !TryNumber(c[2], out int size) || size < 1 || size > 0x10000)
            return null;
        string french = c[3];
        string english = c.Length > 4 && c[4].Length > 0 ? c[4] : french;
        return new SystemVariable((ushort)a6128, (ushort)a464, size, french, english);
    }

    static bool TryAddress(string s, out int value)
    {
        value = 0;
        return s == "-" || (TryNumber(s, out value) && value <= 0xFFFF);
    }

    /// <summary>A number: &amp;1F, #1F, $1F, 0x1F (hexadecimal) or 31 (decimal).</summary>
    static bool TryNumber(string s, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(s))
            return false;
        string hex = s[0] is '&' or '#' or '$' ? s[1..] : s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s[2..] : null;
        return hex != null
            ? hex.Length > 0 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)
            : int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    static bool IsName(string s)
    {
        if (s.Length == 0 || char.IsDigit(s[0]))
            return false;
        foreach (char ch in s)
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '_')
                return false;
        return true;
    }
}
