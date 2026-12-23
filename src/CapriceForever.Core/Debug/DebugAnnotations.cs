// CapriceForever.Core - The labels and comments written in the disassembly of the debugger, kept for the session of
// the program (Session: the debugger can be closed and opened again) and saved at each change in a file of the
// folder "Debugger" next to the program (or in the folder of the settings when the folder of the program cannot be
// written: Program Files, application of macOS, Android). Each annotation keeps the 4 bytes of
// its address: a file whose bytes are found again in the memory is the program being debugged (Match), so the
// debugger can take it back by itself.
//
// File (UTF-8): "Name=...", "Version=2", then one line per annotation: block|address|bytes|label|data|comment ("\n"
// for a new line, "\\" for "\"); the files of version 1 have no data.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

public sealed partial class DebugAnnotations
{
    public const string Extension = ".cfdbg";
    public const int FingerprintSize = 4;

    /// <summary>The annotations of the session of the program.</summary>
    public static DebugAnnotations Session { get; } = new();

    static string s_folder;

    /// <summary>Folder of the files of annotations: "Debugger" next to the program, else in the folder of the settings.</summary>
    public static string Folder => s_folder ??= ChooseFolder();

    static string ChooseFolder()
    {
        string next = Path.Combine(AppContext.BaseDirectory, "Debugger");
        try
        {
            Directory.CreateDirectory(next);
            string probe = Path.Combine(next, ".write");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return next;
        }
        catch (Exception)
        {
            return Path.Combine(MachineProfile.DataFolder, "Debugger");
        }
    }

    readonly Dictionary<(int Block, ushort Address), DebugAnnotation> _items = [];

    /// <summary>Name of the set (and of its file); null: nothing saved yet.</summary>
    public string Name { get; private set; }
    public string FilePath => Name == null ? null : Path.Combine(Folder, Name + Extension);
    public int Count => _items.Count;

