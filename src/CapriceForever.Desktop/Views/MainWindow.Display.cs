// Display options: monitor (colour / green / night), brightness, scanlines, integer zoom.
using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    static readonly (string Label, int Value)[] Monitors =
    {
        ("Couleur (CTM644)", 0),
        ("Vert (GT65)", 1),
        ("Mode nuit (rouge)", 2),
    };
    static readonly int[] BrightnessLevels = { 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };
    static readonly (string Label, int Value)[] ScanlineLevels =
    {
        ("Aucune", 0), ("Légères (25 %)", 25), ("Moyennes (50 %)", 50), ("Fortes (75 %)", 75),
    };

    void InitDisplay()
    {
        Screen.IntegerScale = _settings.IntegerScale;
        IntegerScaleItem.IsChecked = _settings.IntegerScale;
        Screen.KeepAspect = _settings.KeepAspect;
        KeepAspectItem.IsChecked = _settings.KeepAspect;
        IntegerScaleItem.IsEnabled = _settings.KeepAspect;     // the zoom in whole pixels keeps the proportions
        Screen.Scanlines = _settings.Scanlines / 100.0;
        // applied to each new machine (start, model change, snapshot)
        _runner.MachineCreated = m => m.SetDisplay((CpcMachine.Monitor)_settings.Monitor, _settings.Brightness);
        BuildDisplayMenus();
    }

    void ApplyDisplay() => _runner.Post(m => m.SetDisplay((CpcMachine.Monitor)_settings.Monitor, _settings.Brightness));

    void BuildDisplayMenus()
    {
        MonitorMenu.Items.Clear();
        foreach (var (label, value) in Monitors)
        {
            var item = new MenuItem { Header = label, ToggleType = MenuItemToggleType.Radio, GroupName = "monitor", IsChecked = value == _settings.Monitor };
            item.Click += (_, _) => { _settings.Monitor = value; ApplyDisplay(); BuildDisplayMenus(); };
            MonitorMenu.Items.Add(item);
        }
        BrightnessMenu.Items.Clear();
        foreach (int level in BrightnessLevels)
        {
            var item = new MenuItem
            {
                Header = level == 10 ? "100 % (normale)" : $"{level * 10} %",
                ToggleType = MenuItemToggleType.Radio, GroupName = "brightness", IsChecked = level == _settings.Brightness,
            };
            item.Click += (_, _) => { _settings.Brightness = level; ApplyDisplay(); BuildDisplayMenus(); };
            BrightnessMenu.Items.Add(item);
        }
        ScanlinesMenu.Items.Clear();
        foreach (var (label, value) in ScanlineLevels)
        {
            var item = new MenuItem { Header = label, ToggleType = MenuItemToggleType.Radio, GroupName = "scanlines", IsChecked = value == _settings.Scanlines };
            item.Click += (_, _) => { _settings.Scanlines = value; Screen.Scanlines = value / 100.0; BuildDisplayMenus(); };
            ScanlinesMenu.Items.Add(item);
        }
    }

    void OnKeepAspect(object sender, RoutedEventArgs e)
    {
        _settings.KeepAspect = !_settings.KeepAspect;
        Screen.KeepAspect = _settings.KeepAspect;
        KeepAspectItem.IsChecked = _settings.KeepAspect;
        IntegerScaleItem.IsEnabled = _settings.KeepAspect;
    }

    void OnIntegerScale(object sender, RoutedEventArgs e)
    {
        _settings.IntegerScale = !_settings.IntegerScale;
        Screen.IntegerScale = _settings.IntegerScale;
        IntegerScaleItem.IsChecked = _settings.IntegerScale;
    }
}
