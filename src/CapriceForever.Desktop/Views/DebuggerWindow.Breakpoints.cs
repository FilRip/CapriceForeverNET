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
            _bpCondition.Text = bp.Condition ?? "";
            _bpPass.Text = bp.HitTarget > 1 ? bp.HitTarget.ToString() : "";
        };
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
        return grid;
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
        if (!ReadConditionFields(out string condition, out int pass))
            return;
        foreach (int i in chosen)
            _breakpoints[i] = _breakpoints[i] with { Condition = condition, HitTarget = pass };
        await PushBreakpoints();
        _status.Text = Lang.F("Debugger.BpModified", chosen.Count);
    }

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
    public async Task<string> AddBreakpointForTest(int kind, string address, string condition, string pass)
    {
        _bpKind.SelectedIndex = kind;
        _bpAddress.Text = address;
        _bpCondition.Text = condition;
        _bpPass.Text = pass;
        await AddBreakpoint();
        return _status.Text;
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
