// Memory dump of the debugger: 16 lines of 16 bytes (hexadecimal + text), with an edit mode.
// Double-click on a byte: hexadecimal input from this byte; double-click in the text part: text input.
// Enter or Escape leaves the edit mode.
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed partial class MemoryView : Control
{
    public const int Lines = 16;
    const int FirstByteColumn = 6;                    // "0000  "
    const int TextColumn = FirstByteColumn + 16 * 3 + 2;

    readonly Typeface _typeface;
    readonly double _fontSize;
    double _charWidth, _lineHeight;

    ushort _start;
    readonly byte[] _bytes = new byte[Lines * 16];
    EditMode _mode;
    ushort _editAddress;
    int _nibble;                                      // 0 = high digit, 1 = low digit

    /// <summary>Byte shown with a frame (address of a register).</summary>
    public ushort? Highlight { get; set; }

    /// <summary>A byte typed by the user: to write into the CPC memory.</summary>
    public event Action<ushort, byte> WriteByte;
    /// <summary>The view wants another start address (scrolling, editing past the last line).</summary>
    public event Action<ushort> StartChanged;
    /// <summary>The byte under the mouse pointer (null: the pointer left the bytes).</summary>
    public event Action<ushort?> AddressPointed;

    public MemoryView(FontFamily font, double fontSize)
    {
        _typeface = new Typeface(font);
        _fontSize = fontSize;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        FormattedText probe = Text("0");
        _charWidth = probe.WidthIncludingTrailingWhitespace;
        _lineHeight = Math.Ceiling(probe.Height);
    }

    public ushort Start => _start;
    public bool IsEditing => _mode != EditMode.None;

    FormattedText Text(string s, IBrush brush = null) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, _fontSize, brush ?? Brushes.White);

    /// <summary>New content (256 bytes from <paramref name="start"/>).</summary>
    public void SetContent(ushort start, ReadOnlySpan<byte> bytes)
    {
        _start = start;
        bytes[..Math.Min(bytes.Length, _bytes.Length)].CopyTo(_bytes);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new((TextColumn + 16 + 1) * _charWidth, Lines * _lineHeight + 2);

    static int ByteColumn(int i) => FirstByteColumn + i * 3 + (i >= 8 ? 1 : 0);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        IImmutableSolidColorBrush foreground = Brushes.White;
        SolidColorBrush editBrush = new(Color.FromRgb(0x26, 0x5E, 0xA8));
        Pen highlightPen = new(Brushes.Orange, 1);
        for (int line = 0; line < Lines; line++)
        {
            double y = line * _lineHeight;
            ushort lineAddress = (ushort)(_start + line * 16);
            context.DrawText(Text(lineAddress.ToString("X4")), new Point(0, y));
            for (int i = 0; i < 16; i++)
            {
                ushort a = (ushort)(lineAddress + i);
                byte b = _bytes[line * 16 + i];
                double xHex = ByteColumn(i) * _charWidth;
                double xText = (TextColumn + i) * _charWidth;
                if (_mode != EditMode.None && a == _editAddress)
                {
                    // edited byte: highlighted in the active part, framed in the other one
                    if (_mode == EditMode.Hex)
                    {
                        context.FillRectangle(editBrush, new Rect(xHex + _nibble * _charWidth, y, _charWidth, _lineHeight));
                        context.DrawRectangle(highlightPen, new Rect(xText, y, _charWidth, _lineHeight));
                    }
                    else
                    {
                        context.FillRectangle(editBrush, new Rect(xText, y, _charWidth, _lineHeight));
                        context.DrawRectangle(highlightPen, new Rect(xHex, y, 2 * _charWidth, _lineHeight));
                    }
                }
                else if (Highlight == a)
                    context.DrawRectangle(highlightPen, new Rect(xHex - 1, y, 2 * _charWidth + 2, _lineHeight));
                context.DrawText(Text(b.ToString("X2"), foreground), new Point(xHex, y));
                char c = (char)(b & 0x7F);
                context.DrawText(Text(c >= 32 && c < 127 ? c.ToString() : ".", foreground), new Point(xText, y));
            }
        }
    }

    /// <summary>Byte under the pointer and part of the dump (hexadecimal or text).</summary>
    (int Index, EditMode Mode)? HitTest(Point p)
    {
        int line = (int)(p.Y / _lineHeight);
        if (line < 0 || line >= Lines)
            return null;
        double col = p.X / _charWidth;
        for (int i = 0; i < 16; i++)
            if (col >= ByteColumn(i) - 0.5 && col < ByteColumn(i) + 2.5)
                return (line * 16 + i, EditMode.Hex);
        int t = (int)Math.Floor(col) - TextColumn;
        if (t >= 0 && t < 16)
            return (line * 16 + t, EditMode.Text);
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (e.ClickCount < 2)
            return;
        (int Index, EditMode Mode)? hit = HitTest(e.GetPosition(this));
        if (hit == null)
            return;
        _mode = hit.Value.Mode;
        _editAddress = (ushort)(_start + hit.Value.Index);
        _nibble = 0;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        (int Index, EditMode Mode)? hit = HitTest(e.GetPosition(this));
        AddressPointed?.Invoke(hit == null ? null : (ushort)(_start + hit.Value.Index));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        AddressPointed?.Invoke(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        e.Handled = true;
        StartChanged?.Invoke((ushort)(_start + (e.Delta.Y < 0 ? 0x40 : -0x40)));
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

    void MoveTo(int address)
    {
        _editAddress = (ushort)address;
        int offset = (ushort)(_editAddress - _start);
        // keep the edited byte visible
        if (offset >= 0x8000)
            StartChanged?.Invoke((ushort)(_editAddress & 0xFFF0));                     // before the view
        else if (offset >= Lines * 16)
            StartChanged?.Invoke((ushort)((_editAddress - (Lines - 1) * 16) & 0xFFF0));  // after
        InvalidateVisual();
    }

    void Write(byte value)
    {
        int index = (ushort)(_editAddress - _start);
        if (index < _bytes.Length)
            _bytes[index] = value;    // shown at once, confirmed by the next refresh
        WriteByte?.Invoke(_editAddress, value);
    }

    byte CurrentByte()
    {
        int index = (ushort)(_editAddress - _start);
        return index < _bytes.Length ? _bytes[index] : (byte)0;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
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
                else
                {
                    _nibble = _mode == EditMode.Hex ? 1 : 0;
                    MoveTo(_editAddress - 1);
                }
                InvalidateVisual();
                e.Handled = true;
                return;
            case Key.Right:
                if (_mode == EditMode.Hex && _nibble == 0)
                    _nibble = 1;
                else
                {
                    _nibble = 0;
                    MoveTo(_editAddress + 1);
                }
                InvalidateVisual();
                e.Handled = true;
                return;
            case Key.Up:
                MoveTo(_editAddress - 16);
                e.Handled = true;
                return;
            case Key.Down:
                MoveTo(_editAddress + 16);
                e.Handled = true;
                return;
            case Key.Back:
                _nibble = 0;
                MoveTo(_editAddress - 1);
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
        if (_mode == EditMode.None || string.IsNullOrEmpty(e.Text))
            return;
        e.Handled = true;
        foreach (char ch in e.Text)
        {
            if (_mode == EditMode.Hex)
            {
                int digit = Uri.IsHexDigit(ch) ? Convert.ToInt32(ch.ToString(), 16) : -1;
                if (digit < 0)
                    continue;
                byte old = CurrentByte();
                byte value = _nibble == 0 ? (byte)((old & 0x0F) | digit << 4) : (byte)((old & 0xF0) | digit);
                Write(value);
                if (_nibble == 0)
                    _nibble = 1;
                else
                {
                    _nibble = 0;
                    MoveTo(_editAddress + 1);
                }
            }
            else
            {
                if (ch < 32 || ch > 255)
                    continue;
                Write((byte)ch);
                MoveTo(_editAddress + 1);
            }
        }
        InvalidateVisual();
    }
}
