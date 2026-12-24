// Z80 debugger > Paramètres de l'assistant: one checkbox by option of the assistant (used when "Activer l'assistant"
// is checked): comments on the calls to the firmware, on the variables of the system and the screen, on the hardware
// and the code, the texts and the tables of bytes found as data (db), the code coverage (the bytes that ran are code).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Debug;

namespace CapriceForever.Desktop.Views;

public sealed class AssistantSettingsWindow : Window
{
    readonly CheckBox _firmware = new() { Content = Lang.T("Debugger.AssistFirmware") };
    readonly CheckBox _system = new() { Content = Lang.T("Debugger.AssistSystem") };
    readonly CheckBox _texts = new() { Content = Lang.T("Debugger.AssistTexts") };
    readonly CheckBox _hardware = new() { Content = Lang.T("Debugger.AssistHardware") };
    readonly CheckBox _coverage = new() { Content = Lang.T("Debugger.AssistCoverage") };

    /// <summary>OK: the options checked; null: cancelled.</summary>
    public AssistantOptions Result { get; private set; }

    public AssistantSettingsWindow(AssistantOptions options)
    {
        Title = Lang.T("Debugger.AssistantSettings");
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _firmware.IsChecked = options.Firmware;
        _system.IsChecked = options.SystemVariables;
        _texts.IsChecked = options.Texts;
        _hardware.IsChecked = options.Hardware;
        _coverage.IsChecked = options.Coverage;
        ToolTip.SetTip(_firmware, Lang.T("Debugger.AssistFirmwareTip"));
        ToolTip.SetTip(_system, Lang.T("Debugger.AssistSystemTip"));
        ToolTip.SetTip(_texts, Lang.T("Debugger.AssistTextsTip"));
        ToolTip.SetTip(_hardware, Lang.T("Debugger.AssistHardwareTip"));
        ToolTip.SetTip(_coverage, Lang.T("Debugger.AssistCoverageTip"));

        Button ok = new() { Content = "OK", MinWidth = 90, IsDefault = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true };
        ok.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            MaxWidth = 560,
            Children =
            {
                new TextBlock { Text = Lang.T("Debugger.AssistHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 4) },
                _firmware,
                _system,
                _texts,
                _hardware,
                _coverage,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0),
                    Children = { ok, cancel },
                },
            },
        };
    }

    void Accept()
    {
        Result = new AssistantOptions
        {
            Firmware = _firmware.IsChecked == true,
            SystemVariables = _system.IsChecked == true,
            Texts = _texts.IsChecked == true,
            Hardware = _hardware.IsChecked == true,
            Coverage = _coverage.IsChecked == true,
        };
        Close();
    }

    /// <summary>For the tests: the boxes checked, then OK.</summary>
    public void AcceptForTest(bool firmware, bool system, bool texts, bool hardware, bool coverage = true)
    {
        _coverage.IsChecked = coverage;
        _firmware.IsChecked = firmware;
        _system.IsChecked = system;
        _texts.IsChecked = texts;
        _hardware.IsChecked = hardware;
        Accept();
    }
}
