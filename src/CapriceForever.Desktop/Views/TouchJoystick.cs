// Touch joystick (Entrées > Afficher le joystick tactile): drawn over the CPC screen, semi-transparent. The stick
// (8 directions) is at the bottom left, the two fire buttons at the bottom right. Each finger (or the mouse) is
// followed alone, so the stick and the buttons work together. Only the stick and the buttons take the touches:
// elsewhere the screen gets them. The result is a mask of JoystickInput (joystick 1), given by MaskChanged.
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop.Views;

public sealed class TouchJoystick : Control, ICustomHitTest
{
    enum Part
    {
        None,
        Stick,
        Fire1,
        Fire2
    }

    /// <summary>Transparency in percent (0: opaque, 100: invisible).</summary>
    public static readonly StyledProperty<int> TransparencyProperty =
        AvaloniaProperty.Register<TouchJoystick, int>(nameof(Transparency), 50);

    public int Transparency
    {
        get => GetValue(TransparencyProperty);
        set => SetValue(TransparencyProperty, value);
    }

    /// <summary>The directions and buttons pressed changed (bits of JoystickInput).</summary>
    public event Action<int> MaskChanged;

    readonly Dictionary<long, Part> _pointers = [];   // finger -> part it holds
    Vector _knob;                                        // offset of the knob from the centre of the stick
    int _mask;

    static TouchJoystick()
    {
        AffectsRender<TouchJoystick>(TransparencyProperty);
    }

    public TouchJoystick()
    {
        ClipToBounds = true;
    }

    public int Mask => _mask;

    // ------------------------------------------------------------------ geometry
    double StickRadius => Math.Clamp(Math.Min(Bounds.Width, Bounds.Height) * 0.17, 40, 130);
    double ButtonRadius => StickRadius * 0.5;
    double Margin_ => StickRadius * 0.35;
    Point StickCentre => new(Margin_ + StickRadius, Bounds.Height - Margin_ - StickRadius);
    Point Fire1Centre => new(Bounds.Width - Margin_ - ButtonRadius, Bounds.Height - Margin_ - ButtonRadius);
    Point Fire2Centre => new(Bounds.Width - Margin_ - ButtonRadius * 3.3, Bounds.Height - Margin_ - ButtonRadius * 2.1);

    static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    Part PartAt(Point p)
    {
        if (Distance(p, StickCentre) <= StickRadius * 1.5)
            return Part.Stick;
        if (Distance(p, Fire1Centre) <= ButtonRadius * 1.3)
            return Part.Fire1;
        if (Distance(p, Fire2Centre) <= ButtonRadius * 1.3)
            return Part.Fire2;
        return Part.None;
    }

    /// <summary>Only the stick and the buttons are hit: the rest of the screen gets the pointer.</summary>
    public bool HitTest(Point point) => IsVisible && PartAt(point) != Part.None;

