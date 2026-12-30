// Bytes of a disk sector (Outils > Disquette): lines of 16 bytes (offset, hexadecimal, text), as the memory of
// the debugger, with the same edit mode. Double-click on a byte: hexadecimal input from this byte;
// double-click in the text part: text input. Tab switches between both, Enter or Escape leaves the edit mode.
// Selection and copy: SectorView.Selection.cs.
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed partial class SectorView : Control
{
    const int FirstByteColumn = 6;                    // "0000  "
    const int TextColumn = FirstByteColumn + 16 * 3 + 2;

    readonly Typeface _typeface;
    readonly double _fontSize;
    readonly double _charWidth, _lineHeight;
    byte[] _bytes = [];
    EditMode _mode;
    int _edit;                                        // offset of the edited byte
    int _nibble;                                      // 0 = high digit, 1 = low digit

    /// <summary>A byte typed by the user (offset in the sector, value): to write on the disk.</summary>
    public event Action<int, byte> WriteByte;
    /// <summary>The line of the edited byte (top, height in the view) must be visible.</summary>
    public event Action<double, double> LineVisible;

    public SectorView(FontFamily font, double fontSize)
    {
        _typeface = new Typeface(font);
        _fontSize = fontSize;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        FormattedText probe = Text("0");
        _charWidth = probe.WidthIncludingTrailingWhitespace;
        _lineHeight = Math.Ceiling(probe.Height);
        InitSelection();
    }

    public bool IsEditing => _mode != EditMode.None;

    int _found = -1, _foundLength;                    // bytes found by the search (highlighted)

    /// <summary>Highlights <paramref name="length"/> bytes from <paramref name="offset"/> (-1: none).</summary>
    public void SetFound(int offset, int length)
    {
        _found = offset;
        _foundLength = length;
        InvalidateVisual();
    }

    /// <summary>Top of the line of a byte in the view.</summary>
    public double LineTop(int offset) => (offset / 16) * _lineHeight;
    public double LineHeight => _lineHeight;
    int Lines => (_bytes.Length + 15) / 16;

    FormattedText Text(string s, IBrush brush = null) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, _fontSize, brush ?? Brushes.White);

    byte[] _original;

    /// <summary>
    /// New content. <paramref name="sameSector"/>: the edit mode goes on (refresh of the same sector).
    /// <paramref name="original"/>: the sector as the disk was inserted or saved (its bytes that differ are drawn in the
    /// "modified" colour; empty: a sector that was not there, all modified; null: nothing to compare).
    /// </summary>
    public void SetContent(byte[] bytes, bool sameSector, byte[] original = null)
    {
        _original = original;
        bool resized = (bytes?.Length ?? 0) != _bytes.Length;
        _bytes = bytes ?? [];
        if (!sameSector || _edit >= _bytes.Length)
            _mode = EditMode.None;
        if (!sameSector)
            _found = -1;
        ResetSelection(sameSector && !resized);
        if (resized)
            InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>The byte differs from the disk as inserted or saved.</summary>
    public bool IsModified(int offset) => _original != null && offset < _bytes.Length && (offset >= _original.Length || _original[offset] != _bytes[offset]);

    protected override Size MeasureOverride(Size availableSize) =>
        new((TextColumn + 16 + 1) * _charWidth, Math.Max(1, Lines) * _lineHeight + 2);

    static int ByteColumn(int i) => FirstByteColumn + i * 3 + (i >= 8 ? 1 : 0);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        SolidColorBrush offsetBrush = new(Color.FromRgb(0x90, 0x90, 0x90));
        SolidColorBrush editBrush = new(Color.FromRgb(0x26, 0x5E, 0xA8));
        Pen framePen = new(Brushes.Orange, 1);
        SolidColorBrush foundBrush = new(Color.FromRgb(0x8A, 0x5A, 0x10));
        if (_bytes.Length == 0)
        {
            context.DrawText(Text(Lang.T("SectorView.NoData"), offsetBrush), new Point(0, 0));
            return;
        }
        for (int line = 0; line < Lines; line++)
        {
            double y = line * _lineHeight;
            context.DrawText(Text((line * 16).ToString("X4"), offsetBrush), new Point(0, y));
            for (int i = 0; i < 16 && line * 16 + i < _bytes.Length; i++)
            {
                int o = line * 16 + i;
                byte b = _bytes[o];
                double xHex = ByteColumn(i) * _charWidth;
                double xText = (TextColumn + i) * _charWidth;
                RenderSelection(context, o, xHex, xText, y);
                if (_found >= 0 && o >= _found && o < _found + _foundLength)
                {
                    context.FillRectangle(foundBrush, new Rect(xHex - _charWidth / 2, y, 3 * _charWidth, _lineHeight));
                    context.FillRectangle(foundBrush, new Rect(xText, y, _charWidth, _lineHeight));
                }
                if (_mode != EditMode.None && o == _edit)
                {
                    if (_mode == EditMode.Hex)
                    {
                        context.FillRectangle(editBrush, new Rect(xHex + _nibble * _charWidth, y, _charWidth, _lineHeight));
                        context.DrawRectangle(framePen, new Rect(xText, y, _charWidth, _lineHeight));
                    }
                    else
                    {
                        context.FillRectangle(editBrush, new Rect(xText, y, _charWidth, _lineHeight));
                        context.DrawRectangle(framePen, new Rect(xHex, y, 2 * _charWidth, _lineHeight));
                    }
                }
                IBrush brush = IsModified(o) ? AppTheme.DasmBrush("Modified") : null;
                context.DrawText(Text(b.ToString("X2"), brush), new Point(xHex, y));
                char c = (char)(b & 0x7F);
                context.DrawText(Text(c >= 32 && c < 127 ? c.ToString() : ".", brush), new Point(xText, y));
            }
        }
    }

    (int Offset, EditMode Mode)? HitTest(Point p)
    {
        int line = (int)(p.Y / _lineHeight);
        if (line < 0 || line >= Lines)
            return null;
        double col = p.X / _charWidth;
        for (int i = 0; i < 16; i++)
            if (col >= ByteColumn(i) - 0.5 && col < ByteColumn(i) + 2.5)
                return line * 16 + i < _bytes.Length ? (line * 16 + i, EditMode.Hex) : null;
        int t = (int)Math.Floor(col) - TextColumn;
        if (t >= 0 && t < 16 && line * 16 + t < _bytes.Length)
            return (line * 16 + t, EditMode.Text);
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (e.ClickCount < 2)
        {
            if (SelectionPressed(e))
                e.Handled = true;
            return;
        }
        (int Offset, EditMode Mode)? hit = HitTest(e.GetPosition(this));
        if (hit == null)
            return;
        ClearSelection();
        _mode = hit.Value.Mode;
        _edit = hit.Value.Offset;
        _nibble = 0;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        StopEditing();
    }

    public void StopEditing()
    {
        if (_mode == EditMode.None)
            return;
        _mode = EditMode.None;
        InvalidateVisual();
    }

    void MoveTo(int offset)
    {
        _edit = Math.Clamp(offset, 0, Math.Max(0, _bytes.Length - 1));
        // keep the edited byte visible in the scrolling area
        LineVisible?.Invoke((_edit / 16) * _lineHeight, _lineHeight);
        InvalidateVisual();
    }

    void Write(byte value)
    {
        if (_edit >= _bytes.Length)
            return;
        _bytes[_edit] = value;                       // shown at once, confirmed by the next refresh
        WriteByte?.Invoke(_edit, value);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (SelectionKey(e))
        {
            e.Handled = true;
            return;
        }
        if (_mode == EditMode.None)
            return;
        switch (e.Key)
        {
            case Key.Escape:
            case Key.Enter:
                StopEditing();
                e.Handled = true;
                return;
            case Key.Left:
                if (_mode == EditMode.Hex && _nibble == 1)
                    _nibble = 0;
                else if (_edit > 0)
                {
                    _nibble = _mode == EditMode.Hex ? 1 : 0;
                    MoveTo(_edit - 1);
                }
                InvalidateVisual();
                e.Handled = true;
                return;
            case Key.Right:
                if (_mode == EditMode.Hex && _nibble == 0)
                    _nibble = 1;
                else if (_edit < _bytes.Length - 1)
                {
                    _nibble = 0;
                    MoveTo(_edit + 1);
                }
                InvalidateVisual();
                e.Handled = true;
                return;
            case Key.Up:
                if (_edit >= 16)
                    MoveTo(_edit - 16);
                e.Handled = true;
                return;
            case Key.Down:
                if (_edit + 16 < _bytes.Length)
                    MoveTo(_edit + 16);
                e.Handled = true;
                return;
            case Key.PageUp:
                MoveTo(_edit - 256);
                e.Handled = true;
                return;
            case Key.PageDown:
                MoveTo(_edit + 256);
                e.Handled = true;
                return;
            case Key.Back:
                _nibble = 0;
                MoveTo(_edit - 1);
                e.Handled = true;
                return;
            case Key.Tab:
                _mode = _mode == EditMode.Hex ? EditMode.Text : EditMode.Hex;
                _nibble = 0;
                InvalidateVisual();
                e.Handled = true;
                return;
        }
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (_mode == EditMode.None || string.IsNullOrEmpty(e.Text) || _bytes.Length == 0)
            return;
        e.Handled = true;
        foreach (char ch in e.Text)
        {
            bool last = _edit == _bytes.Length - 1;
            if (_mode == EditMode.Hex)
            {
                int digit = Uri.IsHexDigit(ch) ? Convert.ToInt32(ch.ToString(), 16) : -1;
                if (digit < 0)
                    continue;
                byte old = _bytes[_edit];
                Write(_nibble == 0 ? (byte)((old & 0x0F) | digit << 4) : (byte)((old & 0xF0) | digit));
                if (_nibble == 0)
                    _nibble = 1;
                else if (!last)
                {
                    _nibble = 0;
                    MoveTo(_edit + 1);
                }
            }
            else
            {
                if (ch < 32 || ch > 255)
                    continue;
                Write((byte)ch);
                if (!last)
                    MoveTo(_edit + 1);
            }
        }
        InvalidateVisual();
    }
}
