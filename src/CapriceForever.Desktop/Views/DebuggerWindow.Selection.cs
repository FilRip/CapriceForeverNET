// Z80 debugger: the selection of the disassembly kept by address, and its scroll bars. The list only holds the lines
// that fit in its height (a window on the 64 KB): the lines chosen and the current line (the cursor) are kept as
// addresses, so scrolling (wheel, scroll bar) does not move them; a Shift + click selects from the first line
// chosen, even out of view, and Ctrl+C copies all the lines chosen, even those out of view. The vertical bar goes
// through the 64 KB; the horizontal one shows the end of the long lines.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const int ExtendDelayMs = 500;        // a change of the selection this soon after Shift / Ctrl: added to the lines out of view

    readonly HashSet<ushort> _selected = [];          // the lines chosen (addresses), in view or not
    ushort? _cursor;                                  // the current line (where F4, F9, Enter... act)
    ushort? _anchor;                                  // the start of a Shift + click
    bool _restoring;                                  // the list is being filled: its changes are not the user's
    long _extendUntil;                                // Environment.TickCount64: the selection is extended until then
    bool _scrollUpdating;
    readonly ScrollBar _dasmScroll = new()
    {
        Orientation = Orientation.Vertical, Minimum = 0, Maximum = 0xFF00, SmallChange = 1, LargeChange = 0x100,
        ViewportSize = 0x100, AllowAutoHide = false,
    };

    /// <summary>The list and its scroll bars (in the place of the list).</summary>
    Control BuildDasmView()
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(_dasm, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(_dasm, ScrollBarVisibility.Disabled);
        ScrollViewer.SetAllowAutoHide(_dasm, false);
        ToolTip.SetTip(_dasmScroll, Lang.T("Debugger.DasmScrollTip"));
        _dasmScroll.Scroll += async (_, e) => await OnDasmScroll(e);
        _dasm.SelectionChanged += (_, _) =>
        {
            if (!_restoring)
                SyncSelection();
        };
        // Shift / Ctrl + click, Shift + arrows: the lines chosen out of view stay chosen
        _dasm.AddHandler(PointerPressedEvent, async (_, e) => await OnDasmPointer(e), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _dasm.AddHandler(KeyDownEvent, (_, e) =>
        {
            if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
                _extendUntil = Environment.TickCount64 + ExtendDelayMs;
            else if (e.Key is not (Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl))
                _extendUntil = 0;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid list = new() { Children = { _dasm, _dasmOverlay } };
        Grid.SetColumn(_dasmScroll, 1);
        grid.Children.Add(list);
        grid.Children.Add(_dasmScroll);
        return grid;
    }

    async Task OnDasmPointer(PointerPressedEventArgs e)
    {
        PointerPointProperties p = e.GetCurrentPoint(_dasm).Properties;
        if (!p.IsLeftButtonPressed)
            return;
        bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        bool ctrl = (e.KeyModifiers & KeyModifiers.Control) != 0;
        _extendUntil = shift || ctrl ? Environment.TickCount64 + ExtendDelayMs : 0;
        if (!shift || _anchor is not ushort anchor)
            return;
        ListBoxItem item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        int index = item == null ? -1 : _dasm.IndexFromContainer(item);
        if (index < 0 || index >= _lines.Count)
            return;
        // Shift + click: from the first line chosen (even out of view) to this one
        e.Handled = true;
        ushort clicked = _lines[index].Address;
        List<ushort> range = await LinesBetween(Math.Min(anchor, clicked), Math.Max(anchor, clicked));
        if (!ctrl)
            _selected.Clear();
        _selected.UnionWith(range);
        _selected.Add(clicked);
        _cursor = clicked;
        RestoreSelection();
        FocusDasmLine();
    }

    /// <summary>The list changed by the user (click, keys): the lines chosen in view, plus those out of view when extended.</summary>
    void SyncSelection()
    {
        bool extend = Environment.TickCount64 < _extendUntil;
        if (extend)
            foreach (CpcMachine.DasmLine l in _lines)
                _selected.Remove(l.Address);
        else
            _selected.Clear();
        foreach (int i in _dasm.Selection.SelectedIndexes)
            if (i >= 0 && i < _lines.Count)
                _selected.Add(_lines[i].Address);
        int cursor = _dasm.SelectedIndex;
        _cursor = cursor >= 0 && cursor < _lines.Count ? _lines[cursor].Address : null;
        // the start of a Shift + click: the anchor of the list (the line clicked, Ctrl + click included)
        int anchor = _dasm.Selection.AnchorIndex;
        if (anchor >= 0 && anchor < _lines.Count)
            _anchor = _lines[anchor].Address;
        else if (!extend)
            _anchor = _cursor;
    }

    /// <summary>The list just filled: its lines chosen and its current line from the addresses kept.</summary>
    void RestoreSelection()
    {
        _restoring = true;
        try
        {
            _dasm.Selection.BeginBatchUpdate();
            _dasm.Selection.Clear();
            // the current line first: it is the SelectedIndex of the list
            int cursor = _cursor is ushort c ? _lines.FindIndex(l => l.Address == c) : -1;
            if (cursor >= 0)
                _dasm.Selection.Select(cursor);
            for (int i = 0; i < _lines.Count; i++)
                if (i != cursor && _selected.Contains(_lines[i].Address))
                    _dasm.Selection.Select(i);
            int anchor = _anchor is ushort a ? _lines.FindIndex(l => l.Address == a) : -1;
            if (anchor >= 0)
                _dasm.Selection.AnchorIndex = anchor;
            _dasm.Selection.EndBatchUpdate();
        }
        finally
        {
            _restoring = false;
        }
    }

    /// <summary>The list shows the PC (step, breakpoint): it is the only line chosen.</summary>
    void SelectOnly(ushort address)
    {
        _selected.Clear();
        _selected.Add(address);
        _cursor = _anchor = address;
    }

    /// <summary>The vertical bar: its thumb at the first line shown, its size the bytes shown.</summary>
    void UpdateDasmScroll()
    {
        if (_lines.Count == 0)
            return;
        CpcMachine.DasmLine last = _lines[^1];
        int shown = Math.Clamp(last.Address + last.Length - _lines[0].Address, 1, 0x4000);
        _scrollUpdating = true;
        _dasmScroll.ViewportSize = shown;
        _dasmScroll.LargeChange = shown;
        _dasmScroll.Maximum = 0x10000 - shown;
        _dasmScroll.Value = Math.Min(_dasmStart, _dasmScroll.Maximum);
        _scrollUpdating = false;
    }

    async Task OnDasmScroll(ScrollEventArgs e)
    {
        if (_scrollUpdating)
            return;
        _followPc.IsChecked = false;
        switch (e.ScrollEventType)
        {
            case ScrollEventType.SmallDecrement:
                await ScrollDasm(-1);
                break;
            case ScrollEventType.SmallIncrement:
                await ScrollDasm(1);
                break;
            case ScrollEventType.LargeDecrement:
                await ScrollDasm(-Math.Max(1, _lines.Count - 1));
                break;
            case ScrollEventType.LargeIncrement:
                await ScrollDasm(Math.Max(1, _lines.Count - 1));
                break;
            default:
                // the thumb: the address under it (the Z80 code finds its instructions again after a few bytes)
                _dasmStart = (ushort)Math.Clamp((int)_dasmScroll.Value, 0, 0xFFFF);
                _dasmAddress.Text = $"&{_dasmStart:X4}";
                await RefreshAsync();
                break;
        }
    }

    /// <summary>The disassembly of the block shown from an address to another (included), as the list shows it.</summary>
    Task<(List<CpcMachine.DasmLine> Lines, List<AnnotatedLine> Annotated, DebugSymbols Symbols)> LinesFromTo(ushort from, ushort to)
    {
        int block = _block;
        bool automatic = AutoComments;
        AssistantOptions assistant = Assistant;
        Func<ushort, DataDirective?> data = _notes.DataDirectives(block);
        Dictionary<ushort, string> labels = _notes.Labels(block);
        Dictionary<ushort, string> comments = _notes.FirstCommentLines(block);
        bool french = Lang.Code == "fr";
        return _runner.InvokeAsync(m =>
        {
            DasmOptions options = new() { Automatic = automatic, Data = data, Pc = m.GetZ80State().PC, Assistant = assistant, Executed = ExecutedOf(m, block, assistant) };
            List<CpcMachine.DasmLine> lines = [];
            int a = from;
            while (a <= to && lines.Count < 0x10000)
            {
                List<CpcMachine.DasmLine> part = DisassemblyAssistant.Disassemble(x => m.DisassembleLine(x, block), x => m.PeekBlock(block, x), (ushort)a, 64, options);
                foreach (CpcMachine.DasmLine l in part)
                {
                    if (a > to)
                        break;
                    lines.Add(l);
                    a += Math.Max(1, l.Length);
                }
            }
            DebugSymbols symbols = DebugSymbols.Of(m, labels, comments, french, assistant);
            List<AnnotatedLine> annotated = DisassemblyAssistant.Annotate(lines, x => m.PeekBlock(block, x), symbols, null, automatic);
            return (lines, annotated, symbols);
        });
    }

    async Task<List<ushort>> LinesBetween(ushort from, ushort to)
    {
        (List<CpcMachine.DasmLine> lines, _, _) = await LinesFromTo(from, to);
        return lines == null ? [] : [.. lines.Select(l => l.Address)];
    }

    /// <summary>The text of the lines chosen, as shown (those out of view disassembled again).</summary>
    async Task<List<string>> SelectedTexts()
    {
        if (_selected.Count == 0)
            return [];
        List<string> items = _dasm.ItemsSource as List<string> ?? [];
        if (_selected.All(a => _lines.Any(l => l.Address == a)))
            return [.. _lines.Select((l, i) => (l, i)).Where(p => _selected.Contains(p.l.Address) && p.i < items.Count).Select(p => items[p.i])];
        (List<CpcMachine.DasmLine> lines, List<AnnotatedLine> annotated, DebugSymbols symbols) = await LinesFromTo(_selected.Min(), _selected.Max());
        if (lines == null)
            return [];
        List<string> texts = [];
        for (int i = 0; i < lines.Count; i++)
            if (_selected.Contains(lines[i].Address))
                texts.Add(LineText(lines[i], annotated[i], symbols, _block, false, false, AutoComments));
        return texts;
    }

    /// <summary>For the tests: the addresses of the lines chosen, the current line.</summary>
    public List<ushort> SelectedAddressesForTest => [.. _selected.OrderBy(a => a)];
    public ushort? CursorForTest => _cursor;

    /// <summary>For the tests: a click on a line of the list (Shift: from the first line chosen).</summary>
    public async Task ClickLineForTest(int index, bool shift)
    {
        if (shift && _anchor is ushort anchor)
        {
            ushort clicked = _lines[index].Address;
            _selected.Clear();
            _selected.UnionWith(await LinesBetween(Math.Min(anchor, clicked), Math.Max(anchor, clicked)));
            _cursor = clicked;
            RestoreSelection();
            return;
        }
        _extendUntil = 0;
        _dasm.Selection.Clear();
        _dasm.SelectedIndex = index;
    }

    /// <summary>For the tests: the wheel (lines, positive: down).</summary>
    public Task WheelForTest(int lines)
    {
        _followPc.IsChecked = false;
        return ScrollDasm(lines);
    }

    public Task<string> CopyAllSelectedForTest() => CopySelectedLines();

    /// <summary>For the tests: the disassembly at an address typed (as "Aller").</summary>
    public Task GoToForTest(string address)
    {
        _dasmAddress.Text = address;
        return GoTo();
    }
}
