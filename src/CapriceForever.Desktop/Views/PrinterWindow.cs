// Imprimante > Voir la sortie: the text printed by the CPC (PRINT #8, LIST #8...), as it arrives. By default about
// 10 lines of 80 characters; the text grows with the window, with scroll bars (up/down, left/right: the lines
// are not wrapped, as on paper). "Effacer" empties it; the view follows the end of the text while the caret is there.
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed class PrinterWindow : Window
{
    const double FontSize14 = 14;
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

    readonly MainWindow _main;
    readonly TextBox _text = new()
    {
        FontFamily = Mono,
        FontSize = FontSize14,
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        Background = Brushes.White,
        Foreground = Brushes.Black,       // paper
    };
    readonly TextBlock _status = new() { Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };

    public PrinterWindow(MainWindow main)
    {
        _main = main;
        Title = Lang.T("Printer.PrinterOutput");
        Icon = main.Icon;
        MinWidth = 320;
        MinHeight = 200;

        ScrollViewer.SetHorizontalScrollBarVisibility(_text, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(_text, ScrollBarVisibility.Auto);
        ScrollViewer.SetAllowAutoHide(_text, false);          // the scroll bars stay visible
        // paper in every state: the theme gives a dark background under the mouse and with the focus
        foreach (string key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                                    "TextControlBackgroundDisabled" })
            _text.Resources[key] = Brushes.White;
        foreach (string key in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused",
                                    "TextControlForegroundDisabled" })
            _text.Resources[key] = Brushes.Black;

        // size of 80 characters by 10 lines (plus the margins of the text box and of the window)
        FormattedText probe = new(new string('M', 80), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                      new Typeface(Mono), FontSize14, Brushes.Black);
        double lineHeight = probe.Height;
        Width = Math.Ceiling(probe.Width) + 24 + 20 + 24;
        Height = Math.Ceiling(lineHeight * 10) + 16 + 20 + 24 + 44;

        Button clear = new() { Content = Lang.T("Albireo.Clear") };
        clear.Click += (_, _) =>
        {
            _main.ClearPrinted();
            _text.Text = "";
            ShowStatus();
        };
        Button copy = new() { Content = Lang.T("Printer.CopyAll") };
        copy.Click += async (_, _) =>
        {
            if (Clipboard != null)
                await Clipboard.SetTextAsync(_text.Text ?? "");
        };

        DockPanel bottom = new() { Margin = new Thickness(0, 8, 0, 0) };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copy, clear } };
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.Add(buttons);
        bottom.Children.Add(_status);

        DockPanel root = new() { Margin = new Thickness(12) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(_text);           // takes all the rest: grows with the window
        Content = root;

        _text.Text = _main.PrintedText;
        _main.PrinterText += OnText;
        Closed += (_, _) => _main.PrinterText -= OnText;
        Opened += (_, _) =>
        {
            _text.CaretIndex = _text.Text?.Length ?? 0;
            ShowStatus();
        };
    }

    public string TextForTest => _text.Text;
    public TextBox TextBoxForTest => _text;

    void OnText(string text)
    {
        int length = _text.Text?.Length ?? 0;
        bool atEnd = _text.CaretIndex >= length;
        _text.Text += text;
        if (atEnd)
            _text.CaretIndex = _text.Text.Length;       // follows what is printed
        ShowStatus();
    }

    void ShowStatus()
    {
        string t = _text.Text ?? "";
        int lines = t.Length == 0 ? 0 : t.Split('\n').Length - (t.EndsWith('\n') ? 1 : 0);
        _status.Text = t.Length == 0 ? Lang.T("Printer.NothingPrintedYetPRINT8") : Lang.F("Printer.LineCharacters", lines, (lines > 1 ? "s" : ""), t.Length);
    }
}
