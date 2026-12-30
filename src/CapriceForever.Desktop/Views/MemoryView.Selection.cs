// Selection in the memory dump, as in a text editor: click (one byte, which becomes the cursor: the byte framed),
// drag (the view scrolls when the pointer goes above or below the lines), Shift+click and Shift+arrows (from the
// anchor), Escape (none). The selection is kept by address while the view scrolls. Ctrl+C or Copier (right click)
// copies its bytes in hexadecimal separated by spaces; Ctrl+V or Coller writes the hexadecimal values of the
// clipboard in place of the selection, or from the cursor (the edited byte, else the byte clicked). Copier le texte
// / Coller le texte (Ctrl+Maj+C / Ctrl+Maj+V) do the same with the characters (ASCII) instead of hexadecimal values. The bytes of a
// selection can be outside the lines shown: the window reads and writes them (MemoryWindow.Clipboard.cs).
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed partial class MemoryView
{
    static readonly IBrush SelectionBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0x5D, 0x9A));

    int _anchor = -1, _caret = -1;                    // start and end of the selection (addresses), -1: none
    bool _dragging;
    MenuItem _copyItem, _pasteItem, _copyTextItem, _pasteTextItem;

    /// <summary>Ctrl+C or Copier (false), Ctrl+Shift+C or Copier le texte (true): the window copies the bytes of the selection.</summary>
    public event Action<bool> CopyRequested;
    /// <summary>Ctrl+V or Coller (false), Ctrl+Shift+V or Coller le texte (true): the window pastes the clipboard (<see cref="PasteTarget"/>).</summary>
    public event Action<bool> PasteRequested;
    /// <summary>The selection changed (shown by the window).</summary>
    public event Action SelectionChanged;

    /// <summary>The selection: its first address and its number of bytes (null: none).</summary>
    public (ushort Start, int Length)? Selection => _anchor < 0 || _caret < 0 ? null
        : ((ushort)Math.Min(_anchor, _caret), Math.Abs(_caret - _anchor) + 1);

    /// <summary>
    /// Where to paste: the edited byte (no limit), else a selection of several bytes (the paste stays in it), else
    /// the byte clicked (no limit), else the first byte shown.
    /// </summary>
    public (ushort Address, int? Limit) PasteTarget
    {
        get
        {
            if (_mode != EditMode.None)
                return (_editAddress, null);
            if (Selection is (ushort start, int length))
                return (start, length > 1 ? length : null);
            return (Highlight ?? _start, null);
        }
    }

    void InitSelection()
    {
        _copyItem = new MenuItem { Header = Lang.T("SectorView.Copy"), InputGesture = new KeyGesture(Key.C, KeyModifiers.Control) };
        _pasteItem = new MenuItem { Header = Lang.T("SectorView.Paste"), InputGesture = new KeyGesture(Key.V, KeyModifiers.Control) };
        _copyTextItem = new MenuItem { Header = Lang.T("Memory.CopyText"), InputGesture = new KeyGesture(Key.C, KeyModifiers.Control | KeyModifiers.Shift) };
        _pasteTextItem = new MenuItem { Header = Lang.T("Memory.PasteText"), InputGesture = new KeyGesture(Key.V, KeyModifiers.Control | KeyModifiers.Shift) };
        _copyItem.Click += (_, _) => CopyRequested?.Invoke(false);
        _pasteItem.Click += (_, _) => PasteRequested?.Invoke(false);
        _copyTextItem.Click += (_, _) => CopyRequested?.Invoke(true);
        _pasteTextItem.Click += (_, _) => PasteRequested?.Invoke(true);
        ContextMenu menu = new() { Items = { _copyItem, _pasteItem, new Separator(), _copyTextItem, _pasteTextItem } };
        menu.Opening += (_, _) => _copyItem.IsEnabled = _copyTextItem.IsEnabled = Selection != null || _mode != EditMode.None;
        ContextMenu = menu;
    }

    public void ClearSelection()
    {
        if (_anchor < 0)
            return;
        _anchor = _caret = -1;
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    /// <summary>Selects <paramref name="length"/> bytes from <paramref name="start"/> (the bytes pasted, the tests).</summary>
    public void Select(ushort start, int length)
    {
        _anchor = start;
        _caret = Math.Min(0xFFFF, start + Math.Max(1, length) - 1);
        Highlight = start;
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    bool IsSelected(ushort address) => Selection is (ushort s, int n) && address >= s && address < s + n;

    /// <summary>Address of the byte under the pointer, or the nearest one (drag out of the bytes).</summary>
    int NearestAddress(Point p)
    {
        int line = Math.Clamp((int)Math.Floor(p.Y / _lineHeight), 0, _lines - 1);
        double col = p.X / _charWidth;
        int i;
        if (col >= TextColumn - 1)
            i = Math.Clamp((int)Math.Floor(col) - TextColumn, 0, _bytesPerLine - 1);
        else
        {
            i = 0;
            for (int k = 0; k < _bytesPerLine; k++)
                if (col >= ByteColumn(k) - 0.5)
                    i = k;
        }
        return Math.Min(0xFFFF, _start + line * _bytesPerLine + i);
    }

    /// <summary>A click: right button out of the selection selects the byte (then the menu); left: a new selection.</summary>
    void SelectionPressed(PointerPressedEventArgs e)
    {
        PointerPoint point = e.GetCurrentPoint(this);
        (int Index, EditMode Mode)? hit = HitTest(point.Position);
        if (point.Properties.IsRightButtonPressed)
        {
            if (hit != null && !IsSelected((ushort)(_start + hit.Value.Index)) && _mode == EditMode.None)
                Select((ushort)(_start + hit.Value.Index), 1);
            return;
        }
        if (!point.Properties.IsLeftButtonPressed || hit == null)
            return;
        int a = Math.Min(0xFFFF, _start + hit.Value.Index);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && _anchor >= 0)
            _caret = a;
        else
            _anchor = _caret = a;
        Highlight = (ushort)a;
        _dragging = true;
        e.Pointer.Capture(this);
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    /// <summary>The selection follows the pointer; above or below the lines the view scrolls by a line.</summary>
    void SelectionMoved(PointerEventArgs e)
    {
        if (!_dragging || _anchor < 0)
            return;
        Point p = e.GetPosition(this);
        if (p.Y < 0 && _start > 0)
            StartChanged?.Invoke((ushort)Math.Max(0, _start - _bytesPerLine));
        else if (p.Y > _lines * _lineHeight && _start + ByteCount <= 0xFFFF)
            StartChanged?.Invoke((ushort)(_start + _bytesPerLine));
        int a = NearestAddress(p);
        if (a == _caret)
            return;
        _caret = a;
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging)
            return;
        _dragging = false;
        e.Pointer.Capture(null);
    }

    /// <summary>Ctrl+C, Ctrl+V; out of the edit mode Escape and Shift+arrows. True when handled.</summary>
    bool SelectionKey(KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (ctrl && e.Key == Key.C)
        {
            CopyRequested?.Invoke(shift);
            return true;
        }
        if (ctrl && e.Key == Key.V)
        {
            PasteRequested?.Invoke(shift);
            return true;
        }
        if (_mode != EditMode.None)
            return false;
        if (e.Key == Key.Escape && _anchor >= 0)
        {
            ClearSelection();
            return true;
        }
        int step = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -_bytesPerLine,
            Key.Down => _bytesPerLine,
            _ => 0,
        };
        if (step == 0 || !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            return false;
        if (_anchor < 0)
            _anchor = _caret = Highlight ?? _start;
        _caret = Math.Clamp(_caret + step, 0, 0xFFFF);
        // the end of the selection stays visible
        int offset = _caret - _start;
        if (offset < 0)
            StartChanged?.Invoke((ushort)(_caret - _caret % _bytesPerLine));
        else if (offset >= ByteCount)
            StartChanged?.Invoke((ushort)(_start + (offset / _bytesPerLine - (_lines - 1)) * _bytesPerLine));
        InvalidateVisual();
        SelectionChanged?.Invoke();
        return true;
    }

    /// <summary>The background of a selected byte (the space after it too when the next byte of the line is selected).</summary>
    void RenderSelection(DrawingContext context, ushort address, int i, double xHex, double xText, double y)
    {
        if (!IsSelected(address))
            return;
        bool next = i < _bytesPerLine - 1 && address < 0xFFFF && IsSelected((ushort)(address + 1));
        double width = next ? (ByteColumn(i + 1) - ByteColumn(i)) * _charWidth : 2 * _charWidth;
        context.FillRectangle(SelectionBrush, new Rect(xHex, y, width, _lineHeight));
        context.FillRectangle(SelectionBrush, new Rect(xText, y, _charWidth, _lineHeight));
    }
}
