// Game controllers, keyboard as joystick, maximum speed and sound amplification.
using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    readonly JoystickInput _joysticks = new();
    static readonly double[] Gains = { 1, 1.5, 2, 3, 4 };

    void InitInput()
    {
        _joysticks.StartIsSpace = _settings.StartIsSpace;
        StartSpaceItem.IsChecked = _settings.StartIsSpace;
        KeyboardJoystickItem.IsChecked = _settings.KeyboardJoystick;
        _runner.InputUpdate += _joysticks.Update;
        _runner.Gain = _settings.Gain;
        foreach (double g in Gains)
        {
            var item = new MenuItem
            {
                Header = g == 1 ? "x1 (niveau d'origine)" : $"x{g}",
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "gain",
                Tag = g,
                IsChecked = Math.Abs(g - _settings.Gain) < 0.01,
            };
            item.Click += (_, _) =>
            {
                _settings.Gain = g;
                _runner.Gain = g;
                foreach (var i in GainMenu.Items.OfType<MenuItem>()) i.IsChecked = (double)i.Tag == g;
            };
            GainMenu.Items.Add(item);
        }
        JoystickMenu.SubmenuOpened += (_, _) => UpdateControllersItem();
        Closed += (_, _) => _joysticks.Dispose();
    }

    void UpdateControllersItem()
    {
        var names = _joysticks.ControllerNames;
        ControllersItem.Header = !_joysticks.Available ? "Manettes indisponibles (SDL)" :
            names.Length == 0 ? "Aucune manette détectée" :
            string.Join("\n", names.Select((n, i) => $"Joystick {i + 1} : {n}"));
    }

    /// <summary>Keyboard as joystick: arrows = directions, left Ctrl = fire 1, left Alt = fire 2.</summary>
    bool KeyboardJoystickKey(KeyEventArgs e, bool down)
    {
        if (!_settings.KeyboardJoystick) return false;
        int bit = e.PhysicalKey switch
        {
            PhysicalKey.ArrowUp => JoystickInput.Up,
            PhysicalKey.ArrowDown => JoystickInput.Down,
            PhysicalKey.ArrowLeft => JoystickInput.Left,
            PhysicalKey.ArrowRight => JoystickInput.Right,
            PhysicalKey.ControlLeft => JoystickInput.Fire1,
            PhysicalKey.AltLeft => JoystickInput.Fire2,
            _ => 0,
        };
        if (bit == 0) return false;
        if (down) _joysticks.KeyboardMask |= bit; else _joysticks.KeyboardMask &= ~bit;
        e.Handled = true;
        return true;
    }

    KeyboardMappingWindow _keyboardMapping;

    void OnKeyboardMapping(object sender, RoutedEventArgs e) => OpenKeyboardMapping();

    /// <summary>Opens the window to redefine the keys (one only).</summary>
    public KeyboardMappingWindow OpenKeyboardMapping()
    {
        if (_keyboardMapping != null) { _keyboardMapping.Activate(); return _keyboardMapping; }
        _keyboardMapping = new KeyboardMappingWindow(this);
        WindowPlacement.Attach(_keyboardMapping, "Clavier", _settings);
        // new mapping: no CPC key may stay pressed by the old one
        _keyboardMapping.Saved += ReleaseAllKeys;
        _keyboardMapping.Closed += (_, _) => _keyboardMapping = null;
        _keyboardMapping.Show(this);
        return _keyboardMapping;
    }

    void OnKeyboardJoystick(object sender, RoutedEventArgs e)
    {
        _settings.KeyboardJoystick = !_settings.KeyboardJoystick;
        KeyboardJoystickItem.IsChecked = _settings.KeyboardJoystick;
        _joysticks.KeyboardMask = 0;
        UpdateStatus();
        Screen.Focus();
    }

    void OnStartSpace(object sender, RoutedEventArgs e)
    {
        _settings.StartIsSpace = !_settings.StartIsSpace;
        _joysticks.StartIsSpace = _settings.StartIsSpace;
        StartSpaceItem.IsChecked = _settings.StartIsSpace;
    }

    void OnTurbo(object sender, RoutedEventArgs e)
    {
        _runner.Turbo = !_runner.Turbo;
        TurboItem.IsChecked = _runner.Turbo;
        UpdateStatus();
        Screen.Focus();
    }

    void OnJoystickTest(object sender, RoutedEventArgs e)
    {
        var text = new TextBlock { FontFamily = new Avalonia.Media.FontFamily("Consolas, DejaVu Sans Mono, monospace"), MinWidth = 520, MinHeight = 160 };
        var dlg = new Window
        {
            Icon = Icon,
            Title = "Test des manettes",
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(16),
                Children =
                {
                    new TextBlock { Text = "Appuyez sur les boutons et la croix de la manette : leur état s'affiche en direct.", Margin = new Avalonia.Thickness(0, 0, 0, 12) },
                    text,
                },
            },
        };
        _joysticks.DiagnosticEnabled = true;
        var timer = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(100), Avalonia.Threading.DispatcherPriority.Background,
            (_, _) => text.Text = _joysticks.Diagnostic);
        timer.Start();
        WindowPlacement.Attach(dlg, "TestManettes", _settings);
        dlg.Closed += (_, _) => { timer.Stop(); _joysticks.DiagnosticEnabled = false; Screen.Focus(); };
        dlg.Show(this);
    }

    void OnJoystickHelp(object sender, RoutedEventArgs e) => ShowMessage("Manettes",
        "Les manettes (Xbox, PlayStation, etc.) sont reconnues automatiquement, même branchées en cours de partie.\n" +
        "La première manette est le joystick 1 du CPC, la deuxième le joystick 2.\n\n" +
        "Croix ou stick gauche : directions\n" +
        "A, X ou gâchette droite : feu 1\n" +
        "B, Y ou gâchette gauche : feu 2\n" +
        "START : touche ESPACE du CPC (option du menu)\n\n" +
        "Clavier comme joystick (F8) : flèches = directions, Ctrl gauche = feu 1, Alt gauche = feu 2.\n" +
        "Vitesse maximale (F9) : accélère l'émulation, pratique pour les chargements cassette.");
}
