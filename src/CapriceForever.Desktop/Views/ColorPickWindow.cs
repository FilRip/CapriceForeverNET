// Choice of a colour (Fichier > Préférences > Thème): the 27 colours of the CPC, red / green / blue, or #RRGGBB.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed class ColorPickWindow : Window
{
    readonly Slider[] _sliders = new Slider[3];
    readonly TextBlock[] _values = new TextBlock[3];
    readonly TextBox _hex = new() { Width = 100 };
    readonly Border _new = new() { Width = 70, Height = 40, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
    bool _updating;

    public Color Color { get; private set; }
    /// <summary>OK: the colour chosen (null: cancelled).</summary>
    public Color? Result { get; private set; }

    public ColorPickWindow(string title, Color start)
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Color = start;

        // the 27 colours of the CPC (INK 0 to 26)
        UniformGrid inks = new() { Columns = 9 };
        for (int ink = 0; ink < 27; ink++)
        {
            int rgb = CpcMachine.HardwareColors[CpcMachine.FirmwareToHardware[ink]];
            Color c = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            Button b = new()
            {
                Width = 30,
                Height = 24,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(c),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
            };
            ToolTip.SetTip(b, $"INK {ink} ({AppTheme.Hex(c)})");
            // the colour stays, even under the pointer
            b.Resources["ButtonBackgroundPointerOver"] = b.Background;
            b.Resources["ButtonBackgroundPressed"] = b.Background;
            b.Click += (_, _) => Set(c);
            inks.Children.Add(b);
        }

        Grid rgbGrid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,260,40"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        string[] names = [Lang.T("ColorPick.Red"), Lang.T("ColorPick.Green"), Lang.T("ColorPick.Blue")];
        for (int i = 0; i < 3; i++)
        {
            TextBlock label = new() { Text = names[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _sliders[i] = new Slider { Minimum = 0, Maximum = 255, SmallChange = 1, LargeChange = 16, IsSnapToTickEnabled = true, TickFrequency = 1 };
            _values[i] = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _sliders[i].PropertyChanged += (_, e) =>
            {
                if (e.Property != RangeBase.ValueProperty || _updating)
                    return;
                Set(Color.FromRgb((byte)_sliders[0].Value, (byte)_sliders[1].Value, (byte)_sliders[2].Value));
            };
            Grid.SetRow(label, i);
            Grid.SetRow(_sliders[i], i);
            Grid.SetRow(_values[i], i);
            Grid.SetColumn(_sliders[i], 1);
            Grid.SetColumn(_values[i], 2);
            rgbGrid.Children.Add(label);
            rgbGrid.Children.Add(_sliders[i]);
            rgbGrid.Children.Add(_values[i]);
        }
        _hex.LostFocus += (_, _) => FromHex();
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                FromHex();
                e.Handled = true;
            }
        };

        Border old = new() { Width = 70, Height = 40, Background = new SolidColorBrush(start), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        ToolTip.SetTip(old, Lang.T("ColorPick.Before"));
        ToolTip.SetTip(_new, Lang.T("ColorPick.After"));

        Button ok = new() { Content = "OK", MinWidth = 90, IsDefault = true };
        ok.Click += (_, _) =>
        {
            FromHex();
            Result = Color;
            Close();
        };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), MinWidth = 90, IsCancel = true };
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = Lang.T("ColorPick.CpcColours") },
                inks,
                rgbGrid,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 10,
                    Children = { new TextBlock { Text = "#RRGGBB", VerticalAlignment = VerticalAlignment.Center }, _hex, old, _new },
                },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
            },
        };
        Set(start);
    }

    void FromHex()
    {
        if (AppTheme.Parse(_hex.Text) is Color c)
            Set(c);
        else
            _hex.Text = AppTheme.Hex(Color);
    }

    void Set(Color c)
    {
        Color = c;
        _updating = true;
        _sliders[0].Value = c.R;
        _sliders[1].Value = c.G;
        _sliders[2].Value = c.B;
        _updating = false;
        _values[0].Text = c.R.ToString();
        _values[1].Text = c.G.ToString();
        _values[2].Text = c.B.ToString();
        _hex.Text = AppTheme.Hex(c);
        _new.Background = new SolidColorBrush(c);
    }
}
