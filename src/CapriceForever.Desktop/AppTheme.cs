// Colours of the interface (Fichier > Préférences > Thème): 4 colours, kept in the "Themes" folder as .ini files.
//   Background  the windows (black)
//   Controls    the menus, the buttons, the lists that open, the status bar (grey)
//   Text        the texts (white)
//   Accent      the ticked boxes, the radio buttons, the selections
// and the 6 colours of the disassembly of the Z80 debugger (DebuggerColours: labels, comments of the user, automatic
// comments, addresses, bytes, instructions; always a colour, the brushes DasmBrush change with the theme), with the
// colour of the bytes modified (Modified: red by default) in the windows Mémoire, Disquette, the explorer of the
// cartridge and the debugger.
// Each one can be "the accent colour" of the user (empty in the file): that of the system, followed when it changes.
// The brushes of the Fluent theme (dark) get them in place of their colours of origin (the black of the background,
// the white of the text and their transparent shades, the greys of the menus), so all the controls of all the
// windows follow; the accent goes into the Fluent palette (App.axaml). The theme "Defaut" (the colours of the
// beginning) is always in the folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace CapriceForever.Desktop;

public sealed class AppTheme
{
    /// <summary>Name of the theme of the beginning (file Defaut.ini, always there, not replaced).</summary>
    public const string DefaultName = "Defaut";

    public string Name { get; set; } = DefaultName;
    /// <summary>The 4 colours of the theme; null: the accent colour of the user (SystemAccent).</summary>
    public Color? Background { get; set; } = Color.FromRgb(0x00, 0x00, 0x00);
    public Color? Controls { get; set; } = Color.FromRgb(0x2B, 0x2B, 0x2B);
    public Color? Text { get; set; } = Color.FromRgb(0xFF, 0xFF, 0xFF);
    public Color? Accent { get; set; }

    // the disassembly of the Z80 debugger
    public Color? DasmLabel { get; set; } = Color.FromRgb(0xFF, 0xC8, 0x57);         // amber
    public Color? DasmComment { get; set; } = Color.FromRgb(0x7E, 0xE7, 0x87);       // green
    public Color? DasmAuto { get; set; } = Color.FromRgb(0x8A, 0x9B, 0xB0);          // grey blue
    public Color? DasmAddress { get; set; } = Color.FromRgb(0x79, 0xC0, 0xFF);       // light blue
    public Color? DasmBytes { get; set; } = Color.FromRgb(0x8B, 0x8B, 0x8B);         // grey
    public Color? DasmInstruction { get; set; } = Color.FromRgb(0xF0, 0xF0, 0xF0);   // white
    /// <summary>The bytes modified (Mémoire, Disquette, explorer of the cartridge, debugger).</summary>
    public Color? Modified { get; set; } = Color.FromRgb(0xFF, 0x00, 0x00);          // red

    /// <summary>The names of the 4 colours (Background, Controls, Text, Accent).</summary>
    public static readonly string[] Colours = ["Background", "Controls", "Text", "Accent"];

    /// <summary>The names of the 6 colours of the disassembly of the debugger, and that of the bytes modified.</summary>
    public static readonly string[] DebuggerColours = ["DasmLabel", "DasmComment", "DasmAuto", "DasmAddress", "DasmBytes", "DasmInstruction", "Modified"];

    /// <summary>A colour of the theme by its name (null: the accent colour of the user).</summary>
    public Color? this[string which]
    {
        get => which switch
        {
            "Background" => Background,
            "Controls" => Controls,
            "Text" => Text,
            "DasmLabel" => DasmLabel,
            "DasmComment" => DasmComment,
            "DasmAuto" => DasmAuto,
            "DasmAddress" => DasmAddress,
            "DasmBytes" => DasmBytes,
            "DasmInstruction" => DasmInstruction,
            "Modified" => Modified,
            _ => Accent,
        };
        set
        {
            switch (which)
            {
                case "DasmLabel":
                    DasmLabel = value;
                    break;
                case "DasmComment":
                    DasmComment = value;
                    break;
                case "DasmAuto":
                    DasmAuto = value;
                    break;
                case "DasmAddress":
                    DasmAddress = value;
                    break;
                case "DasmBytes":
                    DasmBytes = value;
                    break;
                case "DasmInstruction":
                    DasmInstruction = value;
                    break;
                case "Modified":
                    Modified = value;
                    break;
                case "Background":
                    Background = value;
                    break;
                case "Controls":
                    Controls = value;
                    break;
                case "Text":
                    Text = value;
                    break;
                default:
                    Accent = value;
                    break;
            }
        }
    }

