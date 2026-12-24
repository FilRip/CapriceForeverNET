// Touch screens (Android, and tactile PCs): the visual keyboard of the CPC below the screen (portrait) or at its
// right (landscape), and the touch joystick over the screen, with its transparency (menu Entrées).
// Shortcuts (Machine > Afficher raccourcis pour voir le menu et le clavier): ▶ in the keyboard hides the keyboard
// and the menu at once; then ◀ over the screen (at its right, as transparent as the touch joystick) shows them.
using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    static readonly int[] TouchTransparencies = [10, 25, 40, 50, 60, 75, 90];

    void InitTouch()
    {
        InitPhoneKeyboard();
        // keys of the visual keyboard and the touch joystick go to the CPC
        VirtualKeyboard.CpcKeyDown += code => _runner.Post(m => m.PressMatrixKey(code));
        VirtualKeyboard.CpcKeyUp += code => _runner.Post(m => m.ReleaseMatrixKey(code));
        TouchJoystickPad.MaskChanged += mask => _joysticks.TouchMask = mask;

        foreach (int t in TouchTransparencies)
        {
            MenuItem item = new() { Header = $"{t} %", ToggleType = MenuItemToggleType.Radio, GroupName = "touchTransparency", Tag = t };
            item.Click += (_, _) => SetTouchTransparency(t);
            TouchTransparencyMenu.Items.Add(item);
        }
        SetTouchTransparency(_settings.TouchJoystickTransparency);
        ShowVirtualKeyboard(_settings.VirtualKeyboard ?? (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()));
        ShowTouchJoystick(_settings.TouchJoystick);

        ScreenArea.SizeChanged += (_, _) =>
        {
            PlaceVirtualKeyboard();
            UpdateChromeShortcut();
        };
        InitChromeShortcuts();
        // language of the labels: that of the machine
        DispatcherTimer timer = new(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => UpdateVirtualKeyboardLayout());
        timer.Start();
        UpdateVirtualKeyboardLayout();
    }

    void OnVirtualKeyboard(object sender, RoutedEventArgs e) => ShowVirtualKeyboard(_settings.VirtualKeyboard != true);
    void OnTouchJoystick(object sender, RoutedEventArgs e) => ShowTouchJoystick(!TouchJoystickPad.IsVisible);

    /// <summary>Shows or hides the visual keyboard of the CPC (Entrées > Afficher le clavier visuel du CPC).</summary>
    public void ShowVirtualKeyboard(bool show)
    {
        if (!show)
            VirtualKeyboard.ReleaseAll();
        VirtualKeyboardHost.IsVisible = show;
        VirtualKeyboardItem.IsChecked = show;
        _settings.VirtualKeyboard = show;
#if !MOBILE
        if (show && _chromeHiddenByShortcut)
        {
            _chromeHiddenByShortcut = false;
            UpdateChromeShortcut();
        }
#endif
        PlaceVirtualKeyboard();
    }

    /// <summary>Shows or hides the touch joystick (Entrées > Afficher le joystick tactile).</summary>
    public void ShowTouchJoystick(bool show)
    {
        if (!show)
            TouchJoystickPad.ReleaseAll();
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
        UpdateChromeShortcut();
        foreach (MenuItem i in TouchTransparencyMenu.Items.OfType<MenuItem>())
            i.IsChecked = (int)i.Tag == percent;
    }

    /// <summary>Portrait (taller than wide): keyboard below the screen; landscape: at its right.</summary>
    void PlaceVirtualKeyboard()
    {
#if MOBILE
        // Android, iOS: the keyboard is a tab, with the windows (MainWindow.Mobile.cs)
        UpdateMobileDock();
#else
        if (!VirtualKeyboardHost.IsVisible)
            return;
        double w = ScreenArea.Bounds.Width, h = ScreenArea.Bounds.Height;
        if (w <= 0 || h <= 0)
            return;
        bool portrait = h > w;
        VirtualKeyboard.Stacked = !portrait;
        DockPanel.SetDock(VirtualKeyboardHost, portrait ? Dock.Bottom : Dock.Right);
        double pad = 8;
        if (portrait)
        {
            VirtualKeyboardHost.Width = double.NaN;
            VirtualKeyboardHost.Height = Math.Min(h * 0.45, w / VirtualKeyboard.AspectRatio + pad + KeyboardRewindBarHeight);
        }
        else
        {
            VirtualKeyboardHost.Height = double.NaN;
            VirtualKeyboardHost.Width = Math.Min(w * 0.45, (h - KeyboardRewindBarHeight) * VirtualKeyboard.AspectRatio + pad);
        }
#endif
    }

    // ------------------------------------------------------------------ ▶ / ◀ shortcuts
