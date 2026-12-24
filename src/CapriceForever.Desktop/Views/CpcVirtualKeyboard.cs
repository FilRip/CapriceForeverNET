// Visual keyboard of the CPC (Entrées > Afficher le clavier visuel du CPC): the keys of the CPC 6128 (main block,
// numeric pad f0 to f9, cursor keys), labelled in the language of the machine (CpcKeyboardLayouts). Below the screen
// of a computer the blocks are side by side (Wide); at its right, and always on Android and iOS, the pad and the
// cursors are under the main block (Stacked).
// A key is held as long as the finger (or the mouse) stays on it, so the CPC repeats it as on the real keyboard.
// SHIFT and CONTROL are latched by a tap (shown lit, the labels follow) until the next key is released; a second
// tap releases them. A big ▶ key (1 key wide, 3 high: Machine > Afficher raccourcis pour voir le menu et le clavier)
// hides the keyboard and the menu at once (HideRequested): in landscape at the left of the pad, on the row of the
// cursors; in portrait above the cursors.
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed class CpcVirtualKeyboard : UserControl
{
    // matrix code = line * 8 + bit (as CpcKeyboardLayouts); the codes given to KeyDown / KeyUp are (line << 4) | bit
    static int C(int line, int bit) => line * 8 + bit;
    const int Shift = 2 * 8 + 5, Control = 2 * 8 + 7;

    enum Block
    {
        Main,
        Pad,
        Cursor,
        Hide
    }

    sealed record KeyDef(int Code, Block Block, double X, double Y, double W = 1, double H = 1, string Label = null);

    static readonly List<KeyDef> Keys = BuildKeys();

    static List<KeyDef> BuildKeys()
    {
        List<KeyDef> k = [];
        void Row(double y, double x, params int[] codes)
        {
            foreach (int c in codes)
            {
                k.Add(new KeyDef(c, Block.Main, x, y));
                x += 1;
            }
        }
        // main block (15 units wide, 5 rows)
        Row(0, 0, C(8, 2), C(8, 0), C(8, 1), C(7, 1), C(7, 0), C(6, 1), C(6, 0), C(5, 1), C(5, 0), C(4, 1), C(4, 0), C(3, 1), C(3, 0), C(2, 0), C(9, 7));
        k.Add(new KeyDef(C(8, 4), Block.Main, 0, 1, 1.5));                                  // TAB
        Row(1, 1.5, C(8, 3), C(7, 3), C(7, 2), C(6, 2), C(6, 3), C(5, 3), C(5, 2), C(4, 3), C(4, 2), C(3, 3), C(3, 2), C(2, 1));
        k.Add(new KeyDef(C(2, 2), Block.Main, 13.5, 1, 1.5, 2));                             // RETURN
        k.Add(new KeyDef(C(8, 6), Block.Main, 0, 2, 1.25));                                 // CAPS LOCK
        Row(2, 1.25, C(8, 5), C(7, 4), C(7, 5), C(6, 5), C(6, 4), C(5, 4), C(5, 5), C(4, 5), C(4, 4), C(3, 5), C(3, 4), C(2, 3));
        k.Add(new KeyDef(Shift, Block.Main, 0, 3, 2));
        Row(3, 2, C(8, 7), C(7, 7), C(7, 6), C(6, 7), C(6, 6), C(5, 6), C(4, 6), C(4, 7), C(3, 7), C(3, 6), C(2, 6));
        k.Add(new KeyDef(Shift, Block.Main, 13, 3, 2));
        k.Add(new KeyDef(Control, Block.Main, 0, 4, 2));
        k.Add(new KeyDef(C(1, 1), Block.Main, 2, 4, 1.5));                                  // COPY
        k.Add(new KeyDef(C(5, 7), Block.Main, 3.5, 4, 8, 1, ""));                           // SPACE
        k.Add(new KeyDef(C(0, 6), Block.Main, 11.5, 4, 2));                                 // ENTER
        // numeric pad (3 x 4)
        void Pad(double x, double y, int code) => k.Add(new KeyDef(code, Block.Pad, x, y));
        Pad(0, 0, C(1, 2));
        Pad(1, 0, C(1, 3));
        Pad(2, 0, C(0, 3));                         // f7 f8 f9
        Pad(0, 1, C(2, 4));
        Pad(1, 1, C(1, 4));
        Pad(2, 1, C(0, 4));                         // f4 f5 f6
        Pad(0, 2, C(1, 5));
        Pad(1, 2, C(1, 6));
        Pad(2, 2, C(0, 5));                         // f1 f2 f3
        Pad(0, 3, C(1, 7));
        Pad(1, 3, C(0, 7));                                             // f0 .
        k.Add(new KeyDef(C(0, 6), Block.Pad, 2, 3));                                        // small ENTER
        // cursor keys
        k.Add(new KeyDef(C(0, 0), Block.Cursor, 1, 3, Label: "↑"));
        k.Add(new KeyDef(C(1, 0), Block.Cursor, 0, 4, Label: "←"));
        k.Add(new KeyDef(C(0, 2), Block.Cursor, 1, 4, Label: "↓"));
        k.Add(new KeyDef(C(0, 1), Block.Cursor, 2, 4, Label: "→"));
        // ▶: hides the keyboard and the menu (no key of the CPC)
        k.Add(new KeyDef(HideCode, Block.Hide, 0, 0, 1, 3, Label: ""));
        return k;
    }

    const double Unit = 40;                                  // size of a key before the Viewbox scales it
    const int HideCode = -1;

    readonly Canvas _canvas = new();
    readonly Viewbox _viewbox;
    readonly List<(KeyDef Def, Border Box, TextBlock Text)> _keys = [];
    readonly Dictionary<long, (KeyDef Def, Border Box)> _held = [];
    bool _shiftLatched, _controlLatched;
    int _layout = -1;
    bool _stacked;

    /// <summary>A key of the CPC pressed / released: matrix code (line &lt;&lt; 4) | bit.</summary>
    public event Action<ushort> CpcKeyDown, CpcKeyUp;

    /// <summary>The ▶ key: hide the keyboard and the menu.</summary>
    public event Action HideRequested;

    bool _showHideKey = true;
    /// <summary>The ▶ key shown (Machine > Afficher raccourcis pour voir le menu et le clavier).</summary>
    public bool ShowHideKey
    {
        get => _showHideKey;
        set
        {
            if (value != _showHideKey)
            {
                _showHideKey = value;
                Build();
            }
        }
    }

    /// <summary>Size of a key on the screen, in pixels (for the ◀ button over the screen of the CPC); 0 before the
    /// keyboard is shown.</summary>
    public double KeyPixelSize { get; private set; }

    /// <summary>Language of the labels: 0 English, 1 French, 2 Spanish.</summary>
    public int Layout
    {
        get => _layout;
        set
        {
            if (value != _layout)
            {
                _layout = value;
                UpdateLabels();
            }
        }
    }

    /// <summary>Pad and cursors under the main block (at the right of the screen) instead of beside it.</summary>
    public bool Stacked
    {
        get => _stacked;
        set
        {
            if (value != _stacked)
            {
                _stacked = value;
                Build();
            }
        }
    }

    /// <summary>Width / height of the keyboard (to size its place).</summary>
    public double AspectRatio => _stacked ? 15.0 / 9.7 : 21.9 / 5.0;

    public CpcVirtualKeyboard()
    {
        Focusable = false;
        _viewbox = new Viewbox { Stretch = Stretch.Uniform, Child = _canvas };
        Content = _viewbox;
        Padding = new Thickness(4);
        Build();
        Layout = 0;
    }

    void Build()
    {
        ReleaseAll();
        _canvas.Children.Clear();
        _keys.Clear();
        // origins of the blocks, in units
        // stacked: pad on rows 5.6 to 9.6, ↑ on row 7.6, ← ↓ → on row 8.6
        (double X, double Y) pad = _stacked ? (3.5, 5.6) : (15.4, 0);
        (double X, double Y) cursor = _stacked ? (8.5, 4.6) : (18.8, 0);
        // ▶: landscape, at the left (next to the screen of the CPC), its bottom on the row of ← ↓ →; portrait, above
        // ← (the left of the cursors)
        (double X, double Y) hide = _stacked ? (0, 6.6) : (18.8, 0);
        double width = _stacked ? 15 : 21.9, height = _stacked ? 9.7 : 5;
        _canvas.Width = width * Unit;
        _canvas.Height = height * Unit;
        foreach (KeyDef def in Keys)
        {
            if (def.Block == Block.Hide && !_showHideKey)
                continue;
            (double ox, double oy) = def.Block switch
            {
                Block.Pad => pad,
                Block.Cursor => cursor,
                Block.Hide => hide,
                _ => (0, 0)
            };
            TextBlock text = new()
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.White,
                FontSize = 13,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
            };
            Border box = new()
            {
                Width = def.W * Unit - 3,
                Height = def.H * Unit - 3,
                CornerRadius = new CornerRadius(4),
                Background = KeyBrush(def),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x10)),
                BorderThickness = new Thickness(1),
                Child = def.Block == Block.Hide ? Arrow(left: false, Unit * 0.5) : text,
                Focusable = false,
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            Canvas.SetLeft(box, (ox + def.X) * Unit);
            Canvas.SetTop(box, (oy + def.Y) * Unit);
            (KeyDef def, Border box, TextBlock text) entry = (def, box, text);
            box.PointerPressed += (_, e) => Press(entry.def, entry.box, e);
            box.PointerReleased += (_, e) => Release(e.Pointer.Id, e);
            box.PointerCaptureLost += (_, e) => Release(e.Pointer.Id, null);
            _canvas.Children.Add(box);
            _keys.Add(entry);
        }
        UpdateLabels();
    }

    /// <summary>A triangle pointing left (◀) or right (▶), <paramref name="size"/> pixels wide.</summary>
    public static Avalonia.Controls.Shapes.Path Arrow(bool left, double size) => new()
    {
        Data = Geometry.Parse(left ? "M 1,0 L 0,1 L 1,2 Z" : "M 0,0 L 1,1 L 0,2 Z"),
        Fill = Brushes.White,
        Stretch = Stretch.Uniform,
        Width = size,
        Height = size * 2,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    protected override Size ArrangeOverride(Size finalSize)
    {
        Size size = base.ArrangeOverride(finalSize);
        if (_canvas.Width > 0 && _viewbox.Bounds.Width > 0)
            KeyPixelSize = Unit * Math.Min(_viewbox.Bounds.Width / _canvas.Width, _viewbox.Bounds.Height / _canvas.Height);
        return size;
    }

    static IBrush KeyBrush(KeyDef def)
    {
        if (def.Block == Block.Pad)
            return new SolidColorBrush(Color.FromRgb(0x2E, 0x4C, 0x7A));
        if (def.Block is Block.Cursor or Block.Hide)
            return new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x58));
        if (def.Code is Return or 6)
            return new SolidColorBrush(Color.FromRgb(0x2E, 0x4C, 0x7A));   // RETURN, ENTER
        return new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3E));
    }
    const int Return = 2 * 8 + 2;

    static readonly IBrush Lit = new SolidColorBrush(Color.FromRgb(0xC0, 0x90, 0x20));
    static readonly IBrush Pressed = new SolidColorBrush(Color.FromRgb(0x90, 0x90, 0x98));

    void UpdateLabels()
    {
        string[] normal = _layout switch
        {
            1 => CpcKeyboardLayouts.FR,
            2 => CpcKeyboardLayouts.SP,
            _ => CpcKeyboardLayouts.UK
        };
        string[] shifted = _layout switch
        {
            1 => CpcKeyboardLayouts.FRShift,
            2 => CpcKeyboardLayouts.SPShift,
            _ => CpcKeyboardLayouts.UKShift
        };
        foreach ((KeyDef def, Border box, TextBlock text) in _keys)
        {
            string label = def.Label ?? (_shiftLatched ? shifted : normal)[def.Code];
            if (def.Code == C(9, 7) && string.IsNullOrEmpty(label))
                label = "DEL";
            if (label == "CONTROL")
                label = "CTRL";
            text.Text = label;
            text.FontSize = label.Length > 4 ? 10 : label.Length > 1 ? 12 : 16;
            bool lit = (def.Code == Shift && _shiftLatched) || (def.Code == Control && _controlLatched);
            if (!IsHeld(box))
                box.Background = lit ? Lit : KeyBrush(def);
        }
    }

    bool IsHeld(Border box)
    {
        foreach ((KeyDef Def, Border Box) h in _held.Values)
            if (h.Box == box)
                return true;
        return false;
    }

    static ushort Matrix(int code) => (ushort)((code / 8) << 4 | code % 8);

    void Press(KeyDef def, Border box, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (def.Block == Block.Hide)
        {
            HideRequested?.Invoke();
            return;
        }
        e.Pointer.Capture(box);
        if (def.Code == Shift || def.Code == Control)
        {
            // latched by a tap, released by a second one
            if (def.Code == Shift)
            {
                _shiftLatched = !_shiftLatched;
                if (_shiftLatched)
                    CpcKeyDown?.Invoke(Matrix(Shift));
                else
                    CpcKeyUp?.Invoke(Matrix(Shift));
            }
            else
            {
                _controlLatched = !_controlLatched;
                if (_controlLatched)
                    CpcKeyDown?.Invoke(Matrix(Control));
                else
                    CpcKeyUp?.Invoke(Matrix(Control));
            }
            UpdateLabels();
            return;
        }
        if (_held.ContainsKey(e.Pointer.Id))
            return;
        _held[e.Pointer.Id] = (def, box);
        box.Background = Pressed;
        CpcKeyDown?.Invoke(Matrix(def.Code));
    }

    void Release(long pointer, PointerReleasedEventArgs e)
    {
        if (e != null)
            e.Handled = true;
        if (!_held.Remove(pointer, out (KeyDef Def, Border Box) held))
            return;
        CpcKeyUp?.Invoke(Matrix(held.Def.Code));
        // the latched SHIFT / CONTROL go with the key they were for
        if (_shiftLatched)
        {
            _shiftLatched = false;
            CpcKeyUp?.Invoke(Matrix(Shift));
        }
        if (_controlLatched)
        {
            _controlLatched = false;
            CpcKeyUp?.Invoke(Matrix(Control));
        }
        held.Box.Background = KeyBrush(held.Def);
        UpdateLabels();
    }

    /// <summary>All the keys released (hidden, machine restarted).</summary>
    public void ReleaseAll()
    {
        foreach ((KeyDef def, Border box) in _held.Values)
        {
            CpcKeyUp?.Invoke(Matrix(def.Code));
            box.Background = KeyBrush(def);
        }
        _held.Clear();
        if (_shiftLatched)
            CpcKeyUp?.Invoke(Matrix(Shift));
        if (_controlLatched)
            CpcKeyUp?.Invoke(Matrix(Control));
        _shiftLatched = _controlLatched = false;
    }

    // ------------------------------------------------------------------ tests
    /// <summary>Presses then releases the key with this label (tests).</summary>
    public bool TapForTest(string label, Action<ushort> onDown = null)
    {
        foreach ((KeyDef def, Border box, TextBlock text) in _keys)
        {
            if (text.Text != label)
                continue;
            if (def.Code == Shift || def.Code == Control)
            {
                if (def.Code == Shift)
                {
                    _shiftLatched = !_shiftLatched;
                    if (_shiftLatched)
                        CpcKeyDown?.Invoke(Matrix(Shift));
                }
                else
                {
                    _controlLatched = !_controlLatched;
                    if (_controlLatched)
                        CpcKeyDown?.Invoke(Matrix(Control));
                }
                UpdateLabels();
                return true;
            }
            CpcKeyDown?.Invoke(Matrix(def.Code));
            onDown?.Invoke(Matrix(def.Code));
            _held[-1] = (def, box);
            return true;
        }
        return false;
    }

    public void ReleaseForTest() => Release(-1, null);

    /// <summary>The ▶ key (tests), null when not shown.</summary>
    public Control HideKeyForTest
    {
        get
        {
            foreach ((KeyDef def, Border box, TextBlock _) in _keys)
                if (def.Block == Block.Hide)
                    return box;
            return null;
        }
    }
}