    /// <summary>The colour in use: that of the theme, or the accent colour of the user.</summary>
    public Color Effective(string which) => this[which] ?? SystemAccent();

    /// <summary>The accent colour of the user (that of Windows or of the system).</summary>
    public static Color SystemAccent()
    {
        try
        {
            PlatformColorValues values = Application.Current?.PlatformSettings?.GetColorValues();
            if (values != null && values.AccentColor1.A != 0)
                return values.AccentColor1;
        }
        catch (Exception)
        {
        }
        return Color.FromRgb(0x00, 0x78, 0xD7);
    }

    public static AppTheme Default => new();

    public AppTheme Clone() => (AppTheme)MemberwiseClone();

    public bool SameColours(AppTheme o) =>
        o != null && Background == o.Background && Controls == o.Controls && Text == o.Text && Accent == o.Accent
        && DebuggerColours.All(w => this[w] == o[w]);

    // ------------------------------------------------------------------ files
    /// <summary>Folder of the themes: "Themes" next to the program (the files of the user on Android and iOS).</summary>
    public static string Folder =>
#if MOBILE
        Path.Combine(AppSettings.Folder, "Themes");
#else
        Path.Combine(AppContext.BaseDirectory, "Themes");
#endif

    static string FileOf(string name) => Path.Combine(Folder, name + ".ini");

    /// <summary>The names of the themes of the folder ("Defaut" first; written there if missing).</summary>
    public static List<string> List()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            if (!File.Exists(FileOf(DefaultName)))
                Default.Save();
            return
            [
                .. Directory.GetFiles(Folder, "*.ini").Select(Path.GetFileNameWithoutExtension)
                    .OrderBy(n => n.Equals(DefaultName, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(n => n, StringComparer.CurrentCultureIgnoreCase),
            ];
        }
        catch (Exception)
        {
            return [DefaultName];
        }
    }