#if !MOBILE
    bool _chromeHiddenByShortcut;        // PC: ▶ pressed (Android: the state of the Back key, MainWindow.Mobile.cs)
#endif

    void InitChromeShortcuts()
    {
        ShowChromeButton.Child = CpcVirtualKeyboard.Arrow(left: true, 10);
        ShowChromeButton.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        ShowChromeButton.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            ShowChromeByShortcut();
        };
        VirtualKeyboard.HideRequested += HideChromeByShortcut;
#if MOBILE
        // iOS: no Back key, ◀ is the only way to see the menu again: always there
        if (OperatingSystem.IsIOS())
        {
            _settings.ChromeShortcuts = true;
            ChromeShortcutsItem.IsVisible = false;
        }
#endif
        ChromeShortcutsItem.IsChecked = _settings.ChromeShortcuts;
        VirtualKeyboard.ShowHideKey = _settings.ChromeShortcuts;
    }

    void OnChromeShortcuts(object sender, RoutedEventArgs e)
    {
        _settings.ChromeShortcuts = !_settings.ChromeShortcuts;
        ChromeShortcutsItem.IsChecked = _settings.ChromeShortcuts;
        VirtualKeyboard.ShowHideKey = _settings.ChromeShortcuts;
        UpdateChromeShortcut();
    }

    /// <summary>▶: the keyboard and the menu hidden at once.</summary>
    void HideChromeByShortcut()
    {
#if MOBILE
        SetChrome(false);
#else
        _chromeHiddenByShortcut = true;
        VirtualKeyboard.ReleaseAll();
        VirtualKeyboardHost.IsVisible = false;
        MenuBar.IsVisible = false;
        ShowMenuItem.IsChecked = false;
        UpdateChromeShortcut();
        Screen.Focus();
#endif
    }

    /// <summary>◀: the keyboard and the menu shown again.</summary>
    void ShowChromeByShortcut()
    {
#if MOBILE
        SetChrome(true);
#else
        _chromeHiddenByShortcut = false;
        MenuBar.IsVisible = true;
        ShowMenuItem.IsChecked = true;
        VirtualKeyboardHost.IsVisible = _settings.VirtualKeyboard == true;
        PlaceVirtualKeyboard();
        UpdateChromeShortcut();
#endif
    }

    /// <summary>◀ shown when the keyboard and the menu are hidden; 1 key wide, 3 high, like ▶.</summary>
    void UpdateChromeShortcut()
    {
#if MOBILE
        bool hidden = !_chromeVisible;
#else
        bool hidden = _chromeHiddenByShortcut;
#endif
        ShowChromeButton.IsVisible = _settings.ChromeShortcuts && hidden;
        if (!ShowChromeButton.IsVisible)
            return;
        // the size of the keys of the keyboard when it was shown; before: 7 % of the screen
        double key = VirtualKeyboard.KeyPixelSize;
        if (key <= 0)
            key = Math.Max(24, Math.Min(ScreenArea.Bounds.Width, ScreenArea.Bounds.Height) * 0.07);
        ShowChromeButton.Width = key;
        ShowChromeButton.Height = key * 3;
        if (ShowChromeButton.Child is Control arrow)
        {
            arrow.Width = key * 0.5;
            arrow.Height = key;
        }
        ShowChromeButton.Opacity = 1 - _settings.TouchJoystickTransparency / 100.0;
    }

    void UpdateVirtualKeyboardLayout()
    {
        MachineProfile p = _profile;
        if (p == null || p.Device < 0 || p.Device >= MachineProfile.DeviceNames.Length)
            return;
        string name = MachineProfile.DeviceNames[p.Device];
        VirtualKeyboard.Layout = name.EndsWith("_FR", StringComparison.Ordinal) ? 1 : name.EndsWith("_SP", StringComparison.Ordinal) ? 2 : 0;
    }

    // ------------------------------------------------------------------ tests
    public CpcVirtualKeyboard VirtualKeyboardForTest => VirtualKeyboard;
    public TouchJoystick TouchJoystickForTest => TouchJoystickPad;
    public Control ShowChromeButtonForTest => ShowChromeButton;
    public string KeyboardPlacementForTest => VirtualKeyboardHost.IsVisible
        ? $"{DockPanel.GetDock(VirtualKeyboardHost)} {VirtualKeyboardHost.Bounds.Width:0}x{VirtualKeyboardHost.Bounds.Height:0}, écran {Screen.Bounds.Width:0}x{Screen.Bounds.Height:0}"
        : Lang.T("Main.Hidden");
}
