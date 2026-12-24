// Z80 debugger: the breakpoints that decide when they stop. A breakpoint on a port (OUT, IN: "&7F" stops on all the
// ports &7Fxx, as the CPC decodes them; "&7F00" on that port only), a condition (CapriceForever.Core.Debug.
// BreakpointCondition: A = &41, PEEK(HL) <> 0, VAL >= &40 AND VAL < &60...) and the pass from which it stops. The
// fields under the list give them to the breakpoint added, or to those chosen (Modifier).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    readonly TextBox _bpCondition = new() { MinWidth = 220, Watermark = "A = &41 AND PEEK(HL) <> 0" };
    readonly TextBox _bpPass = new() { Width = 50, Watermark = "1" };
    readonly CheckBox _bpTrace = new() { Content = Lang.T("Debugger.BpTrace") };
    readonly TextBox _bpTraceMessage = new() { MinWidth = 220, Watermark = "A={A} HL={HL} vies={[vies]:d} (HL)={[[HL]]}" };
    bool _fillingBpFields;                   // the fields take the values of the breakpoint chosen (not a change)

    /// <summary>The line under the kind and the address: condition, pass, "Modifier" (the breakpoints chosen).</summary>
    Control BuildBreakpointConditionRow()
    {
        ToolTip.SetTip(_bpCondition, Lang.T("Debugger.BpConditionTip"));
        ToolTip.SetTip(_bpPass, Lang.T("Debugger.BpPassTip"));
        Button modify = new() { Content = Lang.T("Debugger.BpModify") };
        ToolTip.SetTip(modify, Lang.T("Debugger.BpModifyTip"));
        modify.Click += async (_, _) => await ModifySelectedBreakpoints();
        // one breakpoint chosen: its condition and its pass in the fields
        _bpList.SelectionChanged += (_, _) =>
        {
            List<int> chosen = [.. _bpList.Selection.SelectedIndexes.Where(i => i >= 0 && i < _breakpoints.Count)];
            if (chosen.Count != 1)
                return;
            DebugBreakpoint bp = _breakpoints[chosen[0]];
            _fillingBpFields = true;
            _bpCondition.Text = bp.Condition ?? "";
            _bpPass.Text = bp.HitTarget > 1 ? bp.HitTarget.ToString() : "";
            _bpTrace.IsChecked = bp.Trace;
            _bpTraceMessage.Text = bp.TraceMessage ?? "";
            _fillingBpFields = false;
        };
        ToolTip.SetTip(_bpTrace, Lang.T("Debugger.BpTraceTip"));
        ToolTip.SetTip(_bpTraceMessage, Lang.T("Debugger.BpTraceMessageTip"));
        _bpTraceMessage.IsEnabled = false;
        // the trace given at once to the breakpoints chosen: the case, the message (Enter, or the field left)
        _bpTrace.IsCheckedChanged += async (_, _) =>
        {
            _bpTraceMessage.IsEnabled = _bpTrace.IsChecked == true;
            await ApplyTraceToSelected();
        };
        _bpTraceMessage.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                e.Handled = true;
                await ApplyTraceToSelected();
            }
        };
        _bpTraceMessage.LostFocus += async (_, _) => await ApplyTraceToSelected();
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), Margin = new Thickness(0, 0, 0, 4) };
        void Add(Control c, int column)
        {
            c.VerticalAlignment = VerticalAlignment.Center;
            c.Margin = new Thickness(column == 0 ? 0 : 6, 0, 0, 0);
            Grid.SetColumn(c, column);
            grid.Children.Add(c);
        }
        Add(new TextBlock { Text = Lang.T("Debugger.BpCondition") }, 0);
        Add(_bpCondition, 1);
        Add(new TextBlock { Text = Lang.T("Debugger.BpPass") }, 2);
        Add(_bpPass, 3);
        Add(modify, 4);
        // the trace: instead of stopping, a line in the tab Traces
        Grid trace = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 0, 0, 4) };
        _bpTrace.VerticalAlignment = VerticalAlignment.Center;
        _bpTraceMessage.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_bpTraceMessage, 1);
        trace.Children.Add(_bpTrace);
        trace.Children.Add(_bpTraceMessage);
        return new StackPanel { Children = { grid, trace } };
    }

    /// <summary>The condition and the pass typed (false: the status tells what is wrong).</summary>
    bool ReadConditionFields(out string condition, out int pass)
    {
        condition = string.IsNullOrWhiteSpace(_bpCondition.Text) ? null : _bpCondition.Text.Trim();
        pass = 0;
        if (condition != null && BreakpointCondition.Parse(condition, ConditionNames(), out string error) == null)
        {
            _status.Text = Lang.F("Debugger.BpConditionInvalid", error);
            return false;
        }
        string p = _bpPass.Text?.Trim();
        if (!string.IsNullOrEmpty(p) && (!int.TryParse(p, out pass) || pass < 1))
        {
            _status.Text = Lang.T("Debugger.BpPassInvalid");
            return false;
        }
        return true;
    }

    /// <summary>The trace asked and its message (false: the status tells what is wrong in the message).</summary>
    bool ReadTraceFields(out bool trace, out string message)
    {
        trace = _bpTrace.IsChecked == true;
        message = string.IsNullOrWhiteSpace(_bpTraceMessage.Text) ? null : _bpTraceMessage.Text.Trim();
        if (trace && TraceMessage.Parse(message, ConditionNames(), out string error) == null)
        {
            _status.Text = Lang.F("Debugger.BpTraceInvalid", error);
            return false;
        }
        return true;
    }

    /// <summary>The address of a breakpoint on a port: "&amp;7F" all the ports &amp;7Fxx (mask &amp;FF00), "&amp;7F00" that one.</summary>
    static (ushort Port, ushort Mask) PortOf(ushort typed) => typed <= 0xFF ? ((ushort)(typed << 8), (ushort)0xFF00) : (typed, (ushort)0xFFFF);

    /// <summary>"Modifier": the condition and the pass of the fields to the breakpoints chosen (their passes start again).</summary>
    async Task ModifySelectedBreakpoints()
    {
        List<int> chosen = [.. _bpList.Selection.SelectedIndexes.Where(i => i >= 0 && i < _breakpoints.Count)];
        if (chosen.Count == 0)
        {
            _status.Text = Lang.T("Debugger.BpChooseFirst");
            return;
        }
        if (!ReadConditionFields(out string condition, out int pass) || !ReadTraceFields(out bool trace, out string message))
            return;
        foreach (int i in chosen)
            _breakpoints[i] = _breakpoints[i] with { Condition = condition, HitTarget = pass, Trace = trace, TraceMessage = message };
        await PushBreakpoints();
        _status.Text = Lang.F("Debugger.BpModified", chosen.Count);
    }

    /// <summary>
    /// The trace of the fields (case and message) to the breakpoints chosen in the list, without "Modifier" (their
    /// condition and their pass stay). Nothing when none is chosen: the fields are then for the next breakpoint.
    /// </summary>
    async Task ApplyTraceToSelected()
    {
        if (_fillingBpFields)
            return;
        List<int> chosen = [.. _bpList.Selection.SelectedIndexes.Where(i => i >= 0 && i < _breakpoints.Count)];
        if (chosen.Count == 0 || !ReadTraceFields(out bool trace, out string message))
            return;
        if (chosen.All(i => _breakpoints[i].Trace == trace && (!trace || _breakpoints[i].TraceMessage == message)))
            return;
        foreach (int i in chosen)
            _breakpoints[i] = _breakpoints[i] with { Trace = trace, TraceMessage = trace ? message : _breakpoints[i].TraceMessage };
        await PushBreakpoints();
        RestoreBreakpointSelection(chosen);
        _status.Text = Lang.F("Debugger.BpModified", chosen.Count);
    }

    /// <summary>The breakpoints chosen again after the list was made again (their fields stay as typed).</summary>
    void RestoreBreakpointSelection(List<int> chosen)
    {
        _fillingBpFields = true;
        _bpList.Selection.Clear();
        foreach (int i in chosen)
            _bpList.Selection.Select(i);
        _fillingBpFields = false;
    }

    /// <summary>A breakpoint already there for the same place (kind, address, ROM, port mask): replaced, not doubled.</summary>
    static bool SamePlace(DebugBreakpoint a, DebugBreakpoint b) =>
        a.Kind == b.Kind && a.Address == b.Address && a.LowerRom == b.LowerRom && a.UpperRom == b.UpperRom
        && a.UpperRomIndex == b.UpperRomIndex && a.PortMask == b.PortMask;

    /// <summary>The names a condition can use: labels of the user, entries of the firmware, SCREEN.</summary>
    Func<string, int?> ConditionNames()
    {
        Dictionary<string, int> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (FirmwareCall c in FirmwareCalls.All)
            names[c.Name] = c.Address;
        if (_symbols != null)
            names[DebugSymbols.ScreenLabel] = _symbols.ScreenStart;
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _notes.Items)
            if (p.Value.Label != null && (p.Key.Block == 0 || !names.ContainsKey(p.Value.Label)))
                names[p.Value.Label] = p.Key.Address;
        return n => names.TryGetValue(n, out int v) ? v : null;
    }

    /// <summary>A line of the list: the breakpoint, and its passes when it was reached.</summary>
    static string BreakpointText(DebugBreakpoint bp, int passes) =>
        passes > 0 ? bp.Description + Lang.F("Debugger.BpPasses", passes) : bp.Description;

    /// <summary>The engine stopped on a breakpoint: what made the stop (a port, a condition), for the status.</summary>
    async Task<string> StopReason()
    {
        string stop = await _runner.InvokeAsync(m => m.LastStop);
        return stop ?? Lang.T("Debugger.StoppedBreakpoint");
    }

    /// <summary>For the tests: a breakpoint added as with the fields (kind: 0 execution ... 3 OUT, 4 IN).</summary>
    public async Task<string> AddBreakpointForTest(int kind, string address, string condition, string pass, string trace = null)
    {
        _bpTrace.IsChecked = trace != null;
        _bpTraceMessage.Text = trace ?? "";
        _bpKind.SelectedIndex = kind;
        _bpAddress.Text = address;
        _bpCondition.Text = condition;
        _bpPass.Text = pass;
        await AddBreakpoint();
        return _status.Text;
    }

    /// <summary>For the tests: the breakpoint at this index chosen, the case Trace and the message typed (the field left).</summary>
    public async Task<IReadOnlyList<string>> TraceSelectedForTest(int index, bool trace, string message)
    {
        _bpList.Selection.Clear();
        _bpList.Selection.Select(index);
        _bpTraceMessage.Text = message;
        _bpTrace.IsChecked = trace;
        await Task.Delay(300);
        await ApplyTraceToSelected();
        return BreakpointsForTest;
    }

    public Task ClearBreakpointsForTest()
    {
        _breakpoints.Clear();
        return PushBreakpoints();
    }

    public IReadOnlyList<string> BreakpointsForTest => _bpList.ItemsSource as IReadOnlyList<string> ?? [];

    /// <summary>For the tests: runs (F5) until a breakpoint (or the delay); the status (reason of the stop).</summary>
    public async Task<string> RunUntilBreakpointForTest(int milliseconds)
    {
        _status.Text = "";
        if (_runner.Paused)
            await RunCommand(Avalonia.Input.Key.F5);
        DateTime end = DateTime.Now.AddMilliseconds(milliseconds);
        while (!_runner.Paused && DateTime.Now < end)
            await Task.Delay(20);
        await Task.Delay(300);
        return _status.Text;
    }
}
