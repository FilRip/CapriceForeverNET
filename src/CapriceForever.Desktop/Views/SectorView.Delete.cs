// Delete in the bytes of a sector (Del or the context menu, after a confirmation asked by the window): the
// selected bytes are taken away, the next bytes move back, and the sector, which keeps its size, is completed
// with &00 at its end.
using System;
using Avalonia.Controls;
using Avalonia.Input;

namespace CapriceForever.Desktop.Views;

public sealed partial class SectorView
{
    MenuItem _deleteItem;

    /// <summary>Del or Supprimer with bytes selected: the window asks for a confirmation and deletes them.</summary>
    public event Action DeleteRequested;

    void InitDelete(ContextMenu menu)
    {
        _deleteItem = new MenuItem { Header = Lang.T("SectorView.Delete"), InputGesture = new KeyGesture(Key.Delete) };
        _deleteItem.Click += (_, _) => DeleteRequested?.Invoke();
        menu.Items.Insert(2, _deleteItem);
        menu.Opening += (_, _) => _deleteItem.IsEnabled = HasSelection;
    }

    /// <summary>Number of selected bytes.</summary>
    public int SelectedCount
    {
        get
        {
            int n = 0;
            foreach (bool b in _selected)
                if (b)
                    n++;
            return n;
        }
    }

    /// <summary>Copy of the selection (one flag per byte).</summary>
    public bool[] SelectionMask => (bool[])_selected.Clone();

    /// <summary>The sector without the bytes of <paramref name="mask"/>: the next ones move back, &amp;00 at the end.</summary>
    public static byte[] Deleted(byte[] sector, bool[] mask)
    {
        byte[] result = new byte[sector.Length];
        int k = 0;
        for (int i = 0; i < sector.Length; i++)
            if (i >= mask.Length || !mask[i])
                result[k++] = sector[i];
        return result;
    }

    /// <summary>The sector after a deletion, shown at once; the cursor on the first deleted byte.</summary>
    public void ShowDeleted(byte[] sector, int first)
    {
        _bytes = sector;
        _mode = EditMode.None;
        ResetSelection(true);
        ClearSelection();
        _anchor = _caret = Math.Clamp(first, 0, Math.Max(0, _bytes.Length - 1));
        InvalidateVisual();
    }
}
