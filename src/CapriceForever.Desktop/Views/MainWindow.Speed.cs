// Machine > Vitesse: speed of the emulation, 50 %, 100 % (the real CPC), 150 %, 200 % or any value from 5 % to
// 1000 % (Choisir la vitesse...). The sound follows the speed (higher or lower). Kept in the settings.
// Machine > Vitesse maximale (F9) stays apart: it goes as fast as possible, whatever the speed chosen here.
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    static readonly int[] SpeedPresets = [50, 100, 150, 200];

    void InitSpeed() => SetSpeed(_settings.SpeedPercent);

    /// <summary>Speed of the emulation in % (5 to 1000).</summary>
    public void SetSpeed(int percent)
    {
        percent = Math.Clamp(percent, (int)(Emulation.EmulatorRunner.MinSpeed * 100), (int)(Emulation.EmulatorRunner.MaxSpeed * 100));
        _settings.SpeedPercent = percent;
        _runner.SpeedFactor = percent / 100.0;
        if (_net?.IsHost == true)
            _net.SendSpeed(percent);
        bool preset = SpeedPresets.Contains(percent);
        foreach (MenuItem item in SpeedMenu.Items.OfType<MenuItem>())
            if (item.Tag is string tag)
                item.IsChecked = tag == percent.ToString();
        SpeedCustomItem.IsChecked = !preset;
        SpeedCustomItem.Header = preset ? Lang.T("Main.ChooseSpeed") : Lang.F("Main.ChooseSpeed2", percent);
        if (IsVisible)
            UpdateStatus();
    }

    /// <summary>A click on the speed in the status bar: the items of Machine > Vitesse in a menu just above.</summary>
    void OnStatusSpeedPressed(object sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        ContextMenu menu = new()
        {
            Placement = Avalonia.Controls.PlacementMode.TopEdgeAlignedRight,
            PlacementTarget = StatusSpeed,
        };
        foreach (object x in SpeedMenu.Items)
        {
            if (x is not MenuItem item)
            {
                menu.Items.Add(new Separator());
                continue;
            }
            MenuItem copy = new()
            {
                Header = item.Header,
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "StatusSpeed",
                IsChecked = item.IsChecked,
            };
            // the item of the menu Machine > Vitesse does it (its Tag: the speed; none: Choisir la vitesse...)
            copy.Click += (_, a) =>
            {
                if (item.Tag != null)
                    OnSpeed(item, a);
                else
                    OnSpeedCustom(item, a);
            };
            menu.Items.Add(copy);
        }
        menu.Closed += (_, _) => Screen.Focus();
        _speedMenuForTest = menu;
        menu.Open(StatusSpeed);
    }

    ContextMenu _speedMenuForTest;
    public ContextMenu StatusSpeedMenuForTest => _speedMenuForTest;

    void OnSpeed(object sender, RoutedEventArgs e)
    {
        if (NetRefuses())
        {
            SetSpeed(_settings.SpeedPercent);
            return;
        }
        if (sender is MenuItem { Tag: string tag } && int.TryParse(tag, out int percent))
            SetSpeed(percent);
        Screen.Focus();
    }

    async void OnSpeedCustom(object sender, RoutedEventArgs e)
    {
        if (NetRefuses())
        {
            SetSpeed(_settings.SpeedPercent);
            return;
        }
        // the radio mark stays on the speed in use until a value is validated
        SetSpeed(_settings.SpeedPercent);
        NumericUpDown input = new()
        {
            Minimum = (decimal)(Emulation.EmulatorRunner.MinSpeed * 100),
            Maximum = (decimal)(Emulation.EmulatorRunner.MaxSpeed * 100),
            Increment = 10,
            Value = _settings.SpeedPercent,
            FormatString = "0",
            Width = 140,
        };
        Button ok = new() { Content = "OK", IsDefault = true, MinWidth = 90 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        Window dlg = new()
        {
            Icon = Icon,
            Title = Lang.T("Main.Speed2"),
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = Lang.T("Main.SpeedEmulationThatRealCPC100") },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { input, new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center } } },
                    new TextBlock
                    {
                        Text = Lang.F("Main.FromSoundFollowsSpeedLowerHigher", Emulation.EmulatorRunner.MinSpeed * 100, Emulation.EmulatorRunner.MaxSpeed * 100),
                        FontSize = 12, Opacity = 0.75, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 380,
                    },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
                },
            },
        };
        bool accepted = false;
        ok.Click += (_, _) =>
        {
            accepted = true;
            dlg.Close();
        };
        cancel.Click += (_, _) => dlg.Close();
        dlg.Opened += (_, _) =>
        {
            input.Focus();
        };
        WindowPlacement.Attach(dlg, "Vitesse", _settings);
        await dlg.ShowDialog(this);
        if (accepted && input.Value is decimal v)
            SetSpeed((int)Math.Round(v));
        Screen.Focus();
    }
}
