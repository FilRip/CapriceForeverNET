// Z80 debugger > Exporter .asm: the area of the disassembly to export (start and end addresses, entry point), and
// the automatic comments or not. The addresses: hexadecimal (&4000, #4000...) or a name (label, firmware, SCREEN).
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed class AsmExportWindow : Window
{
    readonly TextBox _start = new() { Width = 120 };
    readonly TextBox _end = new() { Width = 120 };
    readonly TextBox _entry = new() { Width = 120 };
    readonly CheckBox _automatic = new() { Content = Lang.T("Debugger.AutoComments") };
    readonly TextBlock _error = new() { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
    readonly TryAddress _parse;

    /// <summary>An address typed (hexadecimal or a name).</summary>
    public delegate bool TryAddress(string text, out ushort value);

    /// <summary>OK: the area and the entry point; null: cancelled.</summary>
    public (ushort Start, ushort End, ushort Entry, bool Automatic)? Result { get; private set; }

    public AsmExportWindow(ushort start, ushort end, ushort entry, bool automatic, TryAddress parse)
    {
        _parse = parse;
        Title = Lang.T("Debugger.AsmExport");
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _start.Text = $"&{start:X4}";
        _end.Text = $"&{end:X4}";
        _entry.Text = $"&{entry:X4}";
        _automatic.IsChecked = automatic;
        foreach (TextBox box in new[] { _start, _end, _entry })
            ToolTip.SetTip(box, Lang.T("Debugger.AddressOrName"));

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), RowSpacing = 6 };
        void Row(int row, string key, TextBox box)
        {
            TextBlock label = new() { Text = Lang.T(key), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            Grid.SetRow(label, row);
            Grid.SetRow(box, row);
            Grid.SetColumn(box, 1);
            grid.Children.Add(label);
            grid.Children.Add(box);
        }
        Row(0, "Debugger.AsmStart", _start);
        Row(1, "Debugger.AsmEnd", _end);
        Row(2, "Debugger.AsmEntry", _entry);

        Button ok = new() { Content = Lang.T("Debugger.AsmExportButton"), IsDefault = true };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true };
        ok.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            MaxWidth = 460,
            Children =
            {
                new TextBlock { Text = Lang.T("Debugger.AsmHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8 },
                grid,
                _automatic,
                _error,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
            },
        };
    }

    void Accept()
    {
        if (!_parse(_start.Text, out ushort start) || !_parse(_end.Text, out ushort end) || !_parse(_entry.Text, out ushort entry))
        {
            _error.Text = Lang.T("Debugger.InvalidAddress");
            return;
        }
        if (end < start)
        {
            _error.Text = Lang.T("Debugger.AsmEndBeforeStart");
            return;
        }
        Result = (start, end, entry, _automatic.IsChecked == true);
        Close();
    }

    /// <summary>For the tests: the values typed, then OK.</summary>
    public void AcceptForTest(string start, string end, string entry)
    {
        _start.Text = start;
        _end.Text = end;
        _entry.Text = entry;
        Accept();
    }
}
