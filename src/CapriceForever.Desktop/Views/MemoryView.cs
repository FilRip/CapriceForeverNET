// Memory dump (window Mémoire): lines of bytes (hexadecimal + text), 16 bytes per line in groups of 8 by default
// (BytesPerLine, GroupSize: groups separated by two spaces), as many lines as the height holds (AutoLines), with an
// edit mode. The bytes modified (SetContent's mask) are drawn in the "modified" colour of the theme. Double-click on a byte: hexadecimal input from this byte; double-click in the text part: text input.
// Selection, copy and paste: MemoryView.Selection.cs.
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
    public const int DefaultLines = 16;
    const int FirstByteColumn = 6;                    // "0000  "

    readonly Typeface _typeface;
    readonly double _fontSize;
    double _charWidth, _lineHeight;

    ushort _start;
    byte[] _bytes = new byte[DefaultLines * 16];
    int _lines = DefaultLines, _bytesPerLine = 16, _groupSize = 8;
    EditMode _mode;
    ushort _editAddress;
    int _nibble;                                      // 0 = high digit, 1 = low digit

    /// <summary>Byte shown with a frame (address of a register).</summary>
    public ushort? Highlight { get; set; }

    /// <summary>The bytes found by the search (their first address, their number): filled in the hexadecimal and the text.</summary>
    public (ushort Address, int Length)? Found { get; set; }

    /// <summary>A byte typed by the user: to write into the CPC memory.</summary>
    public event Action<ushort, byte> WriteByte;
    /// <summary>The view wants another start address (scrolling, editing past the last line).</summary>
    public event Action<ushort> StartChanged;
    /// <summary>The byte under the mouse pointer (null: the pointer left the bytes).</summary>
    public event Action<ushort?> AddressPointed;
    /// <summary>The number of lines changed (AutoLines: another height): the bytes to read are not the same.</summary>
    public event Action LinesChanged;

    /// <summary>Lines shown (16 by default; with AutoLines: those the height holds).</summary>
    public int Lines => _lines;

    /// <summary>The number of lines follows the height given to the view (a window that can be resized).</summary>
    public bool AutoLines { get; set; }

    /// <summary>Bytes of a line (1 to 64).</summary>
    public int BytesPerLine
    {
        get => _bytesPerLine;
        set
        {
            value = Math.Clamp(value, 1, 64);
            if (value == _bytesPerLine)
                return;
            _bytesPerLine = value;
            _bytes = new byte[_lines * _bytesPerLine];
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>Bytes of a group (0: no groups); two spaces between the groups.</summary>
    public int GroupSize
    {
        get => _groupSize;
        set
        {
            value = Math.Max(0, value);
            if (value == _groupSize)
                return;
            _groupSize = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>Number of bytes shown (lines x bytes per line).</summary>
    public int ByteCount => _lines * _bytesPerLine;

    public MemoryView(FontFamily font, double fontSize)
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

    public ushort Start => _start;
    public bool IsEditing => _mode != EditMode.None;

    FormattedText Text(string s, IBrush brush = null) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, _fontSize, brush ?? Brushes.White);

    bool[] _modified;

    /// <summary>
    /// New content (<see cref="ByteCount"/> bytes from <paramref name="start"/>); <paramref name="modified"/>: the
    /// bytes modified (null: none), drawn in the "modified" colour.
    /// </summary>
    public void SetContent(ushort start, ReadOnlySpan<byte> bytes, bool[] modified = null)
    {
        _start = start;
        Array.Clear(_bytes);
        bytes[..Math.Min(bytes.Length, _bytes.Length)].CopyTo(_bytes);
        _modified = modified;
        InvalidateVisual();
    }

    /// <summary>The byte of the index shown is modified (for the tests).</summary>
    public bool IsModifiedShown(int index) => _modified != null && index < _modified.Length && _modified[index];

    protected override Size MeasureOverride(Size availableSize) =>
        new((TextColumn + _bytesPerLine + 1) * _charWidth,
            AutoLines && !double.IsInfinity(availableSize.Height) ? availableSize.Height : _lines * _lineHeight + 2);

    /// <summary>AutoLines: as many lines as the height holds.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!AutoLines || _lineHeight <= 0)
            return;
        int lines = Math.Max(1, (int)((e.NewSize.Height - 2) / _lineHeight));
        if (lines == _lines)
            return;
        _lines = lines;
        _bytes = new byte[_lines * _bytesPerLine];
        InvalidateMeasure();
        InvalidateVisual();
        LinesChanged?.Invoke();
    }

    /// <summary>Column of a byte of a line: 3 characters each, one more between two groups (two spaces).</summary>
    int ByteColumn(int i) => FirstByteColumn + i * 3 + (_groupSize > 0 ? i / _groupSize : 0);

    int TextColumn => ByteColumn(_bytesPerLine - 1) + 2 + 2;

    static readonly IBrush FoundBrush = new SolidColorBrush(Color.FromArgb(0x90, 0x2E, 0x8B, 0x57));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        IImmutableSolidColorBrush foreground = Brushes.White;
        SolidColorBrush editBrush = new(Color.FromRgb(0x26, 0x5E, 0xA8));
        Pen highlightPen = new(Brushes.Orange, 1);
        int textColumn = TextColumn;
        for (int line = 0; line < _lines; line++)
        {
            double y = line * _lineHeight;
            ushort lineAddress = (ushort)(_start + line * _bytesPerLine);
            context.DrawText(Text(lineAddress.ToString("X4")), new Point(0, y));
            for (int i = 0; i < _bytesPerLine; i++)
            {
                ushort a = (ushort)(lineAddress + i);
                byte b = _bytes[line * _bytesPerLine + i];
                double xHex = ByteColumn(i) * _charWidth;
                double xText = (textColumn + i) * _charWidth;
                RenderSelection(context, a, i, xHex, xText, y);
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
                if (Found is (ushort f, int n) && (ushort)(a - f) < n)
                {
                    context.FillRectangle(FoundBrush, new Rect(xHex - 1, y, 2 * _charWidth + 2, _lineHeight));
                    context.FillRectangle(FoundBrush, new Rect(xText, y, _charWidth, _lineHeight));
                }
                int index = line * _bytesPerLine + i;
                IBrush brush = _modified != null && index < _modified.Length && _modified[index] ? AppTheme.DasmBrush("Modified") : foreground;
                context.DrawText(Text(b.ToString("X2"), brush), new Point(xHex, y));
                char c = (char)(b & 0x7F);
                context.DrawText(Text(c >= 32 && c < 127 ? c.ToString() : ".", brush), new Point(xText, y));
            }
        }
    }

    /// <summary>Byte under the pointer and part of the dump (hexadecimal or text).</summary>
    (int Index, EditMode Mode)? HitTest(Point p)
    {
        int line = (int)(p.Y / _lineHeight);
        if (line < 0 || line >= _lines)
            return null;
        double col = p.X / _charWidth;
        for (int i = 0; i < _bytesPerLine; i++)
            if (col >= ByteColumn(i) - 0.5 && col < ByteColumn(i) + 2.5)
                return (line * _bytesPerLine + i, EditMode.Hex);
        int t = (int)Math.Floor(col) - TextColumn;
        if (t >= 0 && t < _bytesPerLine)
            return (line * _bytesPerLine + t, EditMode.Text);
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (e.ClickCount < 2 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            SelectionPressed(e);
            return;
        }
        (int Index, EditMode Mode)? hit = HitTest(e.GetPosition(this));
        if (hit == null)
            return;
        // the edit mode: the selection of the first click left
        _dragging = false;
        e.Pointer.Capture(null);
        _anchor = _caret = -1;
        SelectionChanged?.Invoke();
        _mode = hit.Value.Mode;
        _editAddress = (ushort)(_start + hit.Value.Index);
        _nibble = 0;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        SelectionMoved(e);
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
        StartChanged?.Invoke((ushort)(_start + (e.Delta.Y < 0 ? 4 : -4) * _bytesPerLine));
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
        Highlight = _editAddress;                     // the cursor stays there (Coller from the context menu)
        InvalidateVisual();
    }

    void MoveTo(int address)
    {
        _editAddress = (ushort)address;
        int offset = (ushort)(_editAddress - _start);
        // keep the edited byte visible (the lines keep their start: whole lines before or after)
        if (offset >= 0x8000)
            StartChanged?.Invoke((ushort)(_start - (0x10000 - offset + _bytesPerLine - 1) / _bytesPerLine * _bytesPerLine));   // before the view
        else if (offset >= _lines * _bytesPerLine)
            StartChanged?.Invoke((ushort)(_start + (offset / _bytesPerLine - (_lines - 1)) * _bytesPerLine));                // after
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
                MoveTo(_editAddress - _bytesPerLine);
                e.Handled = true;
                return;
            case Key.Down:
                MoveTo(_editAddress + _bytesPerLine);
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
