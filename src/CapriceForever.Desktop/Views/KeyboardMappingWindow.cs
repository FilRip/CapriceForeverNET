// "Entrées > Redéfinir les touches du clavier": a complete CPC 6128 keyboard (with joystick 0); a CPC key is chosen
// with the mouse, then a key of the PC keyboard is pressed and given to it ("Affecter").
// The mapping is saved in keyboard.json (KeyboardMapper) and loaded at the next start.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop.Views;

public sealed class KeyboardMappingWindow : Window
{
    const double U = 50;        // width of a normal key
    const double H = 46;        // height of a key

    /// <summary>A key of the CPC: label, matrix code, position and size in keys.</summary>
    sealed record CpcKey(string Label, byte Code, double X, double Y, double W = 1, double Hk = 1);

    static byte M(int line, int bit) => (byte)(line << 4 | bit);

    static readonly List<CpcKey> Keys = BuildKeys();
    static readonly List<CpcKey> Joystick =
    [
        new("↑", M(9, 0), 1, 0), new("←", M(9, 2), 0, 1), new("F2", M(9, 4), 1, 1), new("F1", M(9, 5), 2, 1),
        new("→", M(9, 3), 3, 1), new("↓", M(9, 1), 1, 2),
    ];

    static List<CpcKey> BuildKeys()
    {
        List<CpcKey> k = [];
        void Row(double y, double x, params (string Label, byte Code, double W)[] keys)
        {
            foreach ((string label, byte code, double w) in keys)
            {
                k.Add(new(label, code, x, y, w));
                x += w;
            }
        }
        // main block (UK CPC 6128)
        Row(0, 0, ("ESC", M(8, 2), 1), ("1", M(8, 0), 1), ("2", M(8, 1), 1), ("3", M(7, 1), 1), ("4", M(7, 0), 1), ("5", M(6, 1), 1),
            ("6", M(6, 0), 1), ("7", M(5, 1), 1), ("8", M(5, 0), 1), ("9", M(4, 1), 1), ("0", M(4, 0), 1), ("-", M(3, 1), 1),
            ("↑ £", M(3, 0), 1), ("CLR", M(2, 0), 1), ("DEL", M(9, 7), 1));
        Row(1, 0, ("TAB", M(8, 4), 1.5), ("Q", M(8, 3), 1), ("W", M(7, 3), 1), ("E", M(7, 2), 1), ("R", M(6, 2), 1), ("T", M(6, 3), 1),
            ("Y", M(5, 3), 1), ("U", M(5, 2), 1), ("I", M(4, 3), 1), ("O", M(4, 2), 1), ("P", M(3, 3), 1), ("@", M(3, 2), 1), ("[", M(2, 1), 1));
        k.Add(new("RETURN", M(2, 2), 13.5, 1, 1.5, 2));
        Row(2, 0, ("CAPS", M(8, 6), 1.5), ("A", M(8, 5), 1), ("S", M(7, 4), 1), ("D", M(7, 5), 1), ("F", M(6, 5), 1), ("G", M(6, 4), 1),
            ("H", M(5, 4), 1), ("J", M(5, 5), 1), ("K", M(4, 5), 1), ("L", M(4, 4), 1), (":", M(3, 5), 1), (";", M(3, 4), 1), ("]", M(2, 3), 1));
        Row(3, 0, ("SHIFT", M(2, 5), 2), ("Z", M(8, 7), 1), ("X", M(7, 7), 1), ("C", M(7, 6), 1), ("V", M(6, 7), 1), ("B", M(6, 6), 1),
            ("N", M(5, 6), 1), ("M", M(4, 6), 1), (",", M(4, 7), 1), (".", M(3, 7), 1), ("/", M(3, 6), 1), ("\\", M(2, 6), 1), ("SHIFT ", M(2, 5), 2));
        Row(4, 0, ("CONTROL", M(2, 7), 1.75), ("COPY", M(1, 1), 1.75), ("", M(5, 7), 7.5), ("ENTER", M(0, 6), 4));
        // keypad and cursor keys
        double x = 15.3;
        Row(0, x, ("f7", M(1, 2), 1), ("f8", M(1, 3), 1), ("f9", M(0, 3), 1));
        Row(1, x, ("f4", M(2, 4), 1), ("f5", M(1, 4), 1), ("f6", M(0, 4), 1));
        Row(2, x, ("f1", M(1, 5), 1), ("f2", M(1, 6), 1), ("f3", M(0, 5), 1));
        Row(3, x, ("f0", M(1, 7), 1), ("↑", M(0, 0), 1), ("f.", M(0, 7), 1));
        Row(4, x, ("←", M(1, 0), 1), ("↓", M(0, 2), 1), ("→", M(0, 1), 1));
        return k;
    }

