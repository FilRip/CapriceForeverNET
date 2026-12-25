// Paste in the bytes of a sector (Ctrl+V or the context menu): the window asks whether the bytes are inserted
// (the next bytes move, the sector keeps its size: its last bytes are lost) or replace the bytes from the
// cursor. The clipboard is read as hexadecimal values when the cursor is in the hexadecimal column, as text in
// the text column.
using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;

namespace CapriceForever.Desktop.Views;

public sealed partial class SectorView
{
    MenuItem _pasteItem;

    /// <summary>Ctrl+V or Coller: the window reads the clipboard and asks how to paste.</summary>
    public event Action PasteRequested;

    void InitPaste(ContextMenu menu)
    {
        _pasteItem = new MenuItem { Header = Lang.T("SectorView.Paste"), InputGesture = new KeyGesture(Key.V, KeyModifiers.Control) };
        _pasteItem.Click += (_, _) => PasteRequested?.Invoke();
        menu.Items.Insert(1, _pasteItem);
        menu.Opening += (_, _) => _pasteItem.IsEnabled = _bytes.Length > 0;
    }

    /// <summary>
    /// Where to paste: the edited byte, else the first selected byte, else the last byte clicked (start of the
    /// sector when none), and the column there (it tells how the clipboard is read).
    /// </summary>
    public (int Offset, EditMode Column) PasteTarget
    {
        get
        {
            if (_mode != EditMode.None)
                return (_edit, _mode);
            int first = Array.IndexOf(_selected, true);
            if (first >= 0)
                return (first, _selColumn);
            if (_anchor >= 0 && _anchor < _bytes.Length)
                return (Math.Min(_anchor, Math.Max(0, _caret)), _selColumn);
            return (0, _selColumn);
        }
    }

    /// <summary>Size of the sector shown.</summary>
    public int ByteCount => _bytes.Length;

    /// <summary>
    /// Bytes of the clipboard text: hexadecimal values ("C3 00 BE", "C300BE", "&amp;C3,&amp;00", "0xC3", on one or
    /// more lines) for the hexadecimal column, the characters for the text column (line breaks left out).
    /// Null with the wrong part of the text when it cannot be read.
    /// </summary>
    public static (byte[] Bytes, string Error) ParsePaste(string text, EditMode column)
    {
        text ??= "";
        List<byte> bytes = [];
        if (column == EditMode.Text)
        {
            foreach (char c in text)
            {
                if (c == '\r' || c == '\n')
                    continue;
                if (c > 255)
                    return (null, c.ToString());
                bytes.Add((byte)c);
            }
            return (bytes.ToArray(), null);
        }
        foreach (string part in text.Split(new[] { ' ', ',', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string p = part.TrimStart('&', '#', '$');
            if (p.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                p = p[2..];
            if (p.Length == 1)
                p = "0" + p;
            if (p.Length % 2 != 0)
                return (null, part);
            for (int i = 0; i < p.Length; i += 2)
            {
                if (!byte.TryParse(p.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
                    return (null, part);
                bytes.Add(b);
            }
        }
        return (bytes.ToArray(), null);
    }

    /// <summary>
    /// The sector after the paste of <paramref name="data"/> at <paramref name="offset"/>: inserted (the next bytes
    /// move, the last ones are lost) or replacing (the size does not change; what goes past the end is left out).
    /// </summary>
    public static byte[] Pasted(byte[] sector, byte[] data, int offset, bool insert)
    {
        byte[] result = (byte[])sector.Clone();
        offset = Math.Clamp(offset, 0, sector.Length);
        int n = Math.Min(data.Length, sector.Length - offset);
        if (insert)
            Array.Copy(sector, offset, result, offset + n, sector.Length - offset - n);
        Array.Copy(data, 0, result, offset, n);
        return result;
    }

    /// <summary>The bytes pasted are shown at once and selected (the refresh confirms them).</summary>
    public void ShowPasted(byte[] sector, int offset, int length, EditMode column)
    {
        _bytes = sector;
        _mode = EditMode.None;
        ResetSelection(true);
        if (length > 0)
            SelectRange(offset, Math.Min(length, _bytes.Length - offset), column);
        LineVisible?.Invoke((offset / 16) * _lineHeight, _lineHeight);
        InvalidateVisual();
    }
}
