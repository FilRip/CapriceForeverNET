// Selection in the bytes of a sector, as in a text editor: click, drag, Shift+click (from the anchor),
// Ctrl+click (another range; on a selected byte: removes it), Ctrl+A, Shift+arrows. Ctrl+C or the context menu
// (right click) copies the selection: the hexadecimal values ("C3 00 BE") when it was made in the hexadecimal
// column, the text when it was made in the text column; one line per range. Paste: SectorView.Paste.cs, delete: SectorView.Delete.cs.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed partial class SectorView
{
    bool[] _selected = [];                            // selected bytes
    bool[] _base = [];                                // selection before the range being made (Ctrl, Shift)
    int _anchor = -1, _caret = -1;                    // start and end of the range being made
    bool _removing;                                   // Ctrl+click on a selected byte: the range is taken away
    bool _dragging;
    EditMode _selColumn = EditMode.Hex;               // column where the selection was made
    MenuItem _copyItem, _selectAllItem;

    /// <summary>True when bytes are selected.</summary>
    public bool HasSelection => Array.IndexOf(_selected, true) >= 0;

    /// <summary>Column of the selection: hexadecimal or text.</summary>
    public EditMode SelectionColumn => _selColumn;

    void InitSelection()
    {
        _copyItem = new MenuItem { Header = Lang.T("SectorView.Copy"), InputGesture = new KeyGesture(Key.C, KeyModifiers.Control) };
        _selectAllItem = new MenuItem { Header = Lang.T("SectorView.SelectAll"), InputGesture = new KeyGesture(Key.A, KeyModifiers.Control) };
        _copyItem.Click += async (_, _) => await CopySelection();
        _selectAllItem.Click += (_, _) => SelectAll();
        ContextMenu menu = new() { Items = { _copyItem, _selectAllItem } };
        menu.Opening += (_, _) =>
        {
            _copyItem.IsEnabled = HasSelection;
            _selectAllItem.IsEnabled = _bytes.Length > 0;
        };
        ContextMenu = menu;
        InitPaste(menu);
        InitDelete(menu);
    }

    /// <summary>The selection is kept when the same sector is refreshed, cleared otherwise.</summary>
    void ResetSelection(bool keep)
    {
        if (keep && _selected.Length == _bytes.Length)
            return;
        _selected = new bool[_bytes.Length];
        _base = new bool[_bytes.Length];
        _anchor = _caret = -1;
        _dragging = false;
    }

    public void ClearSelection()
    {
        Array.Clear(_selected);
        _anchor = _caret = -1;
        InvalidateVisual();
    }

    public void SelectAll()
    {
        if (_bytes.Length == 0)
            return;
        Array.Fill(_selected, true);
        _anchor = 0;
        _caret = _bytes.Length - 1;
        InvalidateVisual();
    }

    /// <summary>Selects <paramref name="length"/> bytes from <paramref name="offset"/> (tests); <paramref name="add"/>: as Ctrl.</summary>
    public void SelectRange(int offset, int length, EditMode column, bool add = false)
    {
        if (!add)
            Array.Clear(_selected);
        _selColumn = column;
        for (int i = Math.Max(0, offset); i < Math.Min(_bytes.Length, offset + length); i++)
            _selected[i] = true;
        _anchor = offset;
        _caret = offset + length - 1;
        InvalidateVisual();
    }

    /// <summary>The selection after the range anchor..caret is applied to the selection it started from.</summary>
    void ApplyRange()
    {
        if (_anchor < 0 || _caret < 0)
            return;
        Array.Copy(_base, _selected, _selected.Length);
        int from = Math.Min(_anchor, _caret), to = Math.Max(_anchor, _caret);
        for (int i = from; i <= to && i < _selected.Length; i++)
            _selected[i] = !_removing;
        InvalidateVisual();
    }

    /// <summary>Byte under the pointer, or the nearest one of the line (drag out of the bytes).</summary>
    int NearestByte(Point p)
    {
        int line = Math.Clamp((int)(p.Y / _lineHeight), 0, Math.Max(0, Lines - 1));
        double col = p.X / _charWidth;
        int i;
        if (_selColumn == EditMode.Text)
            i = Math.Clamp((int)Math.Floor(col) - TextColumn, 0, 15);
        else
        {
            i = 0;
            for (int k = 0; k < 16; k++)
                if (col >= ByteColumn(k) - 0.5)
                    i = k;
        }
        if (p.Y < 0)
            return 0;
        return Math.Clamp(line * 16 + i, 0, Math.Max(0, _bytes.Length - 1));
    }

    /// <summary>Left button: start of a selection (Shift: from the anchor; Ctrl: another range). True when handled.</summary>
    bool SelectionPressed(PointerPressedEventArgs e)
    {
        PointerPoint point = e.GetCurrentPoint(this);
        (int Offset, EditMode Mode)? hit = HitTest(point.Position);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (point.Properties.IsRightButtonPressed)
        {
            // a right click out of the selection selects the byte under the pointer (then the menu opens)
            if (hit != null && !_selected[hit.Value.Offset])
            {
                Array.Clear(_selected);
                _selColumn = hit.Value.Mode;
                _selected[hit.Value.Offset] = true;
                _anchor = _caret = hit.Value.Offset;
                InvalidateVisual();
            }
            return false;
        }
        if (!point.Properties.IsLeftButtonPressed)
            return false;
        if (hit == null)
        {
            if (!shift && !ctrl)
                ClearSelection();
            return false;
        }
        int o = hit.Value.Offset;
        if (shift && _anchor >= 0)
        {
            // from the anchor to here, added to what was selected before this range
            _caret = o;
        }
        else if (ctrl)
        {
            Array.Copy(_selected, _base, _selected.Length);
            _removing = _selected[o];
            if (!HasSelection)
                _selColumn = hit.Value.Mode;
            _anchor = _caret = o;
        }
        else
        {
            Array.Clear(_base);
            _removing = false;
            _selColumn = hit.Value.Mode;
            _anchor = _caret = o;
        }
        ApplyRange();
        _dragging = true;
        e.Pointer.Capture(this);
        return true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging || _anchor < 0)
            return;
        int o = NearestByte(e.GetPosition(this));
        if (o == _caret)
            return;
        _caret = o;
        ApplyRange();
        LineVisible?.Invoke((_caret / 16) * _lineHeight, _lineHeight);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            _dragging = false;
            e.Pointer.Capture(null);
        }
    }

    /// <summary>Ctrl+C, Ctrl+A, Ctrl+V, Del, Escape, Shift+arrows (out of the edit mode). True when handled.</summary>
    bool SelectionKey(KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (ctrl && e.Key == Key.C)
        {
            _ = CopySelection();
            return true;
        }
        if (ctrl && e.Key == Key.A)
        {
            SelectAll();
            return true;
        }
        if (ctrl && e.Key == Key.V)
        {
            PasteRequested?.Invoke();
            return true;
        }
        if (_mode != EditMode.None)
            return false;
        if (e.Key == Key.Delete && HasSelection)
        {
            DeleteRequested?.Invoke();
            return true;
        }
        if (e.Key == Key.Escape && HasSelection)
        {
            ClearSelection();
            return true;
        }
        int step = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -16,
            Key.Down => 16,
            Key.PageUp => -256,
            Key.PageDown => 256,
            _ => 0
        };
        if (step == 0 || !e.KeyModifiers.HasFlag(KeyModifiers.Shift) || _bytes.Length == 0)
            return false;
        if (_anchor < 0)
        {
            Array.Clear(_base);
            _removing = false;
            _anchor = _caret = 0;
        }
        _caret = Math.Clamp(_caret + step, 0, _bytes.Length - 1);
        ApplyRange();
        LineVisible?.Invoke((_caret / 16) * _lineHeight, _lineHeight);
        return true;
    }

    /// <summary>
    /// Text of the selection: hexadecimal values separated by spaces, or the characters shown in the text column
    /// (a dot for the bytes that are not printable); one line per range of consecutive bytes.
    /// </summary>
    public string SelectionText()
    {
        List<string> ranges = [];
        StringBuilder sb = new();
        for (int i = 0; i <= _selected.Length; i++)
        {
            if (i < _selected.Length && _selected[i])
            {
                if (_selColumn == EditMode.Text)
                    sb.Append(Printable(_bytes[i]));
                else
                {
                    if (sb.Length > 0)
                        sb.Append(' ');
                    sb.Append(_bytes[i].ToString("X2"));
                }
            }
            else if (sb.Length > 0)
            {
                ranges.Add(sb.ToString());
                sb.Clear();
            }
        }
        return string.Join(Environment.NewLine, ranges);
    }

    static char Printable(byte b)
    {
        char c = (char)(b & 0x7F);
        return c >= 32 && c < 127 ? c : '.';
    }

    /// <summary>The selection in the clipboard.</summary>
    public async Task CopySelection()
    {
        if (!HasSelection)
            return;
        string text = SelectionText();
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    /// <summary>Highlight of a selected byte: strong in the column of the selection, light in the other one.</summary>
    void RenderSelection(DrawingContext context, int offset, double xHex, double xText, double y)
    {
        if (offset >= _selected.Length || !_selected[offset])
            return;
        IBrush strong = SelectionStrong, light = SelectionLight;
        bool nextSelected = offset % 16 != 15 && offset + 1 < _selected.Length && _selected[offset + 1];
        // in the hexadecimal column the space after a byte is filled when the next byte is selected too
        double hexWidth = (nextSelected ? 3 + (offset % 16 == 7 ? 1 : 0) : 2) * _charWidth;
        context.FillRectangle(_selColumn == EditMode.Hex ? strong : light, new Rect(xHex, y, hexWidth, _lineHeight));
        context.FillRectangle(_selColumn == EditMode.Text ? strong : light, new Rect(xText, y, _charWidth, _lineHeight));
    }

    static readonly IBrush SelectionStrong = new SolidColorBrush(Color.FromRgb(0x2F, 0x5D, 0x9A));
    static readonly IBrush SelectionLight = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x55));
}
