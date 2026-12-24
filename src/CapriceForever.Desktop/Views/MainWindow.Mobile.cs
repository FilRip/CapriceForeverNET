// Android and iOS: the main window is the whole application.
// - At the start, the screen of the CPC takes the whole screen of the phone.
// - The Back key shows the menu and the visual keyboard of the CPC (below the screen in portrait, at its right in
//   landscape); pressed again, it hides them. Two presses in less than one second quit.
// - iOS has no Back key: ◀ over the screen shows them, ▶ of the keyboard (or Affichage > Voir le menu) hides
//   them, the two always there; an application of iOS does not quit itself (no Fichier > Quitter).
// - The other windows (Débogueur Z80, Réglages, messages...) are tabs in the same place as the keyboard: the
//   keyboard is the first tab (when it is shown: Entrées > Afficher le clavier visuel du CPC).
// - The status bar is just below the image of the CPC (which gets smaller, with its proportions, the two centred
//   together), shown or not by Affichage > Voir la barre d'état only (with the menu hidden too).
#if MOBILE
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Desktop.Mobile;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow : IMobileWindowHost
{
    Border _mobileDock;
    Grid _mobileDockGrid;
    ScrollViewer _tabStripScroll;
    StackPanel _tabStrip;
    Panel _tabPages;
    readonly List<MobileWindow> _mobileWindows = [];
    readonly Dictionary<MobileWindow, Border> _mobilePages = [];
    MobileWindow _activeWindow;          // null: the keyboard
    bool _chromeVisible;
    long _lastBack = -100_000;
    long _lastBackCall = -100_000;
    bool _pausedInBackground;
    bool _quietTabs;                     // windows opened again at the start: no menu shown for them

    static readonly IBrush TabBackground = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A));
    static readonly IBrush TabActiveBackground = new SolidColorBrush(Color.FromRgb(0x3C, 0x5A, 0x8C));

    void InitMobile()
    {
        IsMainView = true;
        IsVisible = true;
        MobileWindow.Host = this;

        // the place of the keyboard becomes that of the tabs: the keyboard, then the windows
        ScreenArea.Children.Remove(VirtualKeyboardHost);
        _tabStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(2, 2, 2, 0) };
        _tabStripScroll = new ScrollViewer
        {
            Content = _tabStrip,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsVisible = false,
        };
        _tabPages = new Panel();
        _tabPages.Children.Add(VirtualKeyboardHost);
        _mobileDockGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        _mobileDockGrid.Children.Add(_tabStripScroll);
        Grid.SetRow(_tabPages, 1);
        _mobileDockGrid.Children.Add(_tabPages);
        _mobileDock = new Border { Background = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18)), Child = _mobileDockGrid, IsVisible = false };
        ScreenArea.Children.Insert(0, _mobileDock);

        // the status bar just below the image of the CPC (not below the keyboard), with or without the menu
        if (StatusBar.Parent is Panel statusParent && Screen.Parent is Panel screenPanel)
        {
            statusParent.Children.Remove(StatusBar);
            StatusBar.VerticalAlignment = VerticalAlignment.Top;
            screenPanel.Children.Add(StatusBar);
            screenPanel.SizeChanged += (_, _) => PlaceStatusBar();
            StatusBar.SizeChanged += (_, _) => PlaceStatusBar();
        }

        // no window to put in full screen, no F1/F11: the Back key shows the menu
        FullScreenItem.IsVisible = false;
        ShowMenuItem.IsVisible = false;
        // the folder of the application can not be opened in a file manager
        OpenSnapshotsFolderItem.IsVisible = false;

        if (OperatingSystem.IsIOS())
        {
            ShowMenuItem.IsVisible = true;     // with ▶, the way to hide the menu without the keyboard
            QuitItem.IsVisible = false;
        }

        // the documents chosen at the previous starts (disks inserted again...) are linked again to their copy
        Opened += (_, _) =>
        {
            _ = PickedFiles.Restore(StorageProvider);
            // iOS: no status bar, and the CPC kept out of the notch and the rounded corners (Android: MainActivity)
            if (OperatingSystem.IsIOS() && TopLevel.GetTopLevel(this)?.InsetsManager is { } insets)
            {
                insets.DisplayEdgeToEdgePreference = false;
                insets.IsSystemBarVisible = false;
            }
        };
        // iOS: the files saved go in the folder of the application seen in the Files app (no "save" dialog box)
        PickedFiles.SavedInDocuments = name => Dispatcher.UIThread.Post(() => Flash(Lang.F("Main.SavedInFiles", name)));

        SetChrome(false);
    }

    // ------------------------------------------------------------------ Back key, background
    /// <summary>
    /// The Back key of Android: shows the menu and the keyboard, or hides them; two presses in less than one second
    /// quit.
    /// </summary>
    public void OnBackPressed()
    {
        long now = Environment.TickCount64;
        // the same press can come twice (key, then the Back callback of Android): no one lasts less than 120 ms
        if (now - _lastBackCall < 120)
            return;
        _lastBackCall = now;
        if (now - _lastBack < 1000)
        {
            _lastBack = -100_000;
            Close();
            return;
        }
        _lastBack = now;
        SetChrome(!_chromeVisible);
    }

    /// <summary>
    /// The Back key of Android, as a key: Escape, but not the Escape key of a keyboard. It is taken before the CPC
    /// and the controls (focus on the screen of the CPC, in a menu...), which would keep it from Android.
    /// (iOS has no Back key: there, Escape is that of the keyboard of an iPad.)
    /// </summary>
    static bool IsBackKey(Avalonia.Input.KeyEventArgs e) =>
        !OperatingSystem.IsIOS() &&
        e.Key == Avalonia.Input.Key.Escape && e.PhysicalKey != Avalonia.Input.PhysicalKey.Escape;

    /// <summary>The menu, the status bar and the tabs (keyboard, windows) shown, or the CPC in full screen.</summary>
    void SetChrome(bool visible)
    {
        _chromeVisible = visible;
        MenuBar.IsVisible = visible;
        StatusBar.IsVisible = _settings.ShowStatusBar;
        ShowMenuItem.IsChecked = visible;
        if (!visible)
            VirtualKeyboard.ReleaseAll();
        UpdateMobileDock();
        UpdateChromeShortcut();
        PlaceStatusBar();
        Screen.Focus();
    }

    /// <summary>The application goes in the background (Home key, call...): the CPC waits, what it wrote is saved.</summary>
    public void OnAppPaused()
    {
        RaiseAppActivation(false);
        if (!_runner.Paused)
        {
            _runner.Paused = true;
            _pausedInBackground = true;
        }
        _settings.DiskA = _diskPaths[0];
        _settings.DiskB = _diskPaths[1];
        _settings.Tape = _tapePath;
        _settings.Save();
        PickedFiles.Flush();
    }

    public void OnAppResumed()
    {
        RaiseAppActivation(true);
        if (_pausedInBackground)
        {
            _runner.Paused = false;
            _pausedInBackground = false;
        }
    }

    // ------------------------------------------------------------------ windows in tabs
    void IMobileWindowHost.ShowWindow(MobileWindow window)
    {
        if (_mobilePages.ContainsKey(window))
        {
            ActivateTab(window);
            return;
        }
        Border page = new() { Child = window };
        _mobileWindows.Add(window);
        _mobilePages[window] = page;
        _tabPages.Children.Add(page);
        ActivateTab(window);
    }

    void IMobileWindowHost.ActivateWindow(MobileWindow window) => ActivateTab(window);

    void IMobileWindowHost.RemoveWindow(MobileWindow window)
    {
        if (!_mobilePages.Remove(window, out Border page))
            return;
        _mobileWindows.Remove(window);
        page.Child = null;
        _tabPages.Children.Remove(page);
        window.SetActive(false);
        if (_activeWindow == window)
            _activeWindow = window.Owner is { IsMainView: false, IsOpen: true } owner ? owner : _mobileWindows.LastOrDefault();
        UpdateMobileDock();
    }

    void IMobileWindowHost.TitleChanged(MobileWindow window) => UpdateMobileDock();

    void ActivateTab(MobileWindow window)
    {
        _activeWindow = window;
        // a window opened (a message too) is seen: the menu and the tabs are shown
        if (_chromeVisible || _quietTabs)
            UpdateMobileDock();
        else
            SetChrome(true);
    }

    bool KeyboardTab => _settings.VirtualKeyboard == true;

    /// <summary>Tabs, page shown, place and size of the tabs.</summary>
    void UpdateMobileDock()
    {
        if (_mobileDock == null)
            return;
        if (_activeWindow != null && !_mobilePages.ContainsKey(_activeWindow))
            _activeWindow = null;
        if (_activeWindow == null && !KeyboardTab)
            _activeWindow = _mobileWindows.LastOrDefault();

        // the tabs: shown only when there is a window
        _tabStrip.Children.Clear();
        if (_mobileWindows.Count > 0)
        {
            if (KeyboardTab)
                _tabStrip.Children.Add(MakeTab(Lang.T("Main.Keyboard"), null));
            foreach (Window w in _mobileWindows)
                _tabStrip.Children.Add(MakeTab(string.IsNullOrEmpty(w.Title) ? Lang.T("Main.Window") : w.Title, w));
        }
        _tabStripScroll.IsVisible = _mobileWindows.Count > 0;

        VirtualKeyboardHost.IsVisible = KeyboardTab && _activeWindow == null;
        foreach ((Window w, Border page) in _mobilePages)
        {
            page.IsVisible = w == _activeWindow;
            w.SetActive(w == _activeWindow);
        }
        _mobileDock.IsVisible = _chromeVisible && (KeyboardTab || _mobileWindows.Count > 0);
        PlaceMobileDock();
    }

    Control MakeTab(string title, MobileWindow window)
    {
        bool active = window == _activeWindow;
        TextBlock label = new() { Text = title, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Foreground = Brushes.White };
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(label);
        if (window != null)
        {
            Button close = new()
            {
                Content = "✕",
                Padding = new Thickness(6, 0),
                MinHeight = 0,
                FontSize = 12,
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
            };
            close.Click += (_, e) =>
            {
                e.Handled = true;
                window.Close();
            };
            content.Children.Add(close);
        }
        Button tab = new()
        {
            Content = content,
            Padding = new Thickness(10, 4, 4, 4),
            MinHeight = 0,
            CornerRadius = new CornerRadius(4, 4, 0, 0),
            Background = active ? TabActiveBackground : TabBackground,
        };
        tab.Click += (_, _) =>
        {
            _activeWindow = window;
            UpdateMobileDock();
        };
        return tab;
    }

    /// <summary>Height of the status bar (its margin, which places it below the image, not counted).</summary>
    double StatusBarHeight() => StatusBar.Bounds.Height > 0 ? StatusBar.Bounds.Height
        : Math.Max(0, StatusBar.DesiredSize.Height - StatusBar.Margin.Top - StatusBar.Margin.Bottom);

    /// <summary>
    /// The status bar just below the image of the CPC: the image gets smaller (with its proportions) so that the two
    /// fit, and they are centred together; the touch joystick stays above the bar.
    /// </summary>
    void PlaceStatusBar()
    {
        if (StatusBar.Parent is not Panel panel)
            return;
        double w = panel.Bounds.Width, h = panel.Bounds.Height;
        if (!StatusBar.IsVisible || w <= 0 || h <= 0)
        {
            Screen.VerticalAlignment = VerticalAlignment.Stretch;
            Screen.Height = double.NaN;
            Screen.Margin = default;
            TouchJoystickPad.Margin = default;
            return;
        }
        double bar = StatusBarHeight();
        double image = h - bar;
        if (_settings.KeepAspect)
            image = Math.Min(image, w / CpcScreen.AspectRatio);
        image = Math.Max(0, image);
        double top = Math.Max(0, (h - image - bar) / 2);
        Screen.VerticalAlignment = VerticalAlignment.Top;
        Screen.Height = image;
        Screen.Margin = new Thickness(0, top, 0, 0);
        StatusBar.Margin = new Thickness(0, top + image, 0, 0);
        // the touch joystick (its pads in the corners at the bottom) not over the bar when it is at the bottom
        double below = h - top - image - bar;
        TouchJoystickPad.Margin = new Thickness(0, 0, 0, below < bar * 3 ? below + bar : 0);
    }

    /// <summary>Portrait: the tabs below the screen; landscape: at its right.</summary>
    void PlaceMobileDock()
    {
        if (!_mobileDock.IsVisible)
            return;
        double w = ScreenArea.Bounds.Width, h = ScreenArea.Bounds.Height;
        if (w <= 0 || h <= 0)
        {
            Dispatcher.UIThread.Post(PlaceMobileDock, DispatcherPriority.Loaded);
            return;
        }
        bool portrait = h > w;
        // the pad (f0 to f9) and the cursors under the main block, below the screen too: the keys are bigger than
        // with the blocks side by side on the width of a phone
        VirtualKeyboard.Stacked = true;
        DockPanel.SetDock(_mobileDock, portrait ? Dock.Bottom : Dock.Right);
        double tabs = _tabStripScroll.IsVisible ? 34 : 0, pad = 8;
        // the status bar is below the screen of the CPC: the screen has that much less
        double status = StatusBar.IsVisible ? StatusBarHeight() : 0;
        if (StatusBar.IsVisible && status <= 0)
            Dispatcher.UIThread.Post(PlaceMobileDock, DispatcherPriority.Loaded);
        if (portrait)
        {
            _mobileDock.Width = double.NaN;
            _mobileDock.Height = _activeWindow == null
                ? Math.Min(h * 0.45, w / VirtualKeyboard.AspectRatio + pad + KeyboardRewindBarHeight) + tabs
                // a window: the place left by the screen of the CPC with its proportions
                : Math.Clamp(h - status - w / CpcScreen.AspectRatio, h * 0.35, h * 0.65);
        }
        else
        {
            _mobileDock.Height = double.NaN;
            _mobileDock.Width = _activeWindow == null
                ? Math.Min(w * 0.45, (h - tabs - KeyboardRewindBarHeight) * VirtualKeyboard.AspectRatio + pad)
                : Math.Clamp(w - (h - status) * CpcScreen.AspectRatio, w * 0.35, w * 0.6);
        }
    }

    // ------------------------------------------------------------------ tests
    public void ShowAboutForTest() => OnAbout(null, null);
    public void CloseActiveWindowForTest() => _activeWindow?.Close();
    public void ToggleKeepAspectForTest() => OnKeepAspect(null, null);
    public string MobileStateForTest =>
        $"menu {(MenuBar.IsVisible ? "visible" : "caché")}, onglets {(_mobileDock.IsVisible ? $"{DockPanel.GetDock(_mobileDock)} {_mobileDock.Bounds.Width:0}x{_mobileDock.Bounds.Height:0}" : "cachés")}" +
        $" [{(KeyboardTab ? "Clavier" + (_activeWindow == null ? "*" : "") : "")}{string.Concat(_mobileWindows.Select(x => " | " + x.Title + (x == _activeWindow ? "*" : "")))}]" +
        Lang.F("Main.ScreenX", Screen.Bounds.Width, Screen.Bounds.Height);
}
#endif
