// Pixels of the tile editor (StringGridPixels of TFormGraphicsEditor): one cell per pixel of the CPC, as wide as
// the pixel of its mode (4, 2 or 1 × zoom) and 2 × zoom high, with a frame of one pixel (light above and on the
// right, dark below and on the left) when the lines are shown.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed class PixelEditView : Control
{
    static readonly IBrush LightBrush = new SolidColorBrush(Color.FromRgb(0xC0, 0xC0, 0xC0));
    static readonly IBrush DarkBrush = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x70));

    byte[] _data = Array.Empty<byte>();
    int _mode, _tileX = 1, _tileY = 1, _zoom = 8;
    int[] _pens = new int[16];
    bool _lines = true;
    bool _drawing;

    /// <summary>A pixel was pressed (x, y, right button).</summary>
    public event Action<int, int, bool> PixelPressed;
    /// <summary>The pointer moved on another pixel with a button pressed (x, y, right button).</summary>
    public event Action<int, int, bool> PixelDragged;
    /// <summary>The pointer is over a pixel (-1, -1: outside).</summary>
    public event Action<int, int> PixelHover;

    bool _right;
    (int X, int Y) _last = (-1, -1);

    public PixelEditView() => Focusable = true;

    public int Columns => _tileX * CpcMachine.PixelsPerByte(_mode);
    public int Rows => _tileY;
    int Border => _lines ? 2 : 0;
    int CellWidth => 8 / CpcMachine.PixelsPerByte(_mode) * _zoom + Border;
    int CellHeight => 2 * _zoom + Border;

    public void SetContent(byte[] data, int mode, int tileX, int tileY, int[] pens, int zoom, bool lines)
    {
        _data = data;
        _mode = mode;
        _tileX = tileX;
        _tileY = tileY;
        _pens = pens;
        _zoom = zoom;
        _lines = lines;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>Pen of a pixel.</summary>
    public int PenAt(int x, int y)
    {
        int ppb = CpcMachine.PixelsPerByte(_mode);
        return CpcMachine.DecodePixels(_data[y * _tileX + x / ppb], _mode)[x % ppb];
    }

    protected override Size MeasureOverride(Size availableSize) => new(Columns * CellWidth, Rows * CellHeight);

    public override void Render(DrawingContext context)
    {
        int cw = CellWidth, ch = CellHeight, b = Border / 2;
        IBrush[] brushes = new IBrush[16];
        for (int i = 0; i < 16; i++)
        {
            int c = _pens[i];
            brushes[i] = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
        }
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                double x0 = x * cw, y0 = y * ch;
                if (_lines)
                {
                    context.FillRectangle(LightBrush, new Rect(x0, y0, cw, ch));
                    context.FillRectangle(DarkBrush, new Rect(x0, y0 + 1, cw - 1, ch - 1));
                }
                context.FillRectangle(brushes[PenAt(x, y) & 15], new Rect(x0 + b, y0 + b, cw - Border, ch - Border));
            }
    }

    (int X, int Y) Hit(Point p)
    {
        int x = (int)Math.Floor(p.X / CellWidth), y = (int)Math.Floor(p.Y / CellHeight);
        return x < 0 || y < 0 || x >= Columns || y >= Rows ? (-1, -1) : (x, y);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerPointProperties props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed && !props.IsRightButtonPressed)
            return;
        (int x, int y) = Hit(e.GetPosition(this));
        if (x < 0)
            return;
        Focus();
        _right = props.IsRightButtonPressed;
        _drawing = true;
        _last = (x, y);
        e.Pointer.Capture(this);
        PixelPressed?.Invoke(x, y, _right);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        (int x, int y) = Hit(e.GetPosition(this));
        PixelHover?.Invoke(x, y);
        if (_drawing && x >= 0 && (x, y) != _last)
        {
            _last = (x, y);
            PixelDragged?.Invoke(x, y, _right);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drawing = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PixelHover?.Invoke(-1, -1);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drawing = false;
    }
}
