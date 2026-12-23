// Z80 debugger: the tab "Espions" (watches). One line by address watched: its name (label of the user, firmware,
// SCREEN) and its address, its 2 bytes (and the word they make), its 16 bytes as text. The last line is always
// empty: a click there, an address or a name, Enter: a new watch. Suppr removes the watches chosen. The values are
// read again at each refresh of the debugger (pause, step...); the watches are kept in the settings.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const int WatchNameWidth = 22;
    const int WatchValueWidth = 15;
    const int WatchBytes = 16;

    readonly ListBox _watchList = new() { FontFamily = Mono, FontSize = 12, MinHeight = 80, SelectionMode = SelectionMode.Multiple };
    readonly TextBox _watchInput = new()
    {
        FontFamily = Mono, FontSize = 12, Watermark = "&8000, vies, TXT_OUTPUT...", BorderThickness = new Thickness(0),
        Background = Brushes.Transparent, Padding = new Thickness(0), MinHeight = 0,
    };
    readonly List<TextBlock> _watchRows = [];
    bool _watchesBusy;

    List<string> Watches => _main.Settings.DebuggerWatches ??= [];

    /// <summary>The tab: the titles of the columns, the list (the watches, then the line to type a new one).</summary>
    Control BuildWatchesTab()
    {
        ToolTip.SetTip(_watchList, Lang.T("Debugger.WatchesHelp"));
        ToolTip.SetTip(_watchInput, Lang.T("Debugger.WatchesInputTip"));
        _watchInput.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await AddWatch(_watchInput.Text);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _watchInput.Text = "";
            }
        };
        _watchList.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Delete && e.Source is not TextBox)
            {
                e.Handled = true;
                await RemoveSelectedWatches();
            }
        };
        FillWatches();
        TextBlock header = new()
        {
            FontFamily = Mono, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 0, 0, 2),
            Text = Lang.T("Debugger.WatchName").PadRight(WatchNameWidth) + "  " + Lang.T("Debugger.WatchValue").PadRight(WatchValueWidth) + "  " + Lang.T("Debugger.WatchText"),
        };
        DockPanel panel = new() { Margin = new Thickness(0, 6, 0, 0) };
        TextBlock help = new() { Text = Lang.T("Debugger.WatchesHelp"), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        DockPanel.SetDock(help, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        panel.Children.Add(help);
        panel.Children.Add(header);
        panel.Children.Add(_watchList);
        return panel;
    }

    /// <summary>The list made again: a line by watch, then the line to type a new one.</summary>
    void FillWatches()
    {
        while (_watchRows.Count < Watches.Count)
            _watchRows.Add(new TextBlock { FontFamily = Mono, FontSize = 12 });
        if (_watchRows.Count > Watches.Count)
            _watchRows.RemoveRange(Watches.Count, _watchRows.Count - Watches.Count);
        for (int i = 0; i < Watches.Count; i++)
            if (string.IsNullOrEmpty(_watchRows[i].Text))
                _watchRows[i].Text = Watches[i];
        List<Control> items = [.. _watchRows, _watchInput];
        _watchList.ItemsSource = items;
    }

    async Task AddWatch(string text)
    {
        string t = text?.Trim();
        if (string.IsNullOrEmpty(t))
            return;
        if (!TryAddressOrName(t, out _))
        {
            _status.Text = Lang.F("Debugger.WatchUnknown", t);
            return;
        }
        Watches.Add(t);
        _watchInput.Text = "";
        FillWatches();
        await RefreshWatches();
        _watchInput.Focus();
    }

    async Task RemoveSelectedWatches()
    {
        List<int> chosen = [.. _watchList.Selection.SelectedIndexes.Where(i => i >= 0 && i < Watches.Count).OrderByDescending(i => i)];
        if (chosen.Count == 0)
            return;
        foreach (int i in chosen)
        {
            Watches.RemoveAt(i);
            _watchRows.RemoveAt(i);
        }
        _watchList.Selection.Clear();
        FillWatches();
        await RefreshWatches();
    }

    /// <summary>The values of the watches read again (the memory seen by the Z80).</summary>
    async Task RefreshWatches()
    {
        if (_watchesBusy || Watches.Count == 0)
            return;
        _watchesBusy = true;
        try
        {
            List<(string Text, ushort? Address)> watches = [.. Watches.Select(w => (w, TryAddressOrName(w, out ushort a) ? (ushort?)a : null))];
            List<byte[]> bytes = await _runner.InvokeAsync(m => watches.Select(w =>
            {
                byte[] b = new byte[WatchBytes];
                if (w.Address is ushort a)
                    for (int i = 0; i < WatchBytes; i++)
                        b[i] = m.PeekZ80((ushort)(a + i));
                return b;
            }).ToList());
            if (bytes == null)
                return;
            for (int i = 0; i < watches.Count && i < _watchRows.Count; i++)
                _watchRows[i].Text = WatchLine(watches[i].Text, watches[i].Address, bytes[i]);
        }
        finally
        {
            _watchesBusy = false;
        }
    }

    /// <summary>"vies (&amp;8000)            03 00  &amp;0003     ................".</summary>
    string WatchLine(string typed, ushort? address, byte[] b)
    {
        if (address is not ushort a)
            return typed.PadRight(WatchNameWidth) + "  " + Lang.T("Debugger.WatchUnknownShort");
        string label = _notes.Get(0, a)?.Label ?? _symbols?.NameAt(a);
        string name = label == null ? $"&{a:X4}" : $"{label} (&{a:X4})";
        if (name.Length > WatchNameWidth)
            name = name[..(WatchNameWidth - 1)] + "…";
        StringBuilder text = new();
        foreach (byte c in b)
            text.Append(c is >= 0x20 and < 0x7F ? (char)c : '.');
        string value = $"{b[0]:X2} {b[1]:X2}  &{b[0] | b[1] << 8:X4}";
        return $"{name.PadRight(WatchNameWidth)}  {value.PadRight(WatchValueWidth)}  {text}";
    }

    /// <summary>For the tests: a watch typed then Enter; the lines of the list; the watches chosen removed (Suppr).</summary>
    public Task AddWatchForTest(string text)
    {
        _watchInput.Text = text;
        return AddWatch(text);
    }

    public List<string> WatchesForTest => [.. _watchRows.Select(r => r.Text)];

    public Task RemoveWatchForTest(int index)
    {
        _watchList.Selection.Clear();
        _watchList.Selection.Select(index);
        return RemoveSelectedWatches();
    }

    public void SelectWatchesTabForTest() => _tabs.SelectedIndex = 2;
}
