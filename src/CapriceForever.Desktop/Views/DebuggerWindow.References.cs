// Z80 debugger: the cross references ("find all references"). X on a line of the disassembly: the instructions that
// use its address; Shift+X: those that use the address of its operand (CALL target, variable...); X in the tab of
// the labels: those that use the label. Each search opens a tab next to "Breakpoints" and "Labels" (the red cross
// closes it); double-click or Enter on a reference: the disassembly goes there.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const int FixedTabs = 6;              // breakpoints, labels, watches, traces, call stack, coverage: never closed
    const int RoutineMax = 0x400;         // a reference is "in" a label up to 1 KB after it

    /// <summary>X / Shift+X in the disassembly: the references of the line or of its operand.</summary>
    async Task<bool> OnReferencesKey(KeyEventArgs e)
    {
        if (e.Key != Key.X || (e.KeyModifiers != KeyModifiers.None && e.KeyModifiers != KeyModifiers.Shift))
            return false;
        int index = _dasm.SelectedIndex;
        if (index < 0 || index >= _lines.Count)
            return false;
        e.Handled = true;
        CpcMachine.DasmLine line = _lines[index];
        if (e.KeyModifiers == KeyModifiers.None)
        {
            await FindReferences(_block, line.Address);
            return true;
        }
        if (CrossReferences.OperandAddress(line.Text) is ushort operand)
            await FindReferences(_block, operand);
        else
            _status.Text = Lang.T("Debugger.RefsNoOperand");
        return true;
    }

    /// <summary>Searches the references of an address in a block and shows them in their tab (the same tab again for the same address).</summary>
    async Task FindReferences(int block, ushort target)
    {
        if (block != 0 && !_runner.Paused)
        {
            _status.Text = Lang.T("Debugger.PauseMachineF5SeeAnotherPartRAM");
            return;
        }
        Dictionary<ushort, string> labels = _notes.Labels(block);
        Dictionary<ushort, string> firstLines = _notes.FirstCommentLines(block);
        Func<ushort, DataDirective?> data = _notes.DataDirectives(block);
        bool automatic = AutoComments;
        AssistantOptions assistant = Assistant;
        bool french = Lang.Code == "fr";
        _status.Text = Lang.F("Debugger.RefsSearching", target);
        (List<CrossReference> refs, string name) = await _runner.InvokeAsync(m =>
        {
            DebugSymbols symbols = DebugSymbols.Of(m, labels, firstLines, french);
            DasmOptions options = new() { Automatic = automatic, Data = data, Assistant = assistant, Executed = ExecutedOf(m, block, assistant) };
            return (CrossReferences.Find(a => m.DisassembleLine(a, block), a => m.PeekBlock(block, a), target, options), symbols.NameAt(target));
        });
        ShowReferences(block, target, name, refs, labels);
        _status.Text = Lang.F("Debugger.RefsFound", refs.Count, RefTitle(target, name));
    }

    static string RefTitle(ushort target, string name) => name == null ? $"&{target:X4}" : $"{name} (&{target:X4})";

    /// <summary>The tab of the references of an address (replaced when it is already open).</summary>
    void ShowReferences(int block, ushort target, string name, List<CrossReference> refs, Dictionary<ushort, string> labels)
    {
        string where = block == 0 ? "" : block > 0 ? $" [{block * 64}-{block * 64 + 64}]" : $" [{RomName(block)}]";
        string key = $"{block}:{target}";
        List<ushort> addresses = [.. refs.Select(r => r.Address)];
        string hex = $"#{target:X4}";
        ListBox list = new()
        {
            FontFamily = Mono, FontSize = 12, MinHeight = 80,
            ItemsSource = refs.Count == 0 ? [Lang.T("Debugger.RefsNone")] : refs.Select(r =>
            {
                string text = name == null ? r.Text.Trim() : r.Text.Trim().Replace(hex, name, StringComparison.OrdinalIgnoreCase);
                string inside = Routine(labels, r.Address);
                return $"&{r.Address:X4}  {text,-22} {Lang.T("Debugger.Ref" + char.ToUpperInvariant(r.Kind[0]) + r.Kind[1..]),-10}"
                       + (inside == null ? "" : " " + Lang.F("Debugger.RefIn", inside));
            }).ToList(),
        };
        list.DoubleTapped += async (_, _) => await GoToReference(block, addresses, list.SelectedIndex);
        list.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await GoToReference(block, addresses, list.SelectedIndex);
            }
        };
        Button refresh = new() { Content = Lang.T("Debugger.RefsRefresh"), Padding = new Thickness(6, 1) };
        refresh.Click += async (_, _) => await FindReferences(block, target);
        TextBlock title = new()
        {
            Text = Lang.F("Debugger.RefsTitle", RefTitle(target, name) + where, refs.Count), FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        DockPanel top = new() { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(refresh, Avalonia.Controls.Dock.Right);
        top.Children.Add(refresh);
        top.Children.Add(title);
        // the help in a tooltip: a long text would widen the right side of the window
        ToolTip.SetTip(list, Lang.T("Debugger.RefsHelp"));
        DockPanel panel = new() { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(list);

        TabItem tab = _tabs.Items.OfType<TabItem>().FirstOrDefault(t => Equals(t.Tag, key));
        if (tab == null)
        {
            tab = new() { Tag = key, FontSize = 14, Header = TabHeader(name ?? $"&{target:X4}", key) };
            _tabs.Items.Add(tab);
        }
        ToolTip.SetTip(tab, RefTitle(target, name) + where);
        tab.Content = panel;
        _tabs.SelectedItem = tab;
    }

    /// <summary>The title of a tab of references, with its red cross.</summary>
    Control TabHeader(string text, string key)
    {
        Button close = new()
        {
            Content = "✕", Foreground = Brushes.Red, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(3, 0), Margin = new Thickness(6, 0, 0, 0), FontSize = 12, FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(close, Lang.T("Debugger.RefsClose"));
        close.Click += (_, e) =>
        {
            e.Handled = true;
            CloseReferences(key);
        };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }, close },
        };
    }

    void CloseReferences(string key)
    {
        TabItem tab = _tabs.Items.OfType<TabItem>().FirstOrDefault(t => Equals(t.Tag, key));
        if (tab == null)
            return;
        int index = _tabs.Items.IndexOf(tab);
        bool selected = _tabs.SelectedItem == tab;
        _tabs.Items.Remove(tab);
        if (selected)
            _tabs.SelectedIndex = Math.Max(0, index - 1);
    }

    /// <summary>The label of the user before an address (the routine that holds it, up to 1 KB), with the distance; null: none.</summary>
    static string Routine(Dictionary<ushort, string> labels, ushort address)
    {
        ushort best = 0;
        string name = null;
        foreach (KeyValuePair<ushort, string> p in labels)
            if (p.Key <= address && address - p.Key < RoutineMax && (name == null || p.Key > best))
            {
                best = p.Key;
                name = p.Value;
            }
        if (name == null)
            return null;
        return address == best ? name : $"{name}+&{address - best:X}";
    }

    async Task GoToReference(int block, List<ushort> addresses, int index)
    {
        if (index >= 0 && index < addresses.Count)
            await GoTo(block, addresses[index], $"&{addresses[index]:X4}");
    }

    /// <summary>For the tests: the references of an address, opened in their tab; the titles of the tabs.</summary>
    public Task FindReferencesForTest(ushort target) => FindReferences(_block, target);

    public List<string> TabTitlesForTest => [.. _tabs.Items.OfType<TabItem>().Select(t =>
        t.Header as string ?? ((t.Header as StackPanel)?.Children[0] as TextBlock)?.Text)];

    public List<string> ReferencesForTest => (_tabs.SelectedItem as TabItem)?.Content is DockPanel p
        ? [.. (p.Children.OfType<ListBox>().First().ItemsSource as IEnumerable<string>) ?? []] : [];

    public void CloseTabForTest(int index)
    {
        if (index >= FixedTabs && index < _tabs.Items.Count && _tabs.Items[index] is TabItem { Tag: string key })
            CloseReferences(key);
    }
}
