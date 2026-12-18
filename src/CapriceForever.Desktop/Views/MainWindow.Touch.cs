// Touch screens (Android, and tactile PCs): the visual keyboard of the CPC below the screen (portrait) or at its
// right (landscape), and the touch joystick over the screen, with its transparency (menu Entrées).
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    static readonly int[] TouchTransparencies = { 10, 25, 40, 50, 60, 75, 90 };

    void InitTouch()
    {
        // keys of the visual keyboard and the touch joystick go to the CPC
        VirtualKeyboard.CpcKeyDown += code => _runner.Post(m => m.PressMatrixKey(code));
        VirtualKeyboard.CpcKeyUp += code => _runner.Post(m => m.ReleaseMatrixKey(code));
        TouchJoystickPad.MaskChanged += mask => _joysticks.TouchMask = mask;

        foreach (int t in TouchTransparencies)
        {
            var item = new MenuItem { Header = $"{t} %", ToggleType = MenuItemToggleType.Radio, GroupName = "touchTransparency", Tag = t };
            item.Click += (_, _) => SetTouchTransparency(t);
            TouchTransparencyMenu.Items.Add(item);
        }
        SetTouchTransparency(_settings.TouchJoystickTransparency);
        ShowVirtualKeyboard(_settings.VirtualKeyboard ?? OperatingSystem.IsAndroid());
        ShowTouchJoystick(_settings.TouchJoystick);

        ScreenArea.SizeChanged += (_, _) => PlaceVirtualKeyboard();
        // language of the labels: that of the machine
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => UpdateVirtualKeyboardLayout());
        timer.Start();
        UpdateVirtualKeyboardLayout();
    }

    void OnVirtualKeyboard(object sender, RoutedEventArgs e) => ShowVirtualKeyboard(!VirtualKeyboardHost.IsVisible);
    void OnTouchJoystick(object sender, RoutedEventArgs e) => ShowTouchJoystick(!TouchJoystickPad.IsVisible);

    /// <summary>Shows or hides the visual keyboard of the CPC (Entrées > Afficher le clavier visuel du CPC).</summary>
    public void ShowVirtualKeyboard(bool show)
    {
        if (!show) VirtualKeyboard.ReleaseAll();
        VirtualKeyboardHost.IsVisible = show;
        VirtualKeyboardItem.IsChecked = show;
        _settings.VirtualKeyboard = show;
        PlaceVirtualKeyboard();
    }

    /// <summary>Shows or hides the touch joystick (Entrées > Afficher le joystick tactile).</summary>
    public void ShowTouchJoystick(bool show)
    {
        if (!show) TouchJoystickPad.ReleaseAll();
        TouchJoystickPad.IsVisible = show;
        TouchJoystickItem.IsChecked = show;
        TouchTransparencyMenu.IsEnabled = show;
        _settings.TouchJoystick = show;
    }

    public void SetTouchTransparency(int percent)
    {
        percent = Math.Clamp(percent, 0, 95);
        _settings.TouchJoystickTransparency = percent;
        TouchJoystickPad.Transparency = percent;
        foreach (var i in TouchTransparencyMenu.Items.OfType<MenuItem>()) i.IsChecked = (int)i.Tag == percent;
    }

    /// <summary>Portrait (taller than wide): keyboard below the screen; landscape: at its right.</summary>
    void PlaceVirtualKeyboard()
    {
        if (!VirtualKeyboardHost.IsVisible) return;
        double w = ScreenArea.Bounds.Width, h = ScreenArea.Bounds.Height;
        if (w <= 0 || h <= 0) return;
        bool portrait = h > w;
        VirtualKeyboard.Stacked = !portrait;
        DockPanel.SetDock(VirtualKeyboardHost, portrait ? Dock.Bottom : Dock.Right);
        double pad = 8;
        if (portrait)
        {
            VirtualKeyboardHost.Width = double.NaN;
            VirtualKeyboardHost.Height = Math.Min(h * 0.45, w / VirtualKeyboard.AspectRatio + pad);
        }
        else
        {
            VirtualKeyboardHost.Height = double.NaN;
            VirtualKeyboardHost.Width = Math.Min(w * 0.45, h * VirtualKeyboard.AspectRatio + pad);
        }
    }

    void UpdateVirtualKeyboardLayout()
    {
        var p = _profile;
        if (p == null || p.Device < 0 || p.Device >= MachineProfile.DeviceNames.Length) return;
        string name = MachineProfile.DeviceNames[p.Device];
        VirtualKeyboard.Layout = name.EndsWith("_FR", StringComparison.Ordinal) ? 1 : name.EndsWith("_SP", StringComparison.Ordinal) ? 2 : 0;
    }

    // ------------------------------------------------------------------ tests
    public CpcVirtualKeyboard VirtualKeyboardForTest => VirtualKeyboard;
    public TouchJoystick TouchJoystickForTest => TouchJoystickPad;
    public string KeyboardPlacementForTest => VirtualKeyboardHost.IsVisible
        ? $"{DockPanel.GetDock(VirtualKeyboardHost)} {VirtualKeyboardHost.Bounds.Width:0}x{VirtualKeyboardHost.Bounds.Height:0}, écran {Screen.Bounds.Width:0}x{Screen.Bounds.Height:0}"
        : "caché";
}