    /// <summary>The theme of this name, read from its file (missing or unreadable: the default colours).</summary>
    public static AppTheme Load(string name)
    {
        AppTheme t = Default;
        if (string.IsNullOrWhiteSpace(name))
            return t;
        t.Name = name;
        try
        {
            if (!File.Exists(FileOf(name)))
                return name == DefaultName ? t : Load(DefaultName);
            foreach (string raw in File.ReadAllLines(FileOf(name)))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith(";") || line.StartsWith("["))
                    continue;
                string key = line[..eq].Trim(), value = line[(eq + 1)..].Trim();
                // empty (or not a colour): that of the system
                Color? c = Parse(value);
                switch (key.ToLowerInvariant())
                {
                    case "background":
                        t.Background = c;
                        break;
                    case "controls":
                        t.Controls = c;
                        break;
                    case "text":
                        t.Text = c;
                        break;
                    case "accent":
                        t.Accent = c;
                        break;
                    default:
                        // a colour of the disassembly (empty or not a colour: that of the default theme)
                        string dasm = Array.Find(DebuggerColours, w => w.Equals(key, StringComparison.OrdinalIgnoreCase));
                        if (dasm != null && c != null)
                            t[dasm] = c;
                        break;
                }
            }
        }
        catch (Exception)
        {
        }
        return t;
    }

    /// <summary>Writes the theme into the folder (Themes/name.ini); returns an error message or null.</summary>
    public string Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            StringBuilder sb = new();
            sb.AppendLine("; Caprice Forever .NET: theme of the interface (Fichier > Préférences).");
            sb.AppendLine("; Colours #RRGGBB. Background: the windows; Controls: menus, buttons, status bar; Text: the texts;");
            sb.AppendLine("; Accent: ticked boxes, radio buttons, selections. Empty: the accent colour of the user (of the system).");
            sb.AppendLine("; Dasm...: the disassembly of the Z80 debugger (labels, comments of the user, automatic comments, addresses,");
            sb.AppendLine("; bytes, instructions); Modified: the bytes modified (Memoire, Disquette, cartridge, debugger).");
            sb.AppendLine("[Theme]");
            foreach (string which in Colours.Concat(DebuggerColours))
                sb.AppendLine(which + "=" + HexOrEmpty(this[which]));
            File.WriteAllText(FileOf(Name), sb.ToString());
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>A name that can be a file name (the characters that cannot are removed).</summary>
    public static string CleanName(string name)
    {
        if (name == null)
            return "";
        HashSet<char> bad = [.. Path.GetInvalidFileNameChars(), .. new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }];
        return new string(name.Where(c => !bad.Contains(c)).ToArray()).Trim().TrimEnd('.');
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>#RRGGBB, or "" for the accent colour of the user.</summary>
    static string HexOrEmpty(Color? c) => c is Color x ? Hex(x) : "";

    /// <summary>#RRGGBB (or RRGGBB, #RGB); null: empty or not a colour.</summary>
    public static Color? Parse(string s)
    {
        s = s?.Trim().TrimStart('#');
        if (string.IsNullOrEmpty(s))
            return null;
        if (s.Length == 3)
            s = string.Concat(s.Select(ch => $"{ch}{ch}"));
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
            return null;
        return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    // ------------------------------------------------------------------ settings
    /// <summary>The theme of the user (settings: its name and its colours, even not saved as a theme).</summary>
    public static AppTheme FromSettings(AppSettings s)
    {
        AppTheme t = Load(string.IsNullOrWhiteSpace(s.Theme) ? DefaultName : s.Theme);
        // null: the accent colour of the user
        if (s.ThemeColors is { } c)
        {
            t.Background = Parse(c.Background);
            t.Controls = Parse(c.Controls);
            t.Text = Parse(c.Text);
            t.Accent = Parse(c.Accent);
            t.DasmLabel = Parse(c.DasmLabel) ?? t.DasmLabel;
            t.DasmComment = Parse(c.DasmComment) ?? t.DasmComment;
            t.DasmAuto = Parse(c.DasmAuto) ?? t.DasmAuto;
            t.DasmAddress = Parse(c.DasmAddress) ?? t.DasmAddress;
            t.DasmBytes = Parse(c.DasmBytes) ?? t.DasmBytes;
            t.DasmInstruction = Parse(c.DasmInstruction) ?? t.DasmInstruction;
            t.Modified = Parse(c.Modified) ?? t.Modified;
        }
        return t;
    }

    static string NullOrHex(Color? c) => c is Color x ? Hex(x) : null;

    public void ToSettings(AppSettings s)
    {
        s.Theme = Name;
        s.ThemeColors = new ThemeColours
        {
            Background = NullOrHex(Background),
            Controls = NullOrHex(Controls),
            Text = NullOrHex(Text),
            Accent = NullOrHex(Accent),
            DasmLabel = NullOrHex(DasmLabel),
            DasmComment = NullOrHex(DasmComment),
            DasmAuto = NullOrHex(DasmAuto),
            DasmAddress = NullOrHex(DasmAddress),
            DasmBytes = NullOrHex(DasmBytes),
            DasmInstruction = NullOrHex(DasmInstruction),
            Modified = NullOrHex(Modified),
        };
    }

    // ------------------------------------------------------------------ the interface
    /// <summary>The theme in use (Apply).</summary>
    public static AppTheme Current { get; private set; } = Default;

    static readonly Dictionary<string, SolidColorBrush> s_dasmBrushes = [];

    /// <summary>
    /// The brush of a colour of the disassembly (always the same one: its colour changes with the theme, the lines
    /// shown change with it).
    /// </summary>
    public static SolidColorBrush DasmBrush(string which)
    {
        if (!s_dasmBrushes.TryGetValue(which, out SolidColorBrush b))
            s_dasmBrushes[which] = b = new SolidColorBrush(Current.Effective(which));
        return b;
    }

    /// <summary>The theme was applied (the debugger draws its lines again).</summary>
    public static event Action Applied;

    /// <summary>Colours of the whole interface (all the windows, at once).</summary>
    public void Apply()
    {
        Current = Clone();
        foreach (string which in DebuggerColours)
            DasmBrush(which).Color = Effective(which);
        Application app = Application.Current;
        if (app == null)
            return;
        Color B = Effective("Background"), C = Effective("Controls"), T = Effective("Text");
        FollowSystem(app);

        FluentTheme fluent = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        if (fluent != null)
        {
            // the accent: the Fluent palette (its brushes follow it); nothing: the accent colour of the system
            if (!fluent.Palettes.TryGetValue(ThemeVariant.Dark, out ColorPaletteResources p))
                fluent.Palettes[ThemeVariant.Dark] = p = new ColorPaletteResources();
            p.Accent = Accent ?? SystemAccent();

            // the other brushes of the theme are made once with the colours of the dark palette: each one gets the
            // colour of the theme that takes the place of its colour of origin (the black of the background...)
            FindBrushes(fluent);
            foreach ((SolidColorBrush brush, Color origin) in _brushes)
                if (Recolour(origin, B, C, T) is Color c)
                    brush.Color = c;
        }

        // the buttons (Fluent: the text at 20 %, grey on black): the colour of the controls, a little lighter
        SolidColorBrush button = new(Mix(C, T, 0.04));
        foreach (string key in new[] { "ButtonBackground", "ToggleButtonBackground", "RepeatButtonBackground", "SplitButtonBackground" })
            app.Resources[key] = button;
        // the main window and its status bar (MainWindow.axaml)
        app.Resources["CfWindowBackground"] = new SolidColorBrush(B);
        app.Resources["CfStatusBackground"] = new SolidColorBrush(Mix(C, B, 0.25));
        app.Resources["CfStatusText"] = new SolidColorBrush(Mix(T, B, 0.25));
        app.Resources["CfStatusTextBright"] = new SolidColorBrush(Mix(T, B, 0.12));
        Applied?.Invoke();
    }

    static bool _following;

    /// <summary>The accent colour of the system changes: the theme in use takes it again where it has it.</summary>
    static void FollowSystem(Application app)
    {
        if (_following || app.PlatformSettings == null)
            return;
        _following = true;
        app.PlatformSettings.ColorValuesChanged += (_, _) =>
        {
            AppTheme t = Current;
            if (t.Background == null || t.Controls == null || t.Text == null || t.Accent == null)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => t.Apply());
        };
    }

    // the brushes of the Fluent theme and their colour of origin (found once)
    static List<(SolidColorBrush Brush, Color Origin)> _brushes;

    static void FindBrushes(FluentTheme fluent)
    {
        if (_brushes != null)
            return;
        HashSet<SolidColorBrush> seen = [];
        _brushes = new List<(SolidColorBrush, Color)>();
        HashSet<IResourceDictionary> dictionaries = [];
        void Walk(IResourceDictionary d)
        {
            if (d == null || !dictionaries.Add(d))
                return;
            foreach (object key in d.Keys.ToList())
                if (d.TryGetResource(key, ThemeVariant.Dark, out object v) && v is SolidColorBrush brush && seen.Add(brush))
                    _brushes.Add((brush, brush.Color));
            foreach (IResourceProvider m in d.MergedDictionaries)
                Walk(m as IResourceDictionary);
            foreach ((ThemeVariant variant, IThemeVariantProvider provider) in d.ThemeDictionaries)
                if (variant == ThemeVariant.Dark || variant == ThemeVariant.Default)
                    Walk(provider as IResourceDictionary);
        }
        Walk(fluent.Resources);
    }

    /// <summary>The colour of the theme for a colour of the dark palette of Fluent (null: not one of them, kept).</summary>
    static Color? Recolour(Color o, Color B, Color C, Color T)
    {
        uint rgb = (uint)(o.R << 16 | o.G << 8 | o.B);
        if (rgb == 0x000000)
            return Alpha(B, o.A);                 // background (and its transparent shades)
        if (rgb == 0xFFFFFF)
            return Alpha(T, o.A);                 // text (and its transparent shades)
        if (o.A != 0xFF)
            return null;
        return rgb switch
        {
            0x2B2B2B => C,                                         // menus, lists that open, tooltips
            0x1F1F1F => Mix(C, B, 0.28),
            0x171717 => Mix(C, B, 0.46),
            0x767676 => Mix(C, T, 0.35),
            0x333333 => Mix(C, T, 0.04),
            0x858585 => Mix(C, T, 0.42),
            0xF2F2F2 => Mix(T, C, 0.06),
            _ => null,
        };
    }

    static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    /// <summary>a, moved by <paramref name="k"/> (0..1) towards b.</summary>
    static Color Mix(Color a, Color b, double k) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * k), (byte)Math.Round(a.G + (b.G - a.G) * k), (byte)Math.Round(a.B + (b.B - a.B) * k));
}
