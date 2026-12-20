// Outils > Débogueur BASIC: the line of BASIC being run, the free memory, the variables and the arrays with their
// values, and the program in memory as text (the BASIC tab of the Code explorer of Caprice Forever). Read when
// Rafraîchir is clicked, or all the time (5 times a second) with "Rafraîchir en permanence".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class BasicDebuggerWindow : Window
{
    static readonly FontFamily Mono = new("Consolas,Menlo,DejaVu Sans Mono,monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly CheckBox _auto = new() { Content = Lang.T("BasicDebugger.RefreshContinuously"), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _line = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _info = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    readonly TabControl _tabs = new();
    readonly TextBox _variables = Listing();
    readonly TextBox _arrays = Listing();
    readonly TextBox _code = Listing();
    readonly ComboBox _charset = new() { ItemsSource = new[] { Lang.T("BasicDebugger.English"), Lang.T("BasicDebugger.French"), Lang.T("BasicDebugger.Spanish") }, SelectedIndex = 0, MinWidth = 110 };
    readonly CheckBox _follow = new() { Content = Lang.T("BasicDebugger.FollowCurrentLine"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox _files = new() { MinWidth = 150, PlaceholderText = Lang.T("BasicDebugger.NoFile") };
    readonly Button _load = new() { Content = Lang.T("BasicDebugger.Load") };
    readonly TextBlock _codeStatus = new() { Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    bool _busy, _charsetSet;
    List<BasicLine> _lines = [];
    int? _currentLine;

    static TextBox Listing() => new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        FontFamily = Mono,
        FontSize = 13,
        TextWrapping = TextWrapping.NoWrap,
        VerticalAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    public BasicDebuggerWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = Lang.T("BasicDebugger.BASICDebugger");
        Icon = main.Icon;
        Width = 760;
        Height = 560;
        MinWidth = 480;
        MinHeight = 320;

        Button refresh = new() { Content = Lang.T("BasicDebugger.Refresh") };
        refresh.Click += async (_, _) => await RefreshAsync(listing: true);
        _auto.IsCheckedChanged += (_, _) =>
        {
            if (_auto.IsChecked == true)
                _timer.Start();
            else
                _timer.Stop();
        };
        _timer.Tick += async (_, _) => await RefreshAsync(listing: _tabs.SelectedIndex == 2);

        Button read = new() { Content = Lang.T("BasicDebugger.Read") };
        read.Click += async (_, _) =>
        {
            await RefreshAsync(listing: true);
            await ReadFilesAsync();
        };
        _charset.SelectionChanged += async (_, _) =>
        {
            if (_charsetSet)
                await RefreshAsync(listing: true);
        };
        _load.Click += async (_, _) => await LoadFileAsync();
        _follow.IsCheckedChanged += (_, _) =>
        {
            if (_follow.IsChecked == true)
                ScrollToCurrentLine();
        };
        ToolTip.SetTip(_load, Lang.T("BasicDebugger.PutsChosenBASICProgramDiskMemoryLike"));
        ToolTip.SetTip(_charset, Lang.T("BasicDebugger.CharactersCPCShownAsThoseKeyboard"));

        WrapPanel codeBar = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        void Add(Control c)
        {
            c.Margin = new Thickness(0, 2, 8, 2);
            codeBar.Children.Add(c);
        }
        Add(read);
        Add(new TextBlock { Text = Lang.T("BasicDebugger.Language"), VerticalAlignment = VerticalAlignment.Center });
        Add(_charset);
        Add(_follow);
        Add(new TextBlock { Text = Lang.T("BasicDebugger.Disk"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        Add(_files);
        Add(_load);
        DockPanel codePanel = new();
        DockPanel.SetDock(codeBar, Dock.Top);
        DockPanel.SetDock(_codeStatus, Dock.Bottom);
        _codeStatus.Margin = new Thickness(0, 6, 0, 0);
        codePanel.Children.Add(codeBar);
        codePanel.Children.Add(_codeStatus);
        codePanel.Children.Add(_code);

        _tabs.Items.Add(new TabItem { Header = Lang.T("BasicDebugger.Variables"), Content = _variables });
        _tabs.Items.Add(new TabItem { Header = Lang.T("BasicDebugger.Arrays"), Content = _arrays });
        _tabs.Items.Add(new TabItem { Header = Lang.T("BasicDebugger.BASICCode"), Content = codePanel });
        _tabs.SelectionChanged += async (_, e) =>
        {
            if (e.Source == _tabs && _tabs.SelectedIndex == 2 && _lines.Count == 0)
                await RefreshAsync(listing: true);
        };

        DockPanel top = new() { Margin = new Thickness(0, 0, 0, 8) };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 12, Children = { refresh, _auto } };
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(buttons);
        top.Children.Add(_line);

        DockPanel root = new() { Margin = new Thickness(12) };
        StackPanel header = new() { Spacing = 4, Children = { top, _info } };
        header.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(_tabs);
        Content = root;

        Opened += async (_, _) =>
        {
            await RefreshAsync(listing: true);
            await ReadFilesAsync();
        };
        Closed += (_, _) => _timer.Stop();
    }

    // ------------------------------------------------------------------ tests
    public Task RefreshForTest() => RefreshAsync(listing: true);
    public bool AutoRefresh
    {
        get => _auto.IsChecked == true; set => _auto.IsChecked = value;
    }
    public int SelectedTab
    {
        get => _tabs.SelectedIndex; set => _tabs.SelectedIndex = value;
    }
    public string LineForTest => _line.Text;
    public string InfoForTest => _info.Text;
    public string VariablesForTest => _variables.Text;
    public string ArraysForTest => _arrays.Text;
    public string CodeForTest => _code.Text;
    public double CodeScrollForTest => _code.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()?.Offset.Y ?? -1;

    /// <summary>Reads BASIC in the memory (the listing too when asked, or when the code tab is shown).</summary>
    async Task RefreshAsync(bool listing)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            int charsetIndex = _charsetSet ? _charset.SelectedIndex : -1;
            (BasicSnapshot snap, List<BasicLine> lines, BasicCharset defaultCharset) = await _runner.InvokeAsync(m =>
            {
                BasicCharset cs = charsetIndex < 0 ? m.DefaultBasicCharset : (BasicCharset)charsetIndex;
                return (m.InspectBasic(cs), listing ? m.ListBasic(cs) : null, m.DefaultBasicCharset);
            });
            if (!_charsetSet)
            {
                _charset.SelectedIndex = (int)defaultCharset;
                _charsetSet = true;
            }
            Show(snap);
            if (lines != null)
                ShowCode(lines, snap.CurrentLine);
            else if (snap.CurrentLine != _currentLine && _lines.Count > 0)
                ShowCode(_lines, snap.CurrentLine);
        }
        catch (Exception ex)
        {
            _info.Text = Lang.T("BasicDebugger.CannotRead") + ex.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    static string N(int v) => v.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"));

    void Show(BasicSnapshot s)
    {
        _line.Text = s.CurrentLine is int l ? Lang.F("BasicDebugger.CurrentLine", l) : Lang.T("BasicDebugger.CurrentLineNoneDirectMode");
        _info.Text = Lang.F("BasicDebugger.FreeMemoryBytesProgramBytes", N(s.FreeBytes), s.FreeStart, s.FreeEnd, N(s.ProgramBytes))
            + Lang.F("BasicDebugger.VariablesBytesArraysBytes", N(Math.Max(0, s.ArraysStart - s.VariablesStart)), N(Math.Max(0, s.FreeStart - s.ArraysStart)))
            + $"HIMEM &{s.Himem:X4}   ·   BASIC {(s.Basic10 ? "1.0" : "1.1")}"
            + (s.Error != null ? "\n" + s.Error : "");

        StringBuilder v = new();
        if (s.Variables.Count == 0)
            v.Append(Lang.T("BasicDebugger.NoVariableProgramNotRunYetCLEARRUN"));
        else
        {
            int w = Math.Max(8, s.Variables.Max(x => x.Name.Length) + 2);
            v.Append(Lang.T("BasicDebugger.Name").PadRight(w)).Append(Lang.T("BasicDebugger.Type").PadRight(17)).Append(Lang.T("BasicDebugger.Address")).Append(Lang.T("BasicDebugger.Value")).Append('\n');
            foreach (BasicVariable x in s.Variables)
                v.Append(x.Name.PadRight(w)).Append(x.Type.PadRight(17)).Append($"&{x.Address:X4}    ").Append(x.Value).Append('\n');
        }
        SetText(_variables, v.ToString().TrimEnd('\n'));

        StringBuilder a = new();
        if (s.Arrays.Count == 0)
            a.Append(Lang.T("BasicDebugger.NoArrayNoDIMYetCLEARRUNNEWERASE"));
        foreach (BasicArray x in s.Arrays)
        {
            string dims = string.Join(",", x.Dimensions.Select(d => (d - 1).ToString(CultureInfo.InvariantCulture)));
            a.Append(Lang.F("BasicDebugger.ElementSBytesN", x.Name, dims, x.Type, x.Elements.Count, (x.Truncated ? "+" : ""), N(x.Size), x.Address));
            foreach ((string index, string value) in x.Elements)
                a.Append($"    {x.Name}({index}) = {value}\n");
            if (x.Truncated)
                a.Append("    ...\n");
            a.Append('\n');
        }
        SetText(_arrays, a.ToString().TrimEnd('\n'));
    }

    void ShowCode(List<BasicLine> lines, int? current)
    {
        _lines = lines;
        _currentLine = current;
        StringBuilder sb = new();
        int caret = -1;
        foreach (BasicLine l in lines)
        {
            bool here = current == l.Number;
            if (here)
                caret = sb.Length;
            sb.Append(here ? "► " : "  ").Append(l.Text).Append('\n');
        }
        if (lines.Count == 0)
            sb.Append(Lang.T("BasicDebugger.NoBASICProgramMemory"));
        SetText(_code, sb.ToString().TrimEnd('\n'));
        if (caret >= 0 && _follow.IsChecked == true)
            _code.CaretIndex = caret;
        if (_follow.IsChecked == true)
            ScrollToCurrentLine();
        _codeStatus.Text = lines.Count == 0 ? "" : Lang.F("BasicDebugger.LineSCurrentLine", lines.Count);
    }

    /// <summary>
    /// "Suivre la ligne en cours": the listing scrolled so that the line being run is seen (centred), when it is
    /// above or below what is shown. After the restoring of the scroll position of SetText.
    /// </summary>
    void ScrollToCurrentLine()
    {
        int index = _lines.FindIndex(l => l.Number == _currentLine);
        if (index < 0)
            return;
        Dispatcher.UIThread.Post(() =>
        {
            ScrollViewer sv = _code.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            if (sv == null || _lines.Count == 0 || sv.Extent.Height <= 0)
                return;
            double lineHeight = sv.Extent.Height / _lines.Count;
            double top = index * lineHeight, bottom = top + lineHeight;
            if (top >= sv.Offset.Y && bottom <= sv.Offset.Y + sv.Viewport.Height)
                return;     // already seen
            double y = Math.Max(0, Math.Min(top - (sv.Viewport.Height - lineHeight) / 2, sv.Extent.Height - sv.Viewport.Height));
            sv.Offset = new Vector(sv.Offset.X, y);
        }, DispatcherPriority.Background);
    }

    /// <summary>New text, keeping the scroll position (refreshed all the time).</summary>
    static void SetText(TextBox box, string text)
    {
        if (box.Text == text)
            return;
        ScrollViewer sv = box.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        Vector offset = sv?.Offset ?? default;
        int caret = box.CaretIndex;
        box.Text = text;
        box.CaretIndex = Math.Min(caret, text.Length);
        if (sv != null)
            Dispatcher.UIThread.Post(() => sv.Offset = offset, DispatcherPriority.Background);
    }

    async Task ReadFilesAsync()
    {
        List<string> names = await _runner.InvokeAsync(m =>
        {
            try
            {
                AmsdosFileSystem fs = m.OpenFileSystem(DiskDrive.A);
                if (fs == null)
                    return [];
                return fs.Files.Where(f => f.User != 0xE5).Select(f => f.FullName)
                    .OrderBy(n => n.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(n => n).ToList();
            }
            catch
            {
                return [];
            }
        });
        string previous = _files.SelectedItem as string;
        _files.ItemsSource = names;
        _files.SelectedItem = names.Contains(previous) ? previous : names.FirstOrDefault();
        _files.IsEnabled = _load.IsEnabled = names.Count > 0;
    }

    async Task LoadFileAsync()
    {
        if (_files.SelectedItem is not string name)
            return;
        string error = await _runner.InvokeAsync(m => m.LoadBasicFromDisk(DiskDrive.A, name));
        _codeStatus.Text = error ?? Lang.F("BasicDebugger.PutMemoryLISTRUNCPC", name);
        _lines.Clear();
        await RefreshAsync(listing: true);
        if (error != null)
            _codeStatus.Text = error;
    }
}
