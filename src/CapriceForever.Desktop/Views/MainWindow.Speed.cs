// Machine > Vitesse: speed of the emulation, 50 %, 100 % (the real CPC), 150 %, 200 % or any value from 5 % to
// 1000 % (Choisir la vitesse...). The sound follows the speed (higher or lower). Kept in the settings.
// Machine > Vitesse maximale (F9) stays apart: it goes as fast as possible, whatever the speed chosen here.
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    static readonly int[] SpeedPresets = { 50, 100, 150, 200 };

    void InitSpeed() => SetSpeed(_settings.SpeedPercent);

    /// <summary>Speed of the emulation in % (5 to 1000).</summary>
    public void SetSpeed(int percent)
    {
        percent = Math.Clamp(percent, (int)(Emulation.EmulatorRunner.MinSpeed * 100), (int)(Emulation.EmulatorRunner.MaxSpeed * 100));
        _settings.SpeedPercent = percent;
        _runner.SpeedFactor = percent / 100.0;
        bool preset = SpeedPresets.Contains(percent);
        foreach (var item in SpeedMenu.Items.OfType<MenuItem>())
            if (item.Tag is string tag) item.IsChecked = tag == percent.ToString();
        SpeedCustomItem.IsChecked = !preset;
        SpeedCustomItem.Header = preset ? "_Choisir la vitesse..." : $"_Choisir la vitesse... ({percent} %)";
        if (IsVisible) UpdateStatus();
    }

    void OnSpeed(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && int.TryParse(tag, out int percent)) SetSpeed(percent);
        Screen.Focus();
    }

    async void OnSpeedCustom(object sender, RoutedEventArgs e)
    {
        // the radio mark stays on the speed in use until a value is validated
        SetSpeed(_settings.SpeedPercent);
        var input = new NumericUpDown
        {
            Minimum = (decimal)(Emulation.EmulatorRunner.MinSpeed * 100), Maximum = (decimal)(Emulation.EmulatorRunner.MaxSpeed * 100),
            Increment = 10, Value = _settings.SpeedPercent, FormatString = "0", Width = 140,
        };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = "Annuler", IsCancel = true, MinWidth = 90 };
        var dlg = new Window
        {
            Icon = Icon,
            Title = "Vitesse",
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = "Vitesse de l'émulation, en % de celle du vrai CPC (100 %) :" },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { input, new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center } } },
                    new TextBlock
                    {
                        Text = $"De {Emulation.EmulatorRunner.MinSpeed * 100:0} % à {Emulation.EmulatorRunner.MaxSpeed * 100:0} %. Le son suit la vitesse (plus grave ou plus aigu).\nAu-delà de ce que le PC peut faire, l'émulateur va aussi vite qu'il peut.",
                        FontSize = 12, Opacity = 0.75, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 380,
                    },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
                },
            },
        };
        bool accepted = false;
        ok.Click += (_, _) => { accepted = true; dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        dlg.Opened += (_, _) => { input.Focus(); };
        WindowPlacement.Attach(dlg, "Vitesse", _settings);
        await dlg.ShowDialog(this);
        if (accepted && input.Value is decimal v) SetSpeed((int)Math.Round(v));
        Screen.Focus();
    }
}