    /// <summary>A label or a comment changed, or another set was loaded.</summary>
    public event Action Changed;

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.]*$")]
    private static partial Regex LabelPattern();

    public static bool IsValidLabel(string name) => !string.IsNullOrEmpty(name) && LabelPattern().IsMatch(name);

    public DebugAnnotation Get(int block, ushort address) => _items.TryGetValue((block, address), out DebugAnnotation a) ? a : null;

    public IEnumerable<KeyValuePair<(int Block, ushort Address), DebugAnnotation>> Items => _items;

    /// <summary>
    /// Writes the label and the comment of an address (empty: removed); the label leaves the address that had it.
    /// <paramref name="suggestedName"/>: the name of the file when the set has none yet.
    /// </summary>
    public void Set(int block, ushort address, string label, string comment, byte[] fingerprint, string suggestedName, string data = null)
    {
        label = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        comment = string.IsNullOrWhiteSpace(comment) ? null : comment.TrimEnd();
        data = string.IsNullOrWhiteSpace(data) ? null : data.Trim();
        if (label == null && comment == null && data == null && !_items.ContainsKey((block, address)))
            return;                                       // nothing to remove
        if (label != null)
        {
            foreach ((int Block, ushort Address) key in _items.Where(p => p.Value.Label == label && p.Key != (block, address)).Select(p => p.Key).ToList())
            {
                _items[key].Label = null;
                if (_items[key].IsEmpty)
                    _items.Remove(key);
            }
        }
        if (label == null && comment == null && data == null)
            _items.Remove((block, address));
        else
            _items[(block, address)] = new DebugAnnotation { Label = label, Comment = comment, Data = data, Fingerprint = fingerprint };
        Name ??= FileName(suggestedName);
        Save();
        Changed?.Invoke();
    }

    /// <summary>The labels of a block (0: the memory seen by the Z80), with those of block 0 for the other ones.</summary>
    public Dictionary<ushort, string> Labels(int block)
    {
        Dictionary<ushort, string> d = [];
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _items)
            if (p.Value.Label != null && p.Key.Block == 0)
                d[p.Key.Address] = p.Value.Label;
        if (block != 0)
            foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _items)
                if (p.Value.Label != null && p.Key.Block == block)
                    d[p.Key.Address] = p.Value.Label;
        return d;
    }

    /// <summary>The first lines of the comments of a block (with block 0), for the CALL to an address commented.</summary>
    public Dictionary<ushort, string> FirstCommentLines(int block)
    {
        Dictionary<ushort, string> d = [];
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _items)
            if (p.Value.Comment != null && (p.Key.Block == 0 || p.Key.Block == block))
                d[p.Key.Address] = p.Value.Comment.Split('\n')[0].Trim();
        return d;
    }

    /// <summary>
    /// The data marked in a block (with those of block 0 for the other ones): the directive that holds an address
    /// (db, dw, text), or "code" at its address.
    /// </summary>
    public Func<ushort, DataDirective?> DataDirectives(int block)
    {
        List<DataDirective> list = [];
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _items)
            if ((p.Key.Block == block || p.Key.Block == 0) && TryParseData(p.Value.Data, out string kind, out int length))
                list.Add(new DataDirective(p.Key.Address, kind == "code" ? 0 : length, kind));
        if (list.Count == 0)
            return null;
        return address =>
        {
            foreach (DataDirective d in list)
                if (d.Kind == "code" ? d.Start == address : d.Contains(address))
                    return d;
            return null;
        };
    }

    [GeneratedRegex("^\\s*(db|dw|text|code)\\b\\s*(\\S*)\\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DataPattern();

    /// <summary>
    /// A line of data: "db 16", "dw 4" (words), "text 12", "code" (the length in decimal, or in hexadecimal with &amp;,
    /// #, $ or 0x); "db" alone: 8 bytes, "dw" alone: 1 word.
    /// </summary>
    public static bool TryParseData(string text, out string kind, out int length)
    {
        kind = null;
        length = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        Match m = DataPattern().Match(text);
        if (!m.Success)
            return false;
        kind = m.Groups[1].Value.ToLowerInvariant();
        string n = m.Groups[2].Value;
        if (kind == "code")
            return n.Length == 0;
        if (n.Length == 0)
            length = kind == "dw" ? 1 : 8;
        else if (n[0] is '&' or '#' or '$' || n.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            string hex = n.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? n[2..] : n[1..];
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out length))
                return false;
        }
        else if (!int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out length))
            return false;
        if (kind == "dw")
            length *= 2;                                  // words: 2 bytes each
        return length > 0 && length <= 0x10000;
    }

    /// <summary>The address of a label of the user (null: not found).</summary>
    public ushort? FindLabel(string name)
    {
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _items)
            if (string.Equals(p.Value.Label, name, StringComparison.OrdinalIgnoreCase))
                return p.Key.Address;
        return null;
    }

    /// <summary>An empty set (the next annotation starts a new file).</summary>
    public void Clear()
    {
        _items.Clear();
        Name = null;
        Changed?.Invoke();
    }

    /// <summary>Name of a new file: the name given (disk, tape...) or the date, made unique in the folder.</summary>
    static string FileName(string suggested)
    {
        string name = string.IsNullOrWhiteSpace(suggested) ? "Session " + DateTime.Now.ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture) : suggested;
        foreach (char c in Path.GetInvalidFileNameChars().Concat("&#'%"))
            name = name.Replace(c, '_');
        name = name.Trim();
        string unique = name;
        for (int i = 2; File.Exists(Path.Combine(Folder, unique + Extension)); i++)
            unique = $"{name} ({i})";
        return unique;
    }

    public void Save()
    {
        if (Name == null)
            return;
        try
        {
            Directory.CreateDirectory(Folder);
            StringBuilder sb = new();
            sb.Append("; Caprice Forever .NET - debugger annotations\n");
            sb.Append("Name=").Append(Name).Append('\n');
            sb.Append("Version=2\n");
            foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _items.OrderBy(p => p.Key.Block).ThenBy(p => p.Key.Address))
            {
                sb.Append(p.Key.Block.ToString(CultureInfo.InvariantCulture)).Append('|')
                  .Append(p.Key.Address.ToString("X4", CultureInfo.InvariantCulture)).Append('|')
                  .Append(p.Value.Fingerprint == null ? "" : Convert.ToHexString(p.Value.Fingerprint)).Append('|')
                  .Append(p.Value.Label ?? "").Append('|')
                  .Append(p.Value.Data ?? "").Append('|')
                  .Append(Escape(p.Value.Comment)).Append('\n');
            }
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
        }
        catch (Exception)
        {
            // a folder that cannot be written: the annotations stay for the session
        }
    }

    /// <summary>Takes the annotations of a file (they replace those of the session).</summary>
    public void Load(string path)
    {
        Dictionary<(int Block, ushort Address), DebugAnnotation> items = Read(path, out _);
        _items.Clear();
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in items)
            _items[p.Key] = p.Value;
        Name = Path.GetFileNameWithoutExtension(path);
        Changed?.Invoke();
    }

    static Dictionary<(int Block, ushort Address), DebugAnnotation> Read(string path, out string name)
    {
        Dictionary<(int Block, ushort Address), DebugAnnotation> items = [];
        name = Path.GetFileNameWithoutExtension(path);
        int version = 1;
        foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (raw.StartsWith(';') || raw.Length == 0)
                continue;
            if (raw.StartsWith("Name="))
            {
                name = raw[5..];
                continue;
            }
            if (raw.StartsWith("Version="))
            {
                _ = int.TryParse(raw[8..], NumberStyles.Integer, CultureInfo.InvariantCulture, out version);
                continue;
            }
            // version 2: the data before the comment (the last field, which can hold "|")
            string[] f = raw.Split('|', version >= 2 ? 6 : 5);
            if (version < 2 && f.Length == 5)
                f = [f[0], f[1], f[2], f[3], "", f[4]];
            if (f.Length < 6 || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int block)
                || !ushort.TryParse(f[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort address))
                continue;
            byte[] fingerprint = null;
            try
            {
                fingerprint = f[2].Length > 0 ? Convert.FromHexString(f[2]) : null;
            }
            catch (FormatException)
            {
            }
            DebugAnnotation a = new() { Label = f[3].Length > 0 ? f[3] : null, Data = f[4].Length > 0 ? f[4] : null, Comment = Unescape(f[5]), Fingerprint = fingerprint };
            if (!a.IsEmpty)
                items[(block, address)] = a;
        }
        return items;
    }

    /// <summary>The files of annotations saved, the newest first.</summary>
    public static List<DebugAnnotationFile> SavedFiles()
    {
        List<DebugAnnotationFile> files = [];
        try
        {
            if (!Directory.Exists(Folder))
                return files;
            foreach (string path in Directory.GetFiles(Folder, "*" + Extension))
            {
                try
                {
                    int count = Read(path, out _).Count;
                    files.Add(new DebugAnnotationFile(path, Path.GetFileNameWithoutExtension(path), File.GetLastWriteTime(path), count));
                }
                catch (Exception)
                {
                }
            }
        }
        catch (Exception)
        {
        }
        return [.. files.OrderByDescending(f => f.Saved)];
    }

    /// <summary>
    /// The share (0 to 1) of the annotations of a file whose bytes are found at their address in the memory, and
    /// their number (the annotations that have bytes).
    /// </summary>
    public static (double Ratio, int Count) Match(string path, Func<int, ushort, byte> peek)
    {
        try
        {
            return Match(Read(path, out _), peek);
        }
        catch (Exception)
        {
            return (0, 0);
        }
    }

    /// <summary>The share of the annotations of the session found in the memory (see the other Match).</summary>
    public (double Ratio, int Count) Match(Func<int, ushort, byte> peek) => Match(_items, peek);

    static (double Ratio, int Count) Match(Dictionary<(int Block, ushort Address), DebugAnnotation> items, Func<int, ushort, byte> peek)
    {
        int count = 0, same = 0;
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in items)
        {
            byte[] f = p.Value.Fingerprint;
            if (f == null || f.Length == 0 || Array.TrueForAll(f, x => x == f[0]))
                continue;                                 // no bytes, or 4 times the same (00 00 00 00): found anywhere
            count++;
            bool equal = true;
            for (int i = 0; i < f.Length && equal; i++)
                equal = peek(p.Key.Block, (ushort)(p.Key.Address + i)) == f[i];
            if (equal)
                same++;
        }
        return (count == 0 ? 0 : (double)same / count, count);
    }

    static string Escape(string s) => s == null ? "" : s.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");

    static string Unescape(string s)
    {
        if (string.IsNullOrEmpty(s))
            return null;
        StringBuilder sb = new(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length)
            {
                i++;
                sb.Append(s[i] == 'n' ? '\n' : s[i]);
            }
            else
                sb.Append(s[i]);
        }
        return sb.ToString();
    }
}
