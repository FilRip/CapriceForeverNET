// The 27 colours of the CPC (in the order of the BASIC INK numbers) shown under a colour clicked, to choose one
// (Outils > Gate Array, the tile editor, the graphics explorer).
using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public static class InkPicker
{
    static readonly IBrush Selected = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40));

    /// <summary>
    /// Shows the colours under <paramref name="target"/>; <paramref name="current"/> is the hardware colour chosen now
    /// (-1: none), <paramref name="chosen"/> gets the hardware colour clicked.
    /// </summary>
    public static void Show(Control target, string title, int current, Func<int, Task> chosen)
    {
        Flyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        UniformGrid grid = new() { Columns = 9, Margin = new Thickness(4) };
        for (int fw = 0; fw < 27; fw++)
        {
            int hw = CpcMachine.FirmwareToHardware[fw];
            int c = CpcMachine.HardwareColors[hw];
            Color color = Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
            bool light = (color.R * 299 + color.G * 587 + color.B * 114) / 1000 > 128;
            bool selected = current >= 0 && CpcMachine.HardwareToFirmware[current & 31] == fw;
            Button b = new()
            {
                Width = 40,
                Height = 34,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(color),
                BorderBrush = selected ? Selected : Brushes.Gray,
                BorderThickness = new Thickness(selected ? 3 : 1),
                Content = new TextBlock
                {
                    Text = fw.ToString(),
                    FontSize = 11,
                    Foreground = light ? Brushes.Black : Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            ToolTip.SetTip(b, Lang.F("Hardware.INKHardwareColour", fw, hw));
            b.Click += async (_, _) =>
            {
                flyout.Hide();
                await chosen(hw);
            };
            grid.Children.Add(b);
        }
        flyout.Content = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = title, Margin = new Thickness(6, 2, 6, 2), FontWeight = FontWeight.SemiBold },
                grid,
            },
        };
        flyout.ShowAt(target);
    }
}