    // ------------------------------------------------------------------ pointer
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point p = e.GetPosition(this);
        Part part = PartAt(p);
        if (part == Part.None)
            return;
        _pointers[e.Pointer.Id] = part;
        e.Pointer.Capture(this);
        if (part == Part.Stick)
            MoveKnob(p);
        e.Handled = true;
        Update();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pointers.TryGetValue(e.Pointer.Id, out Part part) && part == Part.Stick)
        {
            MoveKnob(e.GetPosition(this));
            Update();
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Release(e.Pointer.Id))
            e.Handled = true;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Release(e.Pointer.Id);
    }

    bool Release(long id)
    {
        if (!_pointers.Remove(id, out Part part))
            return false;
        if (part == Part.Stick)
            _knob = default;
        Update();
        return true;
    }

    /// <summary>Everything released (hidden, window deactivated).</summary>
    public void ReleaseAll()
    {
        _pointers.Clear();
        _knob = default;
        Update();
    }

    void MoveKnob(Point p)
    {
        Point v = p - StickCentre;
        double len = Math.Sqrt(v.X * v.X + v.Y * v.Y), max = StickRadius * 0.6;
        _knob = len > max ? v * (max / len) : v;
    }

    void Update()
    {
        int mask = 0;
        bool stick = false;
        foreach (Part part in _pointers.Values)
        {
            if (part == Part.Fire1)
                mask |= JoystickInput.Fire1;
            else if (part == Part.Fire2)
                mask |= JoystickInput.Fire2;
            else if (part == Part.Stick)
                stick = true;
        }
        double len = Math.Sqrt(_knob.X * _knob.X + _knob.Y * _knob.Y);
        if (stick && len > StickRadius * 0.15)
        {
            // 8 directions: sectors of 45°, the diagonals included
            double angle = Math.Atan2(-_knob.Y, _knob.X) * 180 / Math.PI;     // 0 = right, 90 = up
            if (angle < 0)
                angle += 360;
            int sector = (int)Math.Round(angle / 45) % 8;                    // 0 right, 1 up-right, 2 up...
            mask |= sector switch
            {
                0 => JoystickInput.Right,
                1 => JoystickInput.Right | JoystickInput.Up,
                2 => JoystickInput.Up,
                3 => JoystickInput.Up | JoystickInput.Left,
                4 => JoystickInput.Left,
                5 => JoystickInput.Left | JoystickInput.Down,
                6 => JoystickInput.Down,
                _ => JoystickInput.Down | JoystickInput.Right,
            };
        }
        if (mask != _mask)
        {
            _mask = mask;
            MaskChanged?.Invoke(mask);
        }
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ tests
    public Point StickCentreForTest => StickCentre;
    public Point Fire1CentreForTest => Fire1Centre;
    public double StickRadiusForTest => StickRadius;

    /// <summary>A finger put down (or moved, or lifted) at this point (tests).</summary>
    public void TouchForTest(long id, Point p, bool down)
    {
        if (!down)
        {
            Release(id);
            return;
        }
        if (!_pointers.ContainsKey(id))
        {
            Part part = PartAt(p);
            if (part == Part.None)
                return;
            _pointers[id] = part;
        }
        if (_pointers[id] == Part.Stick)
            MoveKnob(p);
        Update();
    }

    // ------------------------------------------------------------------ drawing
    public override void Render(DrawingContext context)
    {
        if (Bounds.Width < 50 || Bounds.Height < 50)
            return;
        double opacity = Math.Clamp(1 - Transparency / 100.0, 0.05, 1);
        using (context.PushOpacity(opacity))
        {
            Pen ring = new(new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0)), 2.5);
            SolidColorBrush baseFill = new(Color.FromArgb(0x90, 0x30, 0x30, 0x30));
            SolidColorBrush arrow = new(Color.FromRgb(0xE0, 0xE0, 0xE0));
            Point c = StickCentre;
            double r = StickRadius;
            context.DrawEllipse(baseFill, ring, c, r, r);
            // arrows of the 4 directions, lit when pressed
            DrawArrow(context, c, r, 0, -1, (_mask & JoystickInput.Up) != 0, arrow);
            DrawArrow(context, c, r, 0, 1, (_mask & JoystickInput.Down) != 0, arrow);
            DrawArrow(context, c, r, -1, 0, (_mask & JoystickInput.Left) != 0, arrow);
            DrawArrow(context, c, r, 1, 0, (_mask & JoystickInput.Right) != 0, arrow);
            SolidColorBrush knobFill = new(_pointers.ContainsValue(Part.Stick) ? Color.FromRgb(0xC8, 0xC8, 0xC8) : Color.FromRgb(0x90, 0x90, 0x90));
            context.DrawEllipse(knobFill, ring, c + _knob, r * 0.4, r * 0.4);

            DrawButton(context, Fire1Centre, "1", (_mask & JoystickInput.Fire1) != 0, Color.FromRgb(0xD0, 0x30, 0x30), ring);
            DrawButton(context, Fire2Centre, "2", (_mask & JoystickInput.Fire2) != 0, Color.FromRgb(0x30, 0x70, 0xD0), ring);
        }
    }

    static void DrawArrow(DrawingContext context, Point c, double r, int dx, int dy, bool lit, IBrush brush)
    {
        double tip = r * 0.88, back = r * 0.66, half = r * 0.14;
        Point t = new(c.X + dx * tip, c.Y + dy * tip);
        Point b = new(c.X + dx * back, c.Y + dy * back);
        Vector side = new(-dy * half, dx * half);
        StreamGeometry g = new();
        using (StreamGeometryContext ctx = g.Open())
        {
            ctx.BeginFigure(t, true);
            ctx.LineTo(b + side);
            ctx.LineTo(b - side);
            ctx.EndFigure(true);
        }
        context.DrawGeometry(lit ? Brushes.Yellow : brush, null, g);
    }

    void DrawButton(DrawingContext context, Point c, string label, bool pressed, Color colour, IPen ring)
    {
        double r = ButtonRadius;
        SolidColorBrush fill = new(pressed ? Color.FromRgb((byte)Math.Min(255, colour.R + 60), (byte)Math.Min(255, colour.G + 60), (byte)Math.Min(255, colour.B + 60)) : colour);
        context.DrawEllipse(fill, ring, c, pressed ? r * 0.94 : r, pressed ? r * 0.94 : r);
        FormattedText text = new(label, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), r * 0.8, Brushes.White);
        context.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));
    }
}
