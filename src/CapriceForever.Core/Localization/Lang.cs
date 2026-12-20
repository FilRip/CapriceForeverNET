// Languages of the application: every text of the interface (and the messages of the engine) is read from a file
// languages/<code>.ini next to the program, one per language (fr.ini, en.ini, de.ini, es.ini...), by its key:
// Lang.T("Main.File"). The files are built into this DLL too (Android, or a folder deleted): a file of the folder
// replaces the built-in one, a new file adds a language. A key missing from a language is taken in French, then
// shown as it is.
//
// Format of the files (UTF-8):
//   [Language]
//   Name=English          name shown in File > Language
//   [Texts]
//   Main.File=_File       key=text; \n new line, \t tab, \\ backslash; the spaces at the start and end count
//   ; comment
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace CapriceForever.Core.Localization;

public sealed class Lang : INotifyPropertyChanged
{
    /// <summary>For the bindings of the interface: Lang.Instance[key], updated when the language changes.</summary>
    public static Lang Instance { get; } = new();

    public event PropertyChangedEventHandler PropertyChanged;

    /// <summary>The language changed (after Load): the texts already shown are written again.</summary>
    public static event Action Changed;

    const string Reference = "fr";

    static Dictionary<string, string> s_texts = new(StringComparer.Ordinal);
    static Dictionary<string, string> s_reference;

    /// <summary>Code of the language in use (fr, en, de, es...).</summary>
    public static string Code { get; private set; } = Reference;

    /// <summary>Folder of the language files: "languages" next to the program.</summary>
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "languages");

    public string this[string key] => T(key);

    /// <summary>The text of <paramref name="key"/> in the language in use.</summary>
    public static string T(string key)
    {
        if (key == null)
            return "";
        if (s_texts.TryGetValue(key, out string text))
            return text;
        s_reference ??= Read(Reference) ?? [];
        return s_reference.TryGetValue(key, out text) ? text : key;
    }

    /// <summary>The text of <paramref name="key"/> with its {0}, {1}... replaced by <paramref name="args"/>.</summary>
    public static string F(string key, params object[] args)
    {
        string format = T(key);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, format, args);
        }
        catch (FormatException)
        {
            return format;
        }
    }

    /// <summary>The languages found: folder and built-in ones, by code, with their name.</summary>
    public static IReadOnlyList<(string Code, string Name)> Available()
    {
        SortedSet<string> codes = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Directory.Exists(Folder))
                foreach (string f in Directory.GetFiles(Folder, "*.ini"))
                    codes.Add(Path.GetFileNameWithoutExtension(f).ToLowerInvariant());
        }
        catch (Exception)
        {
        }
        foreach (string r in typeof(Lang).Assembly.GetManifestResourceNames())
            if (r.StartsWith("Languages.", StringComparison.Ordinal) && r.EndsWith(".ini", StringComparison.Ordinal))
                codes.Add(r["Languages.".Length..^".ini".Length].ToLowerInvariant());
        List<(string, string)> list = [];
        foreach (string c in codes)
        {
            string text = ReadText(c);
            if (text == null)
                continue;
            list.Add((c, NameOf(text) ?? c));
        }
        return list.OrderBy(l => l.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Language of the system if there is a file for it, else English (else French).</summary>
    public static string Default()
    {
        List<string> codes = Available().Select(a => a.Code).ToList();
        string system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        if (codes.Contains(system))
            return system;
        return codes.Contains("en") ? "en" : Reference;
    }

    /// <summary>Takes the language <paramref name="code"/> (unknown: French); the texts shown follow (Changed).</summary>
    public static void Load(string code)
    {
        code = string.IsNullOrWhiteSpace(code) ? Default() : code.Trim().ToLowerInvariant();
        Dictionary<string, string> texts = Read(code);
        if (texts == null)
        {
            code = Reference;
            texts = Read(Reference) ?? [];
        }
        s_texts = texts;
        Code = code;
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs("Item[]"));
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs("Item"));
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs(null));
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ files
    static string ReadText(string code)
    {
        try
        {
            string path = Path.Combine(Folder, code + ".ini");
            if (File.Exists(path))
                return File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception)
        {
        }
        Assembly asm = typeof(Lang).Assembly;
        string name = asm.GetManifestResourceNames().FirstOrDefault(r => string.Equals(r, "Languages." + code + ".ini", StringComparison.OrdinalIgnoreCase));
        if (name == null)
            return null;
        using Stream stream = asm.GetManifestResourceStream(name);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    static Dictionary<string, string> Read(string code)
    {
        string text = ReadText(code);
        return text == null ? null : Parse(text);
    }

    static string NameOf(string text)
    {
        bool inLanguage = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r').Trim();
            if (line.StartsWith('['))
            {
                inLanguage = line.Equals("[Language]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (inLanguage && line.StartsWith("Name=", StringComparison.OrdinalIgnoreCase))
                return line[5..].Trim();
        }
        return null;
    }

    /// <summary>The key=text lines of the [Texts] section.</summary>
    public static Dictionary<string, string> Parse(string text)
    {
        Dictionary<string, string> result = new(StringComparer.Ordinal);
        bool inTexts = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            string trimmed = line.TrimStart();
            if (trimmed.Length == 0 || trimmed[0] == ';' || trimmed[0] == '#')
                continue;
            if (trimmed[0] == '[')
            {
                inTexts = trimmed.TrimEnd().Equals("[Texts]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inTexts)
                continue;
            int eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            string key = line[..eq].Trim();
            result[key] = Unescape(line[(eq + 1)..]);
        }
        return result;
    }

    public static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0)
            return s;
        StringBuilder sb = new(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                char n = s[++i];
                sb.Append(n switch
                {
                    'n' => '\n',
                    't' => '\t',
                    'r' => '\r',
                    _ => n
                });
            }
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    public static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
}
