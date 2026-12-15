// "Cheats Mode > Poke": writes a byte at an address of the memory seen by the Z80 (number of lives...).
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class PokeWindow : Window
{
    readonly EmulatorRunner _runner;
    readonly TextBox _address = new() { Width = 120, Watermark = "&A000 ou 40960" };
    readonly TextBox _value = new() { Width = 120, Watermark = "&09 ou 9" };
    readonly TextBlock _status = new() { FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };

    public PokeWindow(MainWindow main, EmulatorRunner runner)
    {
        _runner = runner;
        Title = "Poke";
        Icon = main.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var ok = new Button { Content = "Valider", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(20, 5) };
        ok.Click += async (_, _) => await Write();
        ToolTip.SetTip(_address, "Hexadécimal : &A000, #A000, $A000, 0xA000 ou A000h ; sinon décimal (comme le POKE du BASIC)");
        ToolTip.SetTip(_value, "Octet de 0 à 255 (&00 à &FF)");

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 8, ColumnSpacing = 10 };
        TextBlock Label(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center };
        var l1 = Label("Adresse :"); var l2 = Label("Valeur :");
        Grid.SetRow(l2, 1); Grid.SetColumn(_address, 1); Grid.SetRow(_value, 1); Grid.SetColumn(_value, 1);
        grid.Children.Add(l1); grid.Children.Add(_address); grid.Children.Add(l2); grid.Children.Add(_value);

        Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { grid, ok, _status } };
        Opened += (_, _) => _address.Focus();
    }

    /// <summary>Hexadecimal with &amp;, #, $, 0x or h; otherwise decimal (as the BASIC POKE).</summary>
    public static bool TryParseNumber(string text, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string t = text.Trim();
        if (t[0] is '&' or '#' or '$') return int.TryParse(t[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return int.TryParse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        if (t.EndsWith("h", StringComparison.OrdinalIgnoreCase)) return int.TryParse(t[..^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        return int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Writes the value (again each time Valider or Enter is pressed).</summary>
    public async System.Threading.Tasks.Task<string> Write()
    {
        if (!TryParseNumber(_address.Text, out int address) || address < 0 || address > 0xFFFF)
        {
            _status.Text = "Adresse invalide (0 à 65535, ou &0000 à &FFFF).";
            _address.Focus();
            return _status.Text;
        }
        if (!TryParseNumber(_value.Text, out int value) || value < 0 || value > 255)
        {
            _status.Text = "Valeur invalide (0 à 255, ou &00 à &FF).";
            _value.Focus();
            return _status.Text;
        }
        int old = await _runner.InvokeAsync(m => { byte before = m.PeekZ80((ushort)address); m.PokeZ80((ushort)address, (byte)value); return (int)before; });
        _status.Text = $"Écrit : &{value:X2} ({value}) à l'adresse &{address:X4} ({address}), il y avait &{old:X2} ({old}).";
        return _status.Text;
    }

    /// <summary>For the tests.</summary>
    public void SetFields(string address, string value) { _address.Text = address; _value.Text = value; }
}