    // keys of the emulator (shortcuts): not given to the CPC
    static readonly HashSet<PhysicalKey> Reserved =
    [
        PhysicalKey.F1, PhysicalKey.F2, PhysicalKey.F3, PhysicalKey.F4, PhysicalKey.F5, PhysicalKey.F6, PhysicalKey.F7, PhysicalKey.F8,
        PhysicalKey.F9, PhysicalKey.F10, PhysicalKey.F11, PhysicalKey.F12, PhysicalKey.Pause,
    ];

    readonly Dictionary<PhysicalKey, byte> _map = KeyboardMapper.Current;
    readonly List<(CpcKey Key, Border Button, TextBlock Label, TextBlock Pc)> _buttons = [];
    readonly TextBlock _selectedText = new() { FontWeight = FontWeight.SemiBold };
    readonly TextBlock _currentText = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 380 };
    readonly TextBlock _pendingText = new() { FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x60, 0x50)), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _status = new() { FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 };
    readonly CheckBox _showMatrix = new()
    {
        Content = Lang.T("KeyboardMapping.AlsoShowLineBitKeyboardMatrixDirect"),
        IsVisible = KeyboardMapper.Layout == 3,
    };
    readonly TabStrip _layout = new()
    {
        ItemsSource = new[] { Lang.T("KeyboardMapping.UKKeyboard"), Lang.T("KeyboardMapping.FRKeyboardAZERTY"), Lang.T("KeyboardMapping.SPKeyboard"), Lang.T("KeyboardMapping.CPCCodes") },
        SelectedIndex = KeyboardMapper.Layout,
    };
    readonly Button _assign = new() { Content = Lang.T("KeyboardMapping.Assign"), IsEnabled = false };
    CpcKey _selected;
    PhysicalKey? _pending;

    static readonly IBrush KeyBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A));
    static readonly IBrush SelectedBrush = new SolidColorBrush(Color.FromRgb(0x1E, 0x6F, 0xD0));
    static readonly IBrush PcBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xD0, 0x40));

    public KeyboardMappingWindow(MainWindow main)
    {
        Title = Lang.T("KeyboardMapping.RedefineKeyboardKeys");
        Icon = main.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<TabStripItem>(x))
        {
            Setters = { new Avalonia.Styling.Setter(TemplatedControl.FontSizeProperty, 15.0), new Avalonia.Styling.Setter(TemplatedControl.PaddingProperty, new Thickness(10, 4)), new Avalonia.Styling.Setter(MinHeightProperty, 0.0) },
        });

        // the keyboard
        Canvas keyboard = new() { Width = 18.3 * U, Height = 5 * H };
        foreach (CpcKey key in Keys)
            keyboard.Children.Add(MakeKey(key, key.X * U, key.Y * H));
        Canvas joystick = new() { Width = 4 * U, Height = 3 * H };
        foreach (CpcKey key in Joystick)
            joystick.Children.Add(MakeKey(key, key.X * U, key.Y * H));
        _layout.SelectionChanged += (_, _) =>
        {
            if (_layout.SelectedIndex < 0)
                return;
            KeyboardMapper.Layout = _layout.SelectedIndex;
            KeyboardMapper.SaveLayout();
            _showMatrix.IsVisible = _layout.SelectedIndex == 3;
            RefreshKeys();
        };

        // choice panel
        Button remove = new() { Content = Lang.T("KeyboardMapping.RemovePCKeys") };
        _assign.Click += (_, _) => Assign();
        remove.Click += (_, _) => RemoveSelected();
        StackPanel choice = new()
        {
            Spacing = 6,
            Children =
            {
                _selectedText, _currentText,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = Lang.T("KeyboardMapping.PCKey"), VerticalAlignment = VerticalAlignment.Center }, _pendingText } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _assign, remove } },
                _status,
            },
        };
        TextBlock help = new()
        {
            FontSize = 12,
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 380,
            Text = Lang.T("KeyboardMapping.1ClickCPCKeyAboveN2PressPCKeyGiveN3") +
                   Lang.T("KeyboardMapping.UnderEachCPCKeyPCKeysThatPressTheir") +
                   Lang.T("KeyboardMapping.PressThemF2F12PauseStayReserved"),
        };

        Button defaults = new() { Content = Lang.T("KeyboardMapping.Default") };
        ToolTip.SetTip(defaults, Lang.T("KeyboardMapping.BackOriginalLayoutPositional"));
        Button save = new() { Content = Lang.T("Main.Save") };
        Button cancel = new() { Content = Lang.T("Main.Cancel") };
        defaults.Click += (_, _) =>
        {
            _map.Clear();
            foreach ((PhysicalKey k, byte v) in KeyboardMapper.Default)
                _map[k] = v;
            RefreshKeys();
            _status.Text = Lang.T("KeyboardMapping.OriginalLayoutNotSavedYet");
        };
        save.Click += (_, _) =>
        {
            Save();
            Close();
        };
        cancel.Click += (_, _) => Close();

        StackPanel joystickBox = new() { Spacing = 4, Children = { new TextBlock { Text = "Joystick 0", FontWeight = FontWeight.SemiBold }, joystick } };
        StackPanel middle = new() { Orientation = Orientation.Horizontal, Spacing = 30, Children = { joystickBox, new StackPanel { Spacing = 14, Children = { choice, help } } } };
        DockPanel buttons = new()
        {
            Children =
            {
                Dock(defaults, Avalonia.Controls.Dock.Left),
                Dock(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, cancel } }, Avalonia.Controls.Dock.Right),
                new Border(),
            },
        };
        Content = new StackPanel { Margin = new Thickness(14), Spacing = 14, Children = { _layout, keyboard, _showMatrix, middle, buttons } };
        _showMatrix.IsCheckedChanged += (_, _) => RefreshKeys();

        // every key goes to the choice (Tab, Enter, Escape... included): handled before the buttons see them
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        RefreshKeys();
        Select(Keys.First(k => k.Label == "ESC"));
    }

    static Control Dock(Control c, Avalonia.Controls.Dock d)
    {
        DockPanel.SetDock(c, d);
        return c;
    }

    Control MakeKey(CpcKey key, double x, double y)
    {
        TextBlock label = new() { Text = key.Label.Trim(), FontSize = 12, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        TextBlock pc = new() { FontSize = 10, Foreground = PcBrush, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Border button = new()
        {
            Width = key.W * U - 3,
            Height = key.Hk * H - 3,
            CornerRadius = new CornerRadius(4),
            Background = KeyBrush,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(2),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Children = { label, pc } },
        };
        button.PointerPressed += (_, e) =>
        {
            Select(key);
            e.Handled = true;
        };
        Canvas.SetLeft(button, x);
        Canvas.SetTop(button, y);
        _buttons.Add((key, button, label, pc));
        return button;
    }

    string PcKeysOf(byte code) => string.Join(", ", _map.Where(p => p.Value == code).Select(p => KeyboardMapper.Name(p.Key)));

    void RefreshKeys()
    {
        foreach ((CpcKey key, Border button, TextBlock label, TextBlock pc) in _buttons)
        {
            label.Text = LabelOf(key);
            pc.Text = PcKeysOf(key.Code);
            button.Background = _selected != null && key.Code == _selected.Code ? SelectedBrush : KeyBrush;
            ToolTip.SetTip(button, Lang.F("KeyboardMapping.KeyNoINKEYLineBitMatrix", NameOnKeyboard(key), KeyNumber(key), KeyNumber(key), key.Code >> 4, key.Code & 7) +
                                   (pc.Text.Length > 0 ? Lang.F("KeyboardMapping.NPCKeys", pc.Text) : Lang.T("KeyboardMapping.NNoPCKey")));
        }
        if (_selected != null)
            Select(_selected);
    }

    /// <summary>Label of a CPC key on the chosen keyboard (shifted character first, as on the keycaps).</summary>
    /// <summary>Key number of the firmware (INKEY(n), KEY DEF n, JOY...): line * 8 + bit.</summary>
    static int KeyNumber(CpcKey key) => (key.Code >> 4) * 8 + (key.Code & 7);

    /// <summary>Text of a key: on "Codes CPC", the key number (and line.bit of the matrix if asked).</summary>
    string LabelOf(CpcKey key)
    {
        if (_layout.SelectedIndex == 3)
            return _showMatrix.IsChecked == true ? $"{KeyNumber(key)}  ({key.Code >> 4}.{key.Code & 7})" : KeyNumber(key).ToString();
        return NameOnKeyboard(key);
    }

    /// <summary>Marking of a CPC key on the chosen keyboard (UK for the codes).</summary>
    string NameOnKeyboard(CpcKey key)
    {
        int layout = _layout.SelectedIndex == 3 ? 0 : _layout.SelectedIndex;
        int index = (key.Code >> 4) * 8 + (key.Code & 7);
        string[] normal = layout switch
        {
            1 => CpcKeyboardLayouts.FR,
            2 => CpcKeyboardLayouts.SP,
            _ => CpcKeyboardLayouts.UK
        };
        string[] shift = layout switch
        {
            1 => CpcKeyboardLayouts.FRShift,
            2 => CpcKeyboardLayouts.SPShift,
            _ => CpcKeyboardLayouts.UKShift
        };
        string n = normal[index], s = shift[index];
        if (n.Length == 0)
            return key.Label.Trim().Length > 0 ? key.Label.Trim() : layout == 2 ? "ESPACIO" : "ESPACE";
        if (n.Length > 1 && string.Equals(n, s, StringComparison.Ordinal))
            return n;        // ESC, f7, CONTROL...
        if (string.Equals(n, s, StringComparison.OrdinalIgnoreCase))
            return n.ToUpperInvariant();   // letters
        return $"{s}  {n}";
    }

    void Select(CpcKey key)
    {
        _selected = key;
        string name = $"{NameOnKeyboard(key)} (n° {KeyNumber(key)})";
        _selectedText.Text = Lang.F("KeyboardMapping.CPCKey", name) + (key.Code >> 4 == 9 && key.Code != M(9, 7) ? " (joystick 0)" : "");
        string pcs = PcKeysOf(key.Code);
        _currentText.Text = pcs.Length > 0 ? Lang.F("KeyboardMapping.Pressed", pcs) : Lang.T("KeyboardMapping.PressedNoPCKey");
        foreach ((CpcKey k, Border button, TextBlock _, TextBlock _) in _buttons)
            button.Background = k.Code == key.Code ? SelectedBrush : KeyBrush;
        UpdatePending();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.PhysicalKey == PhysicalKey.None)
            return;
        KeyboardMapper.NoteSymbol(e.PhysicalKey, e.KeySymbol);
        _pending = e.PhysicalKey;
        UpdatePending();
    }

    void UpdatePending()
    {
        if (_pending is not PhysicalKey k)
        {
            _pendingText.Text = Lang.T("KeyboardMapping.PressKey");
            _assign.IsEnabled = false;
            return;
        }
        _pendingText.Text = KeyboardMapper.Name(k);
        if (Reserved.Contains(k))
        {
            _status.Text = Lang.F("KeyboardMapping.ReservedEmulatorShortcut", KeyboardMapper.Name(k));
            _assign.IsEnabled = false;
            return;
        }
        _assign.IsEnabled = _selected != null;
        _status.Text = _map.TryGetValue(k, out byte old) && (_selected == null || old != _selected.Code)
            ? Lang.F("KeyboardMapping.NowPresses", KeyboardMapper.Name(k), NameOf(old)) : "";
    }

    string NameOf(byte code)
    {
        CpcKey key = Keys.Concat(Joystick).FirstOrDefault(k => k.Code == code);
        if (key == null)
            return $"&{code:X2}";
        string name = NameOnKeyboard(key);
        return Joystick.Contains(key) ? $"joystick {name}" : name;
    }

    /// <summary>The pressed PC key now presses the chosen CPC key (and no other).</summary>
    void Assign()
    {
        if (_selected == null || _pending is not PhysicalKey k || Reserved.Contains(k))
            return;
        _map[k] = _selected.Code;
        _status.Text = $"{KeyboardMapper.Name(k)} → {NameOf(_selected.Code)}.";
        _pending = null;
        RefreshKeys();
    }

    void RemoveSelected()
    {
        if (_selected == null)
            return;
        foreach (PhysicalKey k in _map.Where(p => p.Value == _selected.Code).Select(p => p.Key).ToList())
            _map.Remove(k);
        _status.Text = Lang.F("KeyboardMapping.HasNoPCKeyAnyMore", NameOf(_selected.Code));
        RefreshKeys();
    }

    void Save()
    {
        KeyboardMapper.Apply(_map);
        Saved?.Invoke();
    }

    /// <summary>Raised when the new mapping is in use.</summary>
    public event Action Saved;

    // ------------------------------------------------------------------ tests
    public void SelectForTest(string label) => Select(Keys.Concat(Joystick).First(k => k.Label.Trim() == label));
    public void PressForTest(PhysicalKey key, string symbol)
    {
        KeyboardMapper.NoteSymbol(key, symbol);
        _pending = key;
        UpdatePending();
    }
    public void AssignForTest() => Assign();
    public void SaveForTest() => Save();
    public string StatusForTest => $"{_selectedText.Text} | {_currentText.Text} | {_status.Text}";
}
