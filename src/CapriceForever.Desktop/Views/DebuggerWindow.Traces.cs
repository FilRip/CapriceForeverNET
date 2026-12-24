// Z80 debugger: the tab "Traces". The breakpoints that trace (case "Trace" under the condition) do not stop the
// machine: at each pass (condition true, from the pass asked) a line is written: the cycles since the reset, the
// address of the instruction, the message with its values. The lines are taken from the machine at each refresh
// (pause, step, live display); the list keeps the last ones. "Effacer", "Copier" (the lines chosen, or all).
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const int MaxTraceLines = 20000;

    readonly ListBox _traceList = new() { FontFamily = Mono, FontSize = 12, MinHeight = 80, SelectionMode = SelectionMode.Multiple };
    readonly List<string> _traceLines = [];
    readonly CheckBox _traceFollow = new() { Content = Lang.T("Debugger.TracesFollow"), IsChecked = true };

    /// <summary>The tab: the buttons, then the lines.</summary>
    Control BuildTracesTab()
    {
        _traceList.ItemsSource = _traceLines;
        // the tab shown again: the last lines (they came while it was hidden)
        _traceList.AttachedToVisualTree += (_, _) =>
        {
            if (_traceFollow.IsChecked == true && _traceLines.Count > 0)
                Dispatcher.UIThread.Post(() => _traceList.ScrollIntoView(_traceLines.Count - 1), DispatcherPriority.Background);
        };
        Button clear = new() { Content = Lang.T("Debugger.TracesClear") };
        clear.Click += (_, _) => ClearTraces();
        Button copy = new() { Content = Lang.T("Debugger.TracesCopy") };
        copy.Click += async (_, _) => await CopyTraces();
        _traceFollow.VerticalAlignment = VerticalAlignment.Center;
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 4), Children = { clear, copy, _traceFollow } };
        TextBlock help = new() { Text = Lang.T("Debugger.TracesHelp"), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        DockPanel panel = new() { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(help, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Top);
        panel.Children.Add(help);
        panel.Children.Add(buttons);
        panel.Children.Add(_traceList);
        return panel;
    }

    /// <summary>The lines written by the machine since the last refresh, at the end of the list.</summary>
    async Task RefreshTraces()
    {
        List<string> lines = await _runner.InvokeAsync(m => m.TakeTraces());
        if (lines == null || lines.Count == 0)
            return;
        _traceLines.AddRange(lines);
        if (_traceLines.Count > MaxTraceLines)
            _traceLines.RemoveRange(0, _traceLines.Count - MaxTraceLines);
        _traceList.ItemsSource = null;
        _traceList.ItemsSource = _traceLines;
        if (_traceFollow.IsChecked == true)
            _traceList.ScrollIntoView(_traceLines.Count - 1);
    }

    void ClearTraces()
    {
        _traceLines.Clear();
        _traceList.ItemsSource = null;
        _traceList.ItemsSource = _traceLines;
    }

    /// <summary>The lines chosen (all when none is chosen) in the clipboard.</summary>
    async Task CopyTraces()
    {
        List<string> chosen = [.. _traceList.Selection.SelectedIndexes.Where(i => i >= 0 && i < _traceLines.Count).Order().Select(i => _traceLines[i])];
        List<string> lines = chosen.Count > 0 ? chosen : _traceLines;
        if (lines.Count > 0 && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(string.Join("\n", lines));
    }

    public List<string> TracesForTest => [.. _traceLines];

    public async Task RefreshTracesForTest() => await RefreshTraces();

    public void ClearTracesForTest() => ClearTraces();
}
