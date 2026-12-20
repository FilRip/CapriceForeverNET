// Cheats Mode > Action Replay (TFormActionReplay of the original): finds the address of a counter of a game
// (lives, energy, time...) by comparing the memory written by the Z80 between two moments.
// "Nouvelle recherche" takes a picture of the 64 KB; then Égal / Différent / Plus petit / Plus grand keep only
// the addresses whose byte compares so with its previous value (or with a fixed value). The banks of 16 KB can be
// left out. With few results: a breakpoint on the writes at the address (debugger), its memory, or a poke
// (added: a new value written at once).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Cheats;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class ActionReplayWindow : Window
{
    const int AutoShow = 200;           // results shown at once up to this number
    const int MaxShown = 5000;
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly ActionReplaySearch _search = new();
    readonly CheckBox[] _banks = new CheckBox[4];
    readonly RadioButton _previous = new() { Content = Lang.T("ActionReplay.PreviousValue"), IsChecked = true, GroupName = "ar" };
    readonly RadioButton _fixed = new() { Content = Lang.T("ActionReplay.Value"), GroupName = "ar" };
    readonly TextBox _value = new() { Width = 90, Text = "&00", FontFamily = Mono };
    readonly TextBlock _count = new() { FontWeight = FontWeight.SemiBold };
    readonly Button _show = new() { Content = Lang.T("ActionReplay.ShowResults") };
    readonly ListBox _list = new() { FontFamily = Mono, FontSize = 13, MinHeight = 160 };
    readonly Button _breakpoint = new() { Content = Lang.T("ActionReplay.WriteBreakpoint") };
    readonly Button _memory = new() { Content = Lang.T("ActionReplay.ShowMemory") };
    readonly TextBox _pokeValue = new() { Width = 80, Watermark = Lang.T("ActionReplay.Value2"), FontFamily = Mono };
    readonly Button _poke = new() { Content = Lang.T("ActionReplay.Write") };
    readonly TextBlock _status = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    readonly Control[] _resultControls;
    bool _busy;

    public ActionReplayWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = Lang.T("ActionReplay.ActionReplay");
        Icon = main.Icon;
        Width = 620;
        Height = 640;
        MinWidth = 480;
        MinHeight = 480;

        WrapPanel banks = new();
        string[] names = ["&0000-&3FFF", "&4000-&7FFF", "&8000-&BFFF", "&C000-&FFFF"];
        for (int b = 0; b < 4; b++)
        {
            int bank = b;
            _banks[b] = new CheckBox { Content = names[b], IsChecked = true, FontFamily = Mono, Margin = new Thickness(0, 0, 14, 0) };
            _banks[b].IsCheckedChanged += (_, _) =>
            {
                _search.SetBank(bank, _banks[bank].IsChecked == true);
                ShowCount();
            };
            banks.Children.Add(_banks[b]);
        }
        ToolTip.SetTip(banks, Lang.T("ActionReplay.16KBBanksSearchedSeenZ80WhenWriting"));

        _value.GotFocus += (_, _) => _fixed.IsChecked = true;
        ToolTip.SetTip(_value, Lang.T("ActionReplay.Hexadecimal0A0A0A0x0A0AhOtherwise"));

        Button Filter(string text, ActionReplayFilter f, string tip)
        {
            Button b = new() { Content = text, MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center };
            b.Click += async (_, _) => await ApplyFilter(f);
            ToolTip.SetTip(b, tip);
            return b;
        }
        Button reset = new() { Content = Lang.T("ActionReplay.NewSearch"), HorizontalContentAlignment = HorizontalAlignment.Center };
        reset.Click += async (_, _) => await Reset();
        ToolTip.SetTip(reset, Lang.T("ActionReplay.SnapshotMemoryAllAddressesChecked"));

        _show.Click += (_, _) => ShowResults();
        _breakpoint.Click += async (_, _) => await AddBreakpoint();
        _memory.Click += async (_, _) => await ShowMemory();
        _poke.Click += async (_, _) => await Poke();
        _list.DoubleTapped += async (_, _) => await ShowMemory();
        ToolTip.SetTip(_breakpoint, Lang.T("ActionReplay.DebuggerStopsWhenProgramWritesThis"));
        ToolTip.SetTip(_poke, Lang.T("ActionReplay.WritesThisValueChosenAddressLike"));
        _resultControls = [_list, _breakpoint, _memory, _pokeValue, _poke];

        TextBlock help = new()
        {
            Text = Lang.T("ActionReplay.1NewSearchStartGame2LoseLifeThen")
                 + Lang.T("ActionReplay.3WithoutLosingLifeEqualRepeatUntil"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Foreground = Dim,
        };

        DockPanel root = new() { Margin = new Thickness(14) };
        StackPanel top = new()
        {
            Spacing = 8,
            Children =
            {
                help,
                new TextBlock { Text = Lang.T("ActionReplay.MemorySearched"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) },
                banks,
                new TextBlock { Text = Lang.T("ActionReplay.CompareEachByteWith"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _previous, _fixed, _value } },
                new WrapPanel
                {
                    Margin = new Thickness(0, 4, 0, 0),
                    Children =
                    {
                        reset,
                        Filter(Lang.T("ActionReplay.Equal"), ActionReplayFilter.Equal, Lang.T("ActionReplay.KeepsEqualBytes")),
                        Filter(Lang.T("ActionReplay.Different"), ActionReplayFilter.Different, Lang.T("ActionReplay.KeepsBytesThatChangedDifferentFrom")),
                        Filter(Lang.T("ActionReplay.Smaller"), ActionReplayFilter.Lower, Lang.T("ActionReplay.KeepsSmallerBytes")),
                        Filter(Lang.T("ActionReplay.Greater"), ActionReplayFilter.Higher, Lang.T("ActionReplay.KeepsGreaterBytes")),
                    },
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 6, 0, 0), Children = { _count, _show } },
            },
        };
        foreach (Control c in ((WrapPanel)top.Children[5]).Children)
            c.Margin = new Thickness(0, 0, 8, 6);
        _count.VerticalAlignment = VerticalAlignment.Center;
        StackPanel bottom = new()
        {
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                new WrapPanel { Children = { _breakpoint, _memory, _pokeValue, _poke } },
                _status,
            },
        };
        foreach (Control c in ((WrapPanel)bottom.Children[0]).Children)
            c.Margin = new Thickness(0, 0, 8, 4);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 6, 0, 0), Child = _list });
        Content = root;

        _list.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<ListBoxItem>(x))
        {
            Setters = { new Avalonia.Styling.Setter(ListBoxItem.PaddingProperty, new Thickness(8, 3)) },
        });
        Opened += async (_, _) => await Reset();       // as the original: a new search when the window opens
        HideResults();
    }

    // ------------------------------------------------------------------ test helpers
    public Task ResetForTest() => Reset();
    public Task FilterForTest(ActionReplayFilter f, int? value = null)
    {
        if (value is int v)
        {
            _value.Text = $"&{v:X2}";
            _fixed.IsChecked = true;
        }
        else
            _previous.IsChecked = true;
        return ApplyFilter(f);
    }
    public int CountForTest => _search.Count;
    public string[] ShownForTest => _list.ItemsSource is System.Collections.IEnumerable e ? e.Cast<object>().Select(o => o.ToString()).ToArray() : Array.Empty<string>();
    public void SelectForTest(int i) => _list.SelectedIndex = i;
    public Task<bool> BreakpointForTest() => AddBreakpoint();
    public Task PokeForTest(int value)
    {
        _pokeValue.Text = value.ToString();
        return Poke();
    }
    public string StatusForTest => _status.Text;

    // ------------------------------------------------------------------ search
    Task<byte[]> ReadMemory() => _runner.InvokeAsync(m =>
    {
        byte[] bytes = new byte[ActionReplaySearch.MemorySize];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = m.ReadGraphics(GraphicsMemory.Z80Write, i);
        return bytes;
    });

    async Task Reset()
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            byte[] memory = await ReadMemory();
            if (memory == null)
            {
                _status.Text = Lang.T("ActionReplay.NoMachineRunning");
                return;
            }
            _search.Reset(memory);
            _status.Text = Lang.T("ActionReplay.NewSearchPlayGameLittleThenFilter");
            ShowCount();
        }
        finally
        {
            _busy = false;
        }
    }

    async Task ApplyFilter(ActionReplayFilter filter)
    {
        if (_busy)
            return;
        byte? value = null;
        if (_fixed.IsChecked == true)
        {
            if (!PokeWindow.TryParseNumber(_value.Text, out int v) || v < 0 || v > 255)
            {
                _status.Text = Lang.T("ActionReplay.InvalidValue0255");
                return;
            }
            value = (byte)v;
        }
        _busy = true;
        try
        {
            byte[] memory = await ReadMemory();
            if (memory == null)
            {
                _status.Text = Lang.T("ActionReplay.NoMachineRunning");
                return;
            }
            int before = _search.Count;
            _search.Filter(memory, filter, value);
            string what = filter switch
            {
                ActionReplayFilter.Equal => Lang.T("ActionReplay.Equal2"),
                ActionReplayFilter.Different => Lang.T("ActionReplay.Different2"),
                ActionReplayFilter.Lower => Lang.T("ActionReplay.Smaller2"),
                _ => Lang.T("ActionReplay.Greater2"),
            };
            _status.Text = Lang.F("ActionReplay.Bytes", what, (value is byte b ? $"&{b:X2}" : Lang.T("ActionReplay.TheirPreviousValue")), before, _search.Count);
            ShowCount();
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>The number of results; the list is shown at once when it is short (UpdateMatchingResult).</summary>
    void ShowCount()
    {
        int n = _search.Count;
        _count.Text = n == 0 ? Lang.T("ActionReplay.NoResult") : n == 1 ? Lang.T("ActionReplay.1Result") : Lang.F("ActionReplay.Results", n);
        HideResults();
        if (n > 0 && n <= AutoShow)
            ShowResults();
        _show.IsEnabled = n > 0 && n > AutoShow;
    }

    void HideResults()
    {
        _list.ItemsSource = null;
        foreach (Control c in _resultControls)
            c.IsEnabled = false;
    }

    void ShowResults()
    {
        List<ActionReplayMatch> results = _search.Results(MaxShown);
        _list.ItemsSource = results.Select(r => new ResultItem(r)).ToList();
        foreach (Control c in _resultControls)
            c.IsEnabled = results.Count > 0;
        if (_search.Count > MaxShown)
            _status.Text = Lang.F("ActionReplay.FirstResultsAreShown", MaxShown);
        if (results.Count > 0)
            _list.SelectedIndex = 0;
    }

    sealed record ResultItem(ActionReplayMatch Match)
    {
        public override string ToString() => Match.Before != Match.Now
            ? $"&{Match.Address:X4} :  {Match.Before:X2} -> {Match.Now:X2}"
            : $"&{Match.Address:X4} :  {Match.Now:X2}";
    }

    int? Selected => _list.SelectedItem is ResultItem r ? r.Match.Address : null;

    // ------------------------------------------------------------------ actions
    async Task<bool> AddBreakpoint()
    {
        if (Selected is not int a)
            return false;
        DebuggerWindow debugger = _main.OpenDebugger();
        bool added = await debugger.ToggleWriteBreakpoint((ushort)a);
        _status.Text = added ? Lang.F("ActionReplay.WriteBreakpointAddedDebugger", a) : Lang.F("ActionReplay.WriteBreakpointRemoved", a);
        return added;
    }

    async Task ShowMemory()
    {
        if (Selected is not int a)
            return;
        await _main.OpenDebugger().ShowMemory((ushort)a, Lang.T("ActionReplay.ActionReplay2"));
    }

    async Task Poke()
    {
        if (Selected is not int a)
            return;
        if (!PokeWindow.TryParseNumber(_pokeValue.Text, out int v) || v < 0 || v > 255)
        {
            _status.Text = Lang.T("ActionReplay.InvalidValue0255");
            return;
        }
        int before = await _runner.InvokeAsync(m =>
        {
            byte old = m.PeekZ80((ushort)a);
            m.PokeZ80((ushort)a, (byte)v);
            return (int)old;
        });
        _status.Text = $"&{a:X4} : &{before:X2} → &{v:X2}";
    }
}
