// Cassette > Voir le contenu (TFormCDTViewer of the original, "Tape CDT viewer"): the blocks of the CDT / TZX tape
// inserted, one colour per type, the block played marked by ▶ (followed while the tape plays). On the right the
// detail of the block selected: Infos (its fields), Données (hexadecimal and text), En-tête (the AMSDOS header of
// the record, when there is one) and Paramètres (the timings of the blocks &11, &12 and &15, changed in the image
// in memory). "Bloc lu" selects the block played, "Aller au bloc" another one, "Lire à partir de ce bloc" makes the
// selected block the next one played.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class CdtViewerWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
    static readonly IBrush Selection = new SolidColorBrush(Color.FromRgb(0x10, 0x30, 0xC0));

    readonly EmulatorRunner _runner;
    readonly TextBlock _tapeInfo = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly ListBox _blocks = new() { FontFamily = Mono, FontSize = 13 };
    readonly Border _banner = new() { Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 6) };
    readonly TextBlock _bannerText = new() { Foreground = Brushes.Black, FontWeight = FontWeight.SemiBold };
    readonly TabControl _tabs = new();
    readonly TabItem _infoTab, _dataTab, _headerTab, _paramTab;
    readonly TextBox _info = ReadOnlyText();
    readonly TextBox _data = ReadOnlyText();
    readonly TextBox _header = ReadOnlyText();
    readonly StackPanel _params = new() { Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };
    readonly NumericUpDown _goTo = new() { Minimum = 1, Maximum = 1, Value = 1, Increment = 1, FormatString = "0", Width = 120 };
    readonly TextBlock _status = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    readonly Control _tapePanel;
    readonly DispatcherTimer _timer;

    CdtTapeInfo _tape;
    CdtBlockDetail _detail;
    bool _dataShown, _filling;
    int _played = -1;
    readonly List<NumericUpDown> _paramBoxes = [];

    public CdtViewerWindow(MainWindow main, EmulatorRunner runner)
    {
        _runner = runner;
        Title = Lang.T("CdtViewer.TapeContent");
        Icon = main.Icon;
        Width = 1000;
        Height = 640;
        MinWidth = 720;
        MinHeight = 420;

        _blocks.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<ListBoxItem>(x))
        {
            Setters = { new Avalonia.Styling.Setter(ListBoxItem.PaddingProperty, new Thickness(2, 1)) },
        });
        _blocks.SelectionChanged += async (_, e) =>
        {
            // the colour of the type stays: the line selected gets a dark frame
            foreach (object o in e.RemovedItems)
                if (o is Border r)
                    r.BorderBrush = Brushes.Transparent;
            foreach (object o in e.AddedItems)
                if (o is Border a)
                    a.BorderBrush = Selection;
            if (!_filling)
                await ShowSelected();
        };
        _banner.Child = _bannerText;

        _infoTab = Tab(Lang.T("CdtViewer.Info"), _info);
        _dataTab = Tab(Lang.T("CdtViewer.Data"), _data);
        _headerTab = Tab(Lang.T("CdtViewer.Header"), _header);
        _paramTab = Tab(Lang.T("CdtViewer.Parameters"), new ScrollViewer { Content = _params });
        _tabs.ItemsSource = null;
        foreach (TabItem t in new[] { _infoTab, _dataTab, _headerTab, _paramTab })
            _tabs.Items.Add(t);
        _tabs.SelectionChanged += (_, e) =>
        {
            if (e.Source == _tabs && _tabs.SelectedItem == _dataTab)
                ShowData();
        };

        Button played = new() { Content = Lang.T("CdtViewer.BlockRead") };
        played.Click += (_, _) => SelectBlock(_runnerPlayed());
        ToolTip.SetTip(played, Lang.T("CdtViewer.SelectsBlockBeingRead"));
        Button go = new() { Content = Lang.T("Debugger.Go") };
        go.Click += (_, _) => SelectBlock((int)(_goTo.Value ?? 1) - 1);
        Button play = new() { Content = Lang.T("CdtViewer.ReadFromThisBlock") };
        play.Click += async (_, _) => await PlayFromSelected();
        ToolTip.SetTip(play, Lang.T("CdtViewer.SelectedBlockBecomesNextBlockRead"));

        _tapePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { played, new TextBlock { Text = Lang.T("CdtViewer.GoBlock"), VerticalAlignment = VerticalAlignment.Center }, _goTo, go, play },
        };
        DockPanel top = new() { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(_tapePanel, Dock.Right);
        top.Children.Add(_tapePanel);
        top.Children.Add(_tapeInfo);

        DockPanel right = new() { Margin = new Thickness(10, 0, 0, 0) };
        DockPanel.SetDock(_banner, Dock.Top);
        right.Children.Add(_banner);
        right.Children.Add(_tabs);

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("420,*") };
        Border list = new() { BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), BorderThickness = new Thickness(1), Child = _blocks };
        grid.Children.Add(list);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        DockPanel root = new() { Margin = new Thickness(12) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        _status.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(top);
        root.Children.Add(_status);
        root.Children.Add(grid);
        Content = root;

        // the block played and the tape inserted are followed
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, async (_, _) => await Poll());
        Opened += async (_, _) =>
        {
            await Reload();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    int _runnerPlayed() => _played;

    static TextBox ReadOnlyText() => new()
    {
        FontFamily = Mono,
        FontSize = 13,
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
    };

    static TabItem Tab(string header, Control content) => new()
    {
        Header = new TextBlock { Text = header, FontSize = 14 },
        Content = content,
        Padding = new Thickness(10, 2),
        MinHeight = 0,
    };

    static IBrush Brush(int rgb) => new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    static string Duration(uint ms) => $"{ms / 60000:00} mn {ms / 1000 % 60:00} s";

    // ------------------------------------------------------------------ test helpers
    public Task ReloadForTest() => Reload();
    public CdtTapeInfo TapeForTest => _tape;
    public CdtBlockDetail DetailForTest => _detail;
    public void SelectForTest(int i) => SelectBlock(i);
    public string InfoTextForTest => _info.Text;
    public string HeaderTextForTest => _header.Text;
    public string DataTextForTest
    {
        get
        {
            ShowData();
            return _data.Text;
        }
    }
    public void ShowTabForTest(int i) => _tabs.SelectedIndex = i;
    public Task PlayFromSelectedForTest() => PlayFromSelected();
    public Task<bool> ApplyParamsForTest(int[] values)
    {
        for (int i = 0; i < values.Length && i < _paramBoxes.Count; i++)
            _paramBoxes[i].Value = values[i];
        return ApplyParams();
    }
    public string StatusForTest => _status.Text;

    // ------------------------------------------------------------------ tape
    async Task Reload()
    {
        CdtTapeInfo tape = await _runner.InvokeAsync(m => m.GetCdtInfo());
        if (tape == null)
            return;
        _tape = tape;
        _played = tape.CurrentBlock;
        Title = tape.Name != null ? Lang.F("CdtViewer.TapeContent2", System.IO.Path.GetFileName(tape.Name)) : Lang.T("CdtViewer.TapeContent");
        _tapePanel.IsVisible = tape.IsCdt;
        _filling = true;
        if (!tape.IsCdt)
        {
            _blocks.ItemsSource = null;
            _tapeInfo.Text = tape.Name == null ? Lang.T("CdtViewer.NoTapeInserted")
                : Lang.T("CdtViewer.ThisTapeNotCDTTZXImageWAVCSWRecorded");
            _banner.IsVisible = _tabs.IsVisible = false;
            _filling = false;
            return;
        }
        _tapeInfo.Text = Lang.F("CdtViewer.BlocksDuration", tape.Blocks.Count, Duration(tape.TotalMs));
        _goTo.Maximum = Math.Max(1, tape.Blocks.Count);
        _blocks.ItemsSource = tape.Blocks.Select(BlockItem).ToList();
        _filling = false;
        _banner.IsVisible = _tabs.IsVisible = true;
        SelectBlock(Math.Clamp(tape.CurrentBlock, 0, tape.Blocks.Count - 1));
    }

    Control BlockItem(CdtBlockInfo b) => new Border
    {
        Background = Brush(CpcMachine.CdtColour(b.Id)),
        Padding = new Thickness(4, 1),
        Margin = new Thickness(0),
        BorderThickness = new Thickness(2),
        BorderBrush = Brushes.Transparent,
        Child = new TextBlock
        {
            Foreground = Brushes.Black,
            Text = $"{(b.Index == _played ? "▶" : " ")} {b.Index + 1,4}: {b.Label}",
            TextTrimming = TextTrimming.CharacterEllipsis,
        },
        Tag = b,
    };

    async Task Poll()
    {
        (string TapeName, int CurrentTapeBlock) state = await _runner.InvokeAsync(m => (m.TapeName, m.CurrentTapeBlock));
        if (state.TapeName != _tape?.Name)
        {
            await Reload();
            return;
        }
        if (_tape == null || !_tape.IsCdt || state.CurrentTapeBlock == _played)
            return;
        int old = _played;
        _played = state.CurrentTapeBlock;
        // the ▶ moves (only the two lines change)
        if (_blocks.ItemsSource is List<Control> items)
            foreach (int i in new[] { old, _played })
                if (i >= 0 && i < items.Count && items[i] is Border bd && bd.Child is TextBlock tb && bd.Tag is CdtBlockInfo b)
                    tb.Text = $"{(b.Index == _played ? "▶" : " ")} {b.Index + 1,4}: {b.Label}";
    }

    void SelectBlock(int index)
    {
        if (_tape == null || !_tape.IsCdt || index < 0 || index >= _tape.Blocks.Count)
            return;
        _blocks.SelectedIndex = index;
        _blocks.ScrollIntoView(index);
    }

    async Task PlayFromSelected()
    {
        int i = _blocks.SelectedIndex;
        if (i < 0)
            return;
        await _runner.InvokeAsync(m =>
        {
            m.SetTapeBlock(i);
            return 0;
        });
        _status.Text = Lang.F("CdtViewer.BlockNextBlockReadPLAYStartReading", i + 1);
        await Poll();
    }

    // ------------------------------------------------------------------ block
    async Task ShowSelected()
    {
        int i = _blocks.SelectedIndex;
        if (i < 0)
            return;
        CdtBlockDetail detail = await _runner.InvokeAsync(m => m.GetCdtBlock(i));
        if (detail == null)
            return;
        _detail = detail;
        _goTo.Value = i + 1;
        _banner.Background = Brush(CpcMachine.CdtColour(detail.Id));
        _bannerText.Text = Lang.F("CdtViewer.Block", i + 1, detail.FullLabel);
        _info.Text = string.Join(Environment.NewLine, detail.Info);
        _dataShown = false;
        _data.Text = "";
        _header.Text = detail.Header != null ? string.Join(Environment.NewLine, detail.Header) : "";
        _dataTab.IsVisible = detail.Data != null;
        _headerTab.IsVisible = detail.Header != null;
        _paramTab.IsVisible = detail.Params != null;
        BuildParams(detail);
        // the tab stays the same when it is still there (StringGridBlocksSelectCell)
        if (_tabs.SelectedItem is not TabItem t || !t.IsVisible)
            _tabs.SelectedItem = _infoTab;
        if (_tabs.SelectedItem == _dataTab)
            ShowData();
    }

    /// <summary>The data in hexadecimal and text, 16 bytes a line (made only when the tab is shown: blocks can be long).</summary>
    void ShowData()
    {
        if (_dataShown || _detail?.Data == null)
            return;
        _dataShown = true;
        byte[] d = _detail.Data;
        StringBuilder sb = new(d.Length * 5);
        for (int a = 0; a < d.Length; a += 16)
        {
            sb.Append(a.ToString("X6")).Append(":  ");
            StringBuilder text = new(16);
            for (int i = 0; i < 16; i++)
            {
                if (a + i < d.Length)
                {
                    byte b = d[a + i];
                    sb.Append(b.ToString("X2")).Append(' ');
                    text.Append(b >= 32 && b < 127 ? (char)b : '.');
                }
                else
                    sb.Append("   ");
                if (i == 7)
                    sb.Append(' ');
            }
            sb.Append("  ").Append(text).AppendLine();
        }
        _data.Text = sb.ToString();
    }

    void BuildParams(CdtBlockDetail detail)
    {
        _params.Children.Clear();
        _paramBoxes.Clear();
        if (detail.Params == null)
            return;
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), RowSpacing = 6, ColumnSpacing = 12 };
        for (int i = 0; i < detail.Params.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock label = new() { Text = detail.Params[i].Label + " :", VerticalAlignment = VerticalAlignment.Center };
            NumericUpDown box = new() { Minimum = 0, Maximum = 65535, Value = detail.Params[i].Value, Increment = 1, FormatString = "0", Width = 150 };
            Grid.SetRow(label, i);
            Grid.SetRow(box, i);
            Grid.SetColumn(box, 1);
            grid.Children.Add(label);
            grid.Children.Add(box);
            _paramBoxes.Add(box);
        }
        Button apply = new() { Content = Lang.T("CdtViewer.Apply") };
        apply.Click += async (_, _) => await ApplyParams();
        _params.Children.Add(new TextBlock
        {
            Text = Lang.T("CdtViewer.DurationsZ80Cycles35MHzLikeTZXFormat"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Dim,
            FontSize = 12,
        });
        _params.Children.Add(grid);
        _params.Children.Add(apply);
    }

    async Task<bool> ApplyParams()
    {
        if (_detail == null)
            return false;
        int index = _detail.Index;
        int[] values = _paramBoxes.Select(b => (int)(b.Value ?? 0)).ToArray();
        bool ok = await _runner.InvokeAsync(m => m.SetCdtParams(index, values));
        _status.Text = ok ? Lang.T("CdtViewer.NewParametersTakenIntoAccount") : Lang.T("CdtViewer.InvalidValues");
        if (ok)
        {
            object keep = _tabs.SelectedItem;
            await ShowSelected();
            _tabs.SelectedItem = keep;
        }
        return ok;
    }
}
