// Outils > Mémoire: the search. A text or bytes in hexadecimal (C3 00 BB, ?? any byte), as typed or as a regular
// expression, the case respected or not, the bit 7 of the bytes ignored or not (the texts of the ROMs), in the
// memory shown and, when asked, in the ROMs too (lower ROM, upper ROMs present: the view goes to the ROM where it is
// found). Suivant / Précédent (Entrée / Maj+Entrée) go from the last bytes found, round the memory; the bytes found
// are coloured (CapriceForever.Core.Debug.MemorySearch).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class MemoryWindow
{
    readonly TextBox _searchBox = new() { Width = 260, Watermark = Lang.T("Memory.SearchWatermark") };
    readonly RadioButton _searchText = new() { Content = Lang.T("Disk.Text"), GroupName = "MemorySearch", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly RadioButton _searchHex = new() { Content = Lang.T("Disk.Hex"), GroupName = "MemorySearch", VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _searchRegex = new() { Content = Lang.T("Memory.SearchRegex"), VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _searchCase = new() { Content = Lang.T("Disk.MatchCase"), VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _searchBit7 = new() { Content = Lang.T("Memory.SearchBit7"), VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _searchRoms = new() { Content = Lang.T("Memory.SearchRoms"), VerticalAlignment = VerticalAlignment.Center };
    (int Block, ushort Address, int Length)? _found;
    bool _searching;

    /// <summary>The line of the search: the text, its kind, the options, Précédent / Suivant.</summary>
    Control BuildSearchRow()
    {
        ToolTip.SetTip(_searchBox, Lang.T("Memory.SearchTip"));
        ToolTip.SetTip(_searchRegex, Lang.T("Memory.SearchRegexTip"));
        ToolTip.SetTip(_searchBit7, Lang.T("Memory.SearchBit7Tip"));
        ToolTip.SetTip(_searchRoms, Lang.T("Memory.SearchRomsTip"));
        Button previous = new() { Content = Lang.T("Disk.Previous") };
        Button next = new() { Content = Lang.T("Disk.Next") };
        previous.Click += async (_, _) => await Search(backward: true);
        next.Click += async (_, _) => await Search(backward: false);
        _searchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await Search(backward: (e.KeyModifiers & KeyModifiers.Shift) != 0);
            }
        };
        // another search: from the place shown
        _searchBox.TextChanged += (_, _) => ForgetFound();
        foreach (Avalonia.Controls.Primitives.ToggleButton t in new Avalonia.Controls.Primitives.ToggleButton[] { _searchText, _searchHex, _searchRegex, _searchCase, _searchBit7, _searchRoms })
            t.IsCheckedChanged += (_, _) => ForgetFound();
        return new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                Spaced(new TextBlock { Text = Lang.T("Disk.Search"), VerticalAlignment = VerticalAlignment.Center }),
                Spaced(_searchBox), Spaced(_searchText), Spaced(_searchHex), Spaced(_searchRegex), Spaced(_searchCase),
                Spaced(_searchBit7), Spaced(_searchRoms), Spaced(previous), Spaced(next),
            },
        };
    }

    void ForgetFound()
    {
        _found = null;
        _memory.Found = null;
        _memory.InvalidateVisual();
    }

    /// <summary>The range of a block searched: a ROM its 16 KB, the RAM and the memory seen by the Z80 their 64 KB.</summary>
    static (int First, int Last) Range(int block) => block < 0 && CpcMachine.RomBlockStart(block) == 0 ? (0x0000, 0x3FFF)
        : block < 0 ? (0xC000, 0xFFFF) : (0x0000, 0xFFFF);

    async Task Search(bool backward)
    {
        if (_searching)
            return;
        Regex regex = MemorySearch.Build(_searchBox.Text, _searchHex.IsChecked == true, _searchRegex.IsChecked == true, _searchCase.IsChecked == true, out string error);
        if (regex == null)
        {
            _status.Text = Lang.F("Memory.SearchInvalid", error);
            return;
        }
        _searching = true;
        try
        {
            // the areas: the memory shown, then the ROMs (when asked)
            List<int> blocks = [_block];
            if (_searchRoms.IsChecked == true)
                blocks.AddRange(_roms.Select(r => r.Block).Where(b => b != _block));
            bool bit7 = _searchBit7.IsChecked == true;
            List<string> texts = await _runner.InvokeAsync(m => blocks.Select(b =>
            {
                (int first, int last) = Range(b);
                byte[] bytes = new byte[last - first + 1];
                for (int i = 0; i < bytes.Length; i++)
                    bytes[i] = m.PeekBlock(b, (ushort)(first + i));
                return MemorySearch.AsText(bytes, bit7);
            }).ToList());
            if (texts == null)
                return;
            // from the bytes found before (in the memory shown), or from the byte framed / the first line shown
            int cursor = _found is { } f && f.Block == _block ? f.Address : (_memory.Highlight ?? _start) - (backward ? 0 : 1);
            int from = cursor - Range(_block).First;
            (int Area, int Index, int Length)? hit = null;
            bool wrapped = false;
            if (!backward)
            {
                for (int k = 0; k < blocks.Count && hit == null; k++)
                    if (MemorySearch.First(texts[k], regex, k == 0 ? from + 1 : 0) is (int i, int n))
                        hit = (k, i, n);
                if (hit == null && MemorySearch.First(texts[0], regex, 0) is (int i0, int n0) && i0 <= from)
                    (hit, wrapped) = ((0, i0, n0), true);
            }
            else
            {
                if (MemorySearch.Last(texts[0], regex, from) is (int i, int n))
                    hit = (0, i, n);
                for (int k = blocks.Count - 1; k >= 1 && hit == null; k--)
                    if (MemorySearch.Last(texts[k], regex, texts[k].Length) is (int ik, int nk))
                        hit = (k, ik, nk);
                if (hit == null && MemorySearch.Last(texts[0], regex, texts[0].Length) is (int il, int nl) && il >= from)
                    (hit, wrapped) = ((0, il, nl), true);
            }
            if (hit is not (int area, int index, int length))
            {
                _status.Text = Lang.T("Memory.SearchNotFound");
                ForgetFound();
                return;
            }
            int block = blocks[area];
            ushort address = (ushort)(Range(block).First + index);
            if (block != _block)
                SetBlock(block);
            _found = (block, address, length);
            _memory.StopEditing();
            _memory.Found = (address, length);
            _memory.Highlight = address;
            // the bytes found on the second line when they are not in view
            int shown = _memory.ByteCount;
            if ((ushort)(address - _start) >= shown || (ushort)(address + length - 1 - _start) >= shown)
                _start = Align((ushort)Math.Max(0, address - _memory.BytesPerLine));
            _memAddress.Text = $"&{address:X4}";
            string where = block == 0 ? "" : " (" + (block < 0 ? RomName(block) : Lang.F("Debugger.RAMFromKB", block * 64, block * 64 + 64)) + ")";
            _status.Text = Lang.F("Memory.SearchFound", address, length, where) + (wrapped ? Lang.T(backward ? "Disk.SearchStartedAgainFromEnd" : "Disk.SearchStartedAgainFromStart") : "");
            await RefreshAsync();
            ShowInfo(address);
        }
        finally
        {
            _searching = false;
        }
    }

    /// <summary>For the tests: a search (kind, options), the status.</summary>
    public async Task<string> SearchForTest(string text, bool hex, bool regex, bool matchCase, bool bit7, bool roms, bool backward = false)
    {
        _searchBox.Text = text;
        _searchHex.IsChecked = hex;
        _searchText.IsChecked = !hex;
        _searchRegex.IsChecked = regex;
        _searchCase.IsChecked = matchCase;
        _searchBit7.IsChecked = bit7;
        _searchRoms.IsChecked = roms;
        await Search(backward);
        return _status.Text;
    }
}
