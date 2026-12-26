// Outils > Disquette > Désassembler / Lire le BASIC: the bytes of a sector (without its AMSDOS header; the whole file,
// or the sector only, when it is the first sector of a file of the catalogue) disassembled or listed in BASIC, in a text that can be
// selected and copied but not changed, with the colours of the theme (Fichier > Préférences). The disassembly has a
// start address and the assistant of the debugger (Activer l'assistant, Paramètres de l'assistant): the bytes are
// then placed in the memory of the CPC (restarts of the firmware, system variables, hardware).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class ListingWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
    const string CommentSeparator = "   ; ";

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly SectorContent _content;
    bool Whole => _content.FileName != null && _wholeFile.IsChecked == true;
    byte[] Bytes => Whole ? _content.Data : _content.SectorData;
    readonly string _source;
    readonly bool _basic;
    readonly SelectableTextBlock _text = new() { FontFamily = Mono, FontSize = 13, TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(6, 4) };
    readonly TextBlock _status = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    readonly TextBox _origin = new() { Width = 90, FontFamily = Mono };
    readonly CheckBox _autoComments = new() { Content = Lang.T("Debugger.AutoComments"), VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _wholeFile = new() { Content = Lang.T("Listing.WholeFile"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    string _plain = "";

    /// <summary>A piece of a line with its colour (a colour of the theme: DasmLabel, DasmComment...).</summary>
    readonly record struct Piece(string Text, string Colour);

    public ListingWindow(MainWindow main, EmulatorRunner runner, SectorContent content, string source, bool basic)
    {
        _main = main;
        _runner = runner;
        _content = content;
        _source = source;
        _basic = basic;
        Title = Lang.F(basic ? "Listing.TitleBasic" : "Listing.TitleAsm", source);
        Icon = main.Icon;
        Width = 760;
        Height = 640;
        MinWidth = 420;
        MinHeight = 240;

        Button copyAll = new() { Content = Lang.T("Listing.CopyAll") };
        copyAll.Click += async (_, _) => await CopyAll();
        WrapPanel bar = new() { Margin = new Thickness(0, 0, 0, 4), ItemSpacing = 8, LineSpacing = 4 };
        if (!basic)
        {
            _origin.Text = $"&{content.Header?.Load ?? 0:X4}";
            ToolTip.SetTip(_origin, Lang.T("Disassembler.StartAddressTip"));
            _origin.KeyDown += async (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    await Build();
                }
            };
            Button disassemble = new() { Content = Lang.T("Disassembler.Disassemble") };
            disassemble.Click += async (_, _) => await Build();
            _autoComments.IsChecked = main.Settings.DebuggerAutoComments;
            ToolTip.SetTip(_autoComments, Lang.T("Debugger.AutoCommentsTip"));
            _autoComments.Click += async (_, _) =>
            {
                _main.Settings.DebuggerAutoComments = _autoComments.IsChecked == true;
                await Build();
            };
            Button settings = new() { Content = Lang.T("Debugger.AssistantSettings") };
            ToolTip.SetTip(settings, Lang.T("Debugger.AssistantSettingsTip"));
            settings.Click += async (_, _) => await EditAssistant();
            bar.Children.Add(new TextBlock { Text = Lang.T("Disassembler.StartAddress"), VerticalAlignment = VerticalAlignment.Center });
            bar.Children.Add(_origin);
            bar.Children.Add(disassemble);
            bar.Children.Add(new Border { Width = 8 });
            bar.Children.Add(_autoComments);
            bar.Children.Add(settings);
            bar.Children.Add(new Border { Width = 8 });
        }
        if (content.FileName != null)
        {
            // the first sector of a file: the whole file, or this sector only
            ToolTip.SetTip(_wholeFile, Lang.F("Listing.WholeFileTip", content.FileName, content.Sectors));
            _wholeFile.Click += async (_, _) => await Build();
            bar.Children.Add(_wholeFile);
        }
        bar.Children.Add(copyAll);

        MenuItem copy = new() { Header = Lang.T("SectorView.Copy"), InputGesture = new KeyGesture(Key.C, KeyModifiers.Control) };
        copy.Click += (_, _) => _text.Copy();
        MenuItem all = new() { Header = Lang.T("SectorView.SelectAll"), InputGesture = new KeyGesture(Key.A, KeyModifiers.Control) };
        all.Click += (_, _) => _text.SelectAll();
        _text.ContextMenu = new ContextMenu { Items = { copy, all } };
        _text.KeyDown += (_, e) =>
        {
            if (e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control)
            {
                e.Handled = true;
                _text.SelectAll();
            }
        };
        _text.Focusable = true;

        ScrollViewer scroll = new()
        {
            Content = _text,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        DockPanel root = new() { Margin = new Thickness(12) };
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(_status);
        root.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), BorderThickness = new Thickness(1), Child = scroll });
        Content = root;
        Opened += async (_, _) => await Build();
    }

    /// <summary>What the assistant does (the options of the debugger: Paramètres de l'assistant).</summary>
    AssistantOptions Assistant => new()
    {
        Firmware = _main.Settings.DebuggerAssistFirmware,
        SystemVariables = _main.Settings.DebuggerAssistSystem,
        Hardware = _main.Settings.DebuggerAssistHardware,
        Texts = _main.Settings.DebuggerAssistTexts,
        Coverage = _main.Settings.DebuggerAssistCoverage,
    };

    async Task EditAssistant()
    {
        AssistantSettingsWindow dialog = new(Assistant) { Icon = Icon };
        await dialog.ShowDialog(this);
        if (dialog.Result is not AssistantOptions o)
            return;
        _main.Settings.DebuggerAssistFirmware = o.Firmware;
        _main.Settings.DebuggerAssistSystem = o.SystemVariables;
        _main.Settings.DebuggerAssistHardware = o.Hardware;
        _main.Settings.DebuggerAssistTexts = o.Texts;
        _main.Settings.DebuggerAssistCoverage = o.Coverage;
        await Build();
    }

    async Task Build()
    {
        List<List<Piece>> lines;
        if (_basic)
        {
            BasicCharset charset = await _runner.InvokeAsync(m => m.DefaultBasicCharset);
            lines = BasicLines(charset);
        }
        else
        {
            if (!TryParseAddress(_origin.Text, out ushort origin))
            {
                _status.Text = Lang.T("Debugger.InvalidAddress");
                return;
            }
            lines = await AsmLines(origin, _autoComments.IsChecked == true);
        }
        Show(lines);
    }

    // ------------------------------------------------------------------ the text
    List<Piece> Comment(string text) => [new Piece(text, "DasmComment")];

    /// <summary>The first lines: where the bytes come from (sector, file, header).</summary>
    List<List<Piece>> Introduction()
    {
        List<List<Piece>> lines = [Comment("; " + _source)];
        AmsdosHeader h = _content.Header;
        if (Whole)
            lines.Add(Comment(Lang.F("Listing.CommentFile", _content.FileName, _content.Sectors, Bytes.Length)));
        else if (h != null)
            lines.Add(Comment(Lang.F("Listing.CommentHeaderSector", h.Name, Bytes.Length, h.Length)));
        else
            lines.Add(Comment(Lang.F("Listing.CommentNoHeader", Bytes.Length)));
        if (h != null)
            lines.Add(Comment(Lang.F("Listing.CommentType", h.TypeName, h.Load, h.Entry, h.Length)));
        return lines;
    }

    async Task<List<List<Piece>>> AsmLines(ushort origin, bool automatic)
    {
        byte[] data = Bytes;
        int length = Math.Min(data.Length, 0x10000);
        AssistantOptions assistant = Assistant;
        bool french = Lang.Code == "fr";
        (List<CpcMachine.DasmLine> dasm, List<AnnotatedLine> notes) = await _runner.InvokeAsync(m =>
        {
            if (!automatic)
                return (BinaryDisassembler.Disassemble(data, origin), (List<AnnotatedLine>)null);
            // the bytes in the memory of the CPC: the restarts of the firmware, the variables are those of the machine
            byte[] memory = new byte[0x10000];
            for (int a = 0; a < memory.Length; a++)
                memory[a] = m.PeekZ80((ushort)a);
            for (int i = 0; i < length; i++)
                memory[(origin + i) & 0xFFFF] = data[i];
            DebugSymbols symbols = DebugSymbols.Of(m, new Dictionary<ushort, string>(), new Dictionary<ushort, string>(), french, assistant);
            DasmOptions options = new() { Automatic = true, Assistant = assistant };
            List<CpcMachine.DasmLine> result = [];
            int at = origin, end = origin + length;
            while (at < end)
            {
                List<CpcMachine.DasmLine> part = DisassemblyAssistant.Disassemble(x => BinaryDisassembler.DisassembleAt(memory, x),
                    x => memory[x], (ushort)at, Math.Min(64, end - at), options);
                foreach (CpcMachine.DasmLine l in part)
                {
                    if (at >= end)
                        break;
                    if (at + l.Length > end)
                    {
                        // the last bytes: not a whole instruction
                        for (; at < end; at++)
                        {
                            byte b = data[at - origin];
                            result.Add(new CpcMachine.DasmLine((ushort)at, 1, b.ToString("X2"), $"db   #{b:X2}"));
                        }
                        break;
                    }
                    result.Add(l);
                    at += Math.Max(1, l.Length);
                }
            }
            return (result, DisassemblyAssistant.Annotate(result, x => memory[x], symbols, null, true));
        });

        List<List<Piece>> lines = Introduction();
        AmsdosHeader h = _content.Header;
        if (h != null && origin != h.Load)
            lines.Add(Comment(Lang.F("Disassembler.CommentOrigin", origin)));
        if (data.Length > 0x10000)
            lines.Add(Comment("; " + Lang.T("Disassembler.Only64KB")));
        lines.Add([]);
        int entry = h?.Entry ?? -1;
        for (int i = 0; i < dasm.Count; i++)
        {
            CpcMachine.DasmLine l = dasm[i];
            if (l.Address == entry && l.Address != origin)
                lines.Add(Comment(Lang.T("Disassembler.CommentEntry")));
            AnnotatedLine note = notes?[i] ?? default;
            List<Piece> line =
            [
                new Piece(l.Address.ToString("X4"), "DasmAddress"),
                new Piece("  " + l.Bytes.PadRight(12) + " ", "DasmBytes"),
                new Piece(note.Text ?? l.Text, "DasmInstruction"),
            ];
            if (note.Comment != null)
                line.Add(new Piece(CommentSeparator + note.Comment, "DasmAuto"));
            lines.Add(line);
        }
        _status.Text = Lang.F("Listing.AsmDone", dasm.Count, origin, (ushort)(origin + Math.Max(0, length - 1)));
        return lines;
    }

    List<List<Piece>> BasicLines(BasicCharset charset)
    {
        List<List<Piece>> lines = Introduction();
        AmsdosHeader h = _content.Header;
        if (h != null && (h.Type & 0x0E) != 0)
        {
            lines.Add(Comment(Lang.F("Listing.NotBasic", h.TypeName)));
            _status.Text = Lang.F("Listing.NotBasic", h.TypeName)[2..];
            return lines;
        }
        // the program is loaded at &0170: the line pointers of the program (&1D) are addresses there
        byte[] data = Bytes;
        bool deciphered = h != null && (h.Type & 1) != 0;
        if (deciphered)
        {
            // a protected program (SAVE "x",P) is encrypted on the disk: the XOR of BASIC deciphers it (records of 128
            // bytes from the start of the data, as in Débogueur BASIC)
            data = TapeToDisk.ProtectForDisk(data);
            lines.Add(Comment(Lang.T("Listing.ProtectedBasic")));
        }
        const int Start = 0x0170;
        byte Peek(int a) => a - Start >= 0 && a - Start < data.Length ? data[a - Start] : (byte)0;
        List<BasicLine> program = BasicInspector.ListProgram(Peek, charset, Start);
        int end = Start + data.Length, previous = -1, count = 0;
        bool cut = false;
        lines.Add([]);
        foreach (BasicLine b in program)
        {
            int size = Peek(b.Address) | Peek(b.Address + 1) << 8;
            // a line: its length, its number (growing), its tokens, then a 0
            if (b.Address + 4 > end || b.Number <= previous || size < 5 || (b.Address + size <= end && Peek(b.Address + size - 1) != 0))
                break;
            previous = b.Number;
            count++;
            lines.Add(BasicPieces(b.Text));
            if (b.Address + size > end)
            {
                cut = true;
                break;
            }
        }
        // no whole line (only the start of a line that goes past the bytes): not a program
        if (count == 0 || (count == 1 && cut))
        {
            if (count == 1)
                lines.RemoveRange(lines.Count - 1, 1);
            lines.Add(Comment(Lang.T("Listing.NoBasic")));
            _status.Text = Lang.T("Listing.NoBasic")[2..];
            return lines;
        }
        if (cut)
            lines.Add(Comment(Lang.T("Listing.BasicCut")));
        _status.Text = Lang.F("Listing.BasicDone", count) + (deciphered ? " " + Lang.T("Listing.ProtectedStatus") : "");
        return lines;
    }

    /// <summary>A line of BASIC in colours: its number, the words of BASIC, the strings, the comments (REM, ').</summary>
    static List<Piece> BasicPieces(string text)
    {
        List<Piece> pieces = [];
        int i = 0;
        while (i < text.Length && char.IsDigit(text[i]))
            i++;
        pieces.Add(new Piece(text[..i], "DasmAddress"));
        StringBuilder plain = new();
        void Flush()
        {
            if (plain.Length > 0)
            {
                pieces.Add(new Piece(plain.ToString(), "DasmInstruction"));
                plain.Clear();
            }
        }
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '"')
            {
                int close = text.IndexOf('"', i + 1);
                int stop = close < 0 ? text.Length : close + 1;
                Flush();
                pieces.Add(new Piece(text[i..stop], "DasmAuto"));
                i = stop;
            }
            else if (c == '\'')
            {
                Flush();
                pieces.Add(new Piece(text[i..], "DasmComment"));
                break;
            }
            else if (char.IsLetter(c))
            {
                int s = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '.'))
                    i++;
                if (i < text.Length && text[i] == '$')
                    i++;
                string word = text[s..i];
                if (BasicInspector.IsKeyword(word))
                {
                    Flush();
                    if (word == "REM")
                    {
                        pieces.Add(new Piece(text[s..], "DasmComment"));
                        break;
                    }
                    pieces.Add(new Piece(word, "DasmLabel"));
                }
                else
                {
                    plain.Append(word);
                }
            }
            else
            {
                plain.Append(c);
                i++;
            }
        }
        Flush();
        return pieces;
    }

    void Show(List<List<Piece>> lines)
    {
        StringBuilder sb = new();
        InlineCollection inlines = [];
        foreach (List<Piece> line in lines)
        {
            for (int k = 0; k < line.Count; k++)
            {
                Piece p = line[k];
                string text = k == line.Count - 1 ? p.Text + "\n" : p.Text;
                if (text.Length > 0)
                    inlines.Add(new Run(text) { Foreground = AppTheme.DasmBrush(p.Colour) });
                sb.Append(p.Text);
            }
            if (line.Count == 0)
                inlines.Add(new Run("\n"));
            sb.Append('\n');
        }
        _plain = sb.ToString();
        _text.Inlines = inlines;
    }

    async Task CopyAll()
    {
        if (Clipboard is { } clipboard)
            await clipboard.SetTextAsync(_plain.Replace("\n", Environment.NewLine));
        _status.Text = Lang.F("Debugger.LinesCopied", _plain.Split('\n').Length - 1);
    }

    static bool TryParseAddress(string text, out ushort value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string t = text.Trim();
        if (t.StartsWith('&') || t.StartsWith('#') || t.StartsWith('$'))
            t = t[1..];
        else if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            t = t[2..];
        if (!uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) || v > 0xFFFF)
            return false;
        value = (ushort)v;
        return true;
    }

    // ------------------------------------------------------------------ tests
    public string TextForTest => _plain;
    public string StatusForTest => _status.Text;
    public Task BuildForTest() => Build();
    public async Task SetAssistantForTest(bool on)
    {
        _autoComments.IsChecked = on;
        await Build();
    }
    public async Task SetWholeFileForTest(bool on)
    {
        _wholeFile.IsChecked = on;
        await Build();
    }
    public async Task SetOriginForTest(string text)
    {
        _origin.Text = text;
        await Build();
    }
}
