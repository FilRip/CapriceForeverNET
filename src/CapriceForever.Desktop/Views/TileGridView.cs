// Grid of tiles of the graphics explorer (TFormGraphicsExplorer::DrawStringGridTiles of the original).
// A cell is the tile (a byte is 8 × zoom pixels wide and 2 × zoom pixels high, whatever the mode) with a border
// of one pixel: light above and on the right, dark below and on the left; the tile selected has a light frame and
// is drawn in negative grey. A byte beyond the memory is left empty.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed class TileGridView : Control
{
    const uint Background = 0x1E1E1E, Light = 0xC0C0C0, Dark = 0x707070, Frame = 0xF0F0F0;

    GraphicsLayout _layout = new(false, 2, 8, 1, 1);
    int _zoom = 2, _mode = 1, _selected = -1;
    short[] _data = Array.Empty<short>();
    int[] _pens = new int[16];
    bool _lines = true;
    WriteableBitmap _bitmap;
    uint[] _pixels = Array.Empty<uint>();

    /// <summary>The pointer is over a byte: column, row of the tile, then byte x and line y in the tile (-1: outside).</summary>
    public event Action<int, int, int, int> PointerOverByte;
    /// <summary>A tile was clicked (column, row).</summary>
    public event Action<int, int> TileClicked;
    /// <summary>A tile was double-clicked (column, row).</summary>
    public event Action<int, int> TileDoubleClicked;

    public TileGridView()
    {
        Focusable = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    /// <summary>Width of a cell: the tile and its frame of one pixel (none without the lines).</summary>
    public int CellWidth => 8 * _zoom * _layout.TileX + Border2;
    public int CellHeight => 2 * _zoom * _layout.TileY + Border2;
    int Border2 => _lines ? 2 : 0;

    /// <summary>Lines between the tiles (the frame of each cell).</summary>
    public bool ShowLines
    {
        get => _lines;
        set
        {
            if (_lines != value)
            {
                _lines = value;
                InvalidateMeasure();
                Redraw();
            }
        }
    }
    public GraphicsLayout Layout => _layout;

    /// <summary>Index (row × Cols + col) of the tile selected, -1 for none.</summary>
    public int Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                Redraw();
            }
        }
    }

    public void SetContent(GraphicsLayout layout, int zoom, int mode, short[] data, int[] pens, int selected)
    {
        bool resized = layout.Cols != _layout.Cols || layout.Rows != _layout.Rows || layout.TileX != _layout.TileX
                       || layout.TileY != _layout.TileY || zoom != _zoom;
        _layout = layout;
        _zoom = zoom;
        _mode = mode;
        _data = data;
        _pens = pens;
        _selected = selected;
        if (resized)
            InvalidateMeasure();
        Redraw();
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(_layout.Cols * CellWidth, _layout.Rows * CellHeight);

    void Redraw()
    {
        int w = _layout.Cols * CellWidth, h = _layout.Rows * CellHeight;
        if (w <= 0 || h <= 0)
            return;
        if (_pixels.Length != w * h)
            _pixels = new uint[w * h];
        Array.Fill(_pixels, Background);
        int tileBytes = _layout.TileBytes;
        for (int row = 0; row < _layout.Rows; row++)
            for (int col = 0; col < _layout.Cols; col++)
            {
                int index = row * _layout.Cols + col;
                int x0 = col * CellWidth, y0 = row * CellHeight;
                int first = index * tileBytes;
                if (first >= _data.Length || _data[first] < 0)
                    continue;     // tile beyond the memory: empty
                bool selected = index == _selected;
                if (_lines)
                {
                    if (selected)
                        Rect(w, x0, y0, CellWidth, CellHeight, Frame, Frame);
                    else
                        Rect(w, x0, y0, CellWidth, CellHeight, Light, Dark);
                }
                int b = Border2 / 2;
                DrawTile(_pixels, w, x0 + b, y0 + b, first, selected);
            }

        if (_bitmap == null || _bitmap.PixelSize.Width != w || _bitmap.PixelSize.Height != h)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }
        using (ILockedFramebuffer fb = _bitmap.Lock())
        {
            unsafe
            {
                for (int y = 0; y < h; y++)
                    _pixels.AsSpan(y * w, w).CopyTo(new Span<uint>((void*)(fb.Address + y * fb.RowBytes), w));
            }
        }
        InvalidateVisual();
    }

    /// <summary>Frame of a cell: top and right in <paramref name="topRight"/>, bottom and left in <paramref name="bottomLeft"/>.</summary>
    void Rect(int stride, int x, int y, int cw, int ch, uint topRight, uint bottomLeft)
    {
        for (int i = 0; i < cw; i++)
        {
            _pixels[y * stride + x + i] = topRight;
            _pixels[(y + ch - 1) * stride + x + i] = bottomLeft;
        }
        for (int j = 0; j < ch; j++)
        {
            _pixels[(y + j) * stride + x] = bottomLeft;
            _pixels[(y + j) * stride + x + cw - 1] = topRight;
        }
        _pixels[y * stride + x] = topRight;
    }

    /// <summary>Draws a tile (its bytes from <paramref name="first"/>) at x, y.</summary>
    void DrawTile(uint[] pixels, int stride, int x, int y, int first, bool negative)
    {
        int bytePixels = _mode == 2 ? 8 : _mode == 1 ? 4 : 2;
        int pw = 8 * _zoom / bytePixels, ph = 2 * _zoom;
        for (int ty = 0; ty < _layout.TileY; ty++)
            for (int tx = 0; tx < _layout.TileX; tx++)
            {
                short d = _data[first + ty * _layout.TileX + tx];
                if (d < 0)
                    continue;
                int[] pens = CpcMachine.DecodePixels((byte)d, _mode);
                for (int p = 0; p < pens.Length; p++)
                {
                    uint c = (uint)_pens[pens[p] & 15];
                    if (negative)
                    {
                        uint g = 255 - (((c >> 16) & 255) + ((c >> 8) & 255) + (c & 255)) / 3;
                        c = g << 16 | g << 8 | g;
                    }
                    int px = x + tx * 8 * _zoom + p * pw, py = y + ty * ph;
                    for (int j = 0; j < ph; j++)
                        pixels.AsSpan((py + j) * stride + px, pw).Fill(c);
                }
            }
    }

    /// <summary>
    /// The tiles without their frames (bytes of <paramref name="data"/> as <see cref="SetContent"/>), one CPC pixel
    /// per pixel: Cols × TileX × 8 by Rows × TileY × 2 (pixels of mode 0 and 1 widened, lines doubled), 0x00RRGGBB.
    /// </summary>
    public static (uint[] Pixels, int Width, int Height) RenderImage(GraphicsLayout layout, int mode, short[] data, int[] pens)
    {
        TileGridView view = new() { _layout = layout, _zoom = 1, _mode = mode, _data = data, _pens = pens };
        int tw = 8 * layout.TileX, th = 2 * layout.TileY;
        int w = layout.Cols * tw, h = layout.Rows * th;
        uint[] pixels = new uint[w * h];
        for (int row = 0; row < layout.Rows; row++)
            for (int col = 0; col < layout.Cols; col++)
            {
                int first = (row * layout.Cols + col) * layout.TileBytes;
                if (first < data.Length && data[first] >= 0)
                    view.DrawTile(pixels, w, col * tw, row * th, first, false);
            }
        return (pixels, w, h);
    }

    public override void Render(DrawingContext context)
    {
        if (_bitmap != null)
            context.DrawImage(_bitmap, new Rect(0, 0, _bitmap.PixelSize.Width, _bitmap.PixelSize.Height));
    }

    (int Col, int Row, int X, int Y) Hit(Point p)
    {
        int col = (int)(p.X / CellWidth), row = (int)(p.Y / CellHeight);
        if (p.X < 0 || p.Y < 0 || col >= _layout.Cols || row >= _layout.Rows)
            return (-1, -1, -1, -1);
        int b = Border2 / 2;
        int ix = (int)p.X - col * CellWidth - b, iy = (int)p.Y - row * CellHeight - b;
        int x = ix < 0 ? -1 : ix / (8 * _zoom), y = iy < 0 ? -1 : iy / (2 * _zoom);
        if (x >= _layout.TileX || y >= _layout.TileY)
            x = y = -1;
        return (col, row, x < 0 || y < 0 ? -1 : x, x < 0 || y < 0 ? -1 : y);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        (int c, int r, int x, int y) = Hit(e.GetPosition(this));
        PointerOverByte?.Invoke(c, r, x, y);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PointerOverByte?.Invoke(-1, -1, -1, -1);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        (int c, int r, int _, int _) = Hit(e.GetPosition(this));
        if (c < 0)
            return;
        if (e.ClickCount == 2)
            TileDoubleClicked?.Invoke(c, r);
        else
            TileClicked?.Invoke(c, r);
        e.Handled = true;
    }
}
