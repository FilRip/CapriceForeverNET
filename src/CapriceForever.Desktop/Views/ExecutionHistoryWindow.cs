// Z80 debugger > Historique d'exécution: the last instructions executed before the stop ("how did it get there?"),
// in a text that can be read only, chosen and copied. "Actualiser": the history read again (after a step, a new
// stop); "Copier tout": the whole text in the clipboard.
using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace CapriceForever.Desktop.Views;

public sealed class ExecutionHistoryWindow : Window
{
    readonly TextBox _text = new()
    {
        IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontSize = 12,
        FontFamily = new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono, Menlo, monospace"),
    };
    readonly Func<Task<string>> _read;

    public ExecutionHistoryWindow(Func<Task<string>> read)
    {
        _read = read;
        Title = Lang.T("Debugger.History");
        Width = 1100;
        Height = 700;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ScrollViewer.SetHorizontalScrollBarVisibility(_text, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(_text, ScrollBarVisibility.Auto);
        Button refresh = new() { Content = Lang.T("Debugger.HistoryRefresh") };
        refresh.Click += async (_, _) => await Fill();
        Button copy = new() { Content = Lang.T("Debugger.HistoryCopy") };
        copy.Click += async (_, _) => await Copy();
        Button close = new() { Content = Lang.T("Debugger.HistoryClose"), IsCancel = true };
        close.Click += (_, _) => Close();
        TextBlock help = new() { Text = Lang.T("Debugger.HistoryHelp"), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        DockPanel bar = new() { Margin = new Thickness(0, 0, 0, 6) };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(12, 0, 0, 0), Children = { refresh, copy, close } };
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(help);
        DockPanel panel = new() { Margin = new Thickness(10) };
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        panel.Children.Add(_text);
        Content = panel;
        Opened += async (_, _) => await Fill();
    }

    /// <summary>The history read again; the text shown at its end (the last instructions, the stop).</summary>
    public async Task Fill()
    {
        _text.Text = await _read();
        Dispatcher.UIThread.Post(() =>
        {
            _text.CaretIndex = _text.Text?.Length ?? 0;
        }, DispatcherPriority.Background);
    }

    async Task Copy()
    {
        if (!string.IsNullOrEmpty(_text.Text) && Clipboard is { } clipboard)
            await clipboard.SetTextAsync(_text.Text);
    }

    public string TextForTest => _text.Text;
}
