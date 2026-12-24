// Z80 debugger: the tab "Pile d'appels". The calls found in the stack of the Z80 (CapriceForever.Core.Debug.CallStack:
// the words after a CALL or a RST of the firmware), one line by call, from the routine running now (PC) to the first
// call: where the call was made, the routine called, the routine that made it, where its return address is in the
// stack. A double click: the disassembly goes to the line (the call, or the PC for the first line).
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Debug;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    readonly ListBox _callList = new() { FontFamily = Mono, FontSize = 12, MinHeight = 80 };
    readonly List<ushort> _callAddresses = [];
    List<string> _callLines = [];

    /// <summary>The tab: the help, the calls.</summary>
    Control BuildCallStackTab()
    {
        _callList.DoubleTapped += async (_, _) => await GoToCall(_callList.SelectedIndex);
        _callList.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await GoToCall(_callList.SelectedIndex);
            }
        };
        TextBlock help = new() { Text = Lang.F("Debugger.CallStackHelp", CallStack.MaxWords), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        DockPanel panel = new() { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(help, Avalonia.Controls.Dock.Top);
        panel.Children.Add(help);
        panel.Children.Add(_callList);
        return panel;
    }

    /// <summary>The calls found in the stack now (after each refresh).</summary>
    async Task RefreshCallStack()
    {
        (ushort pc, ushort sp, List<CallFrame> frames) = await _runner.InvokeAsync(m =>
        {
            Core.Host.Z80State regs = m.GetZ80State();
            return (regs.PC, regs.SP, CallStack.Analyze(m.PeekZ80, regs.SP));
        });
        if (frames == null)
            return;
        DebugSymbols symbols = _symbols;
        string Name(ushort a) => symbols?.NameAt(a) ?? $"&{a:X4}";
        List<string> lines = [];
        _callAddresses.Clear();
        // the routine running now: the one of the last call
        string here = frames.Count > 0 ? Lang.F("Debugger.CallStackIn", Name(frames[0].Target)) : "";
        lines.Add($"▶ &{pc:X4}  {Lang.T("Debugger.CallStackPc"),-31} {here}");
        _callAddresses.Add(pc);
        for (int i = 0; i < frames.Count; i++)
        {
            CallFrame f = frames[i];
            string caller = i + 1 < frames.Count ? Lang.F("Debugger.CallStackIn", Name(frames[i + 1].Target)) : "";
            string called = "→ " + Name(f.Target);
            lines.Add($"  &{f.CallSite:X4}  {f.Instruction,-14} {called,-16} {caller,-16} {Lang.F("Debugger.CallStackSlot", f.StackAddress, f.StackAddress - sp)}");
            _callAddresses.Add(f.CallSite);
        }
        if (frames.Count == 0)
            lines.Add("  " + Lang.T("Debugger.CallStackEmpty"));
        if (System.Linq.Enumerable.SequenceEqual(lines, _callLines))
            return;
        int selected = _callList.SelectedIndex;
        _callLines = lines;
        _callList.ItemsSource = lines;
        if (selected >= 0 && selected < lines.Count)
            _callList.SelectedIndex = selected;
    }

    /// <summary>The disassembly at the line of a call (the PC for the first line).</summary>
    async Task GoToCall(int index)
    {
        if (index < 0 || index >= _callAddresses.Count)
            return;
        ushort address = _callAddresses[index];
        await GoTo(0, address, Lang.F("Debugger.CallStackShown", address));
    }

    public List<string> CallStackForTest => [.. _callLines];

    public async Task<ushort> GoToCallForTest(int index)
    {
        await GoToCall(index);
        return DasmStateForTest.SelectedAddress;
    }
}
