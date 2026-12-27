// CapriceForever.Core - The breakpoints of the debugger that decide when they stop: on a port (OUT, IN: hooks in
// z80_OUT_handler / z80_IN_handler, put by tools/patches.py, and a stop of the engine after the instruction through
// IsBreakpointDetected), with a condition (Debug/BreakpointCondition.cs) and from a given pass. At each stop of the
// engine the breakpoints reached are looked at: none whose condition is true and whose pass is reached, the engine
// goes on. To be called on the emulation thread.
using System;
using System.Collections.Generic;
using System.Linq;
using CapriceForever.Core.Debug;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>A breakpoint on a port exists: the hooks of the ports are called.</summary>
    internal static bool PortBreakpointsActive;

    /// <summary>A port of a breakpoint was reached by the instruction: the engine stops before the next one.</summary>
    internal static bool PortBreakpointHit;

    (BreakpointKind Kind, ushort Port, byte Value, ushort Pc)? _portHit;
    readonly Dictionary<DebugBreakpoint, int> _hits = [];
    readonly Dictionary<string, BreakpointCondition> _conditions = [];
    readonly Dictionary<string, TraceMessage> _traceMessages = [];
    readonly List<string> _traces = [];
    const int MaxTraces = 20000;             // the lines kept until the debugger takes them (the oldest go)

    /// <summary>The names a condition can use (labels of the user, entries of the firmware): set by the debugger.</summary>
    public Func<string, int?> ConditionNames { get; set; }

    /// <summary>What made the last stop ("Port &amp;7F00 OUT &amp;8D, instruction at &amp;1234"); null: an address reached.</summary>
    public string LastStop { get; private set; }

    /// <summary>The passes of a breakpoint with its condition true (since it was added, or since ResetHits).</summary>
    public int HitCount(DebugBreakpoint bp) => _hits.TryGetValue(bp, out int n) ? n : 0;

    public void ResetHits() => _hits.Clear();

    /// <summary>The conditions are read again (the names they use may have changed).</summary>
    public void ForgetConditions()
    {
        _conditions.Clear();
        _traceMessages.Clear();
    }

    /// <summary>The lines written by the breakpoints that trace since the last call (the debugger shows them).</summary>
    public List<string> TakeTraces()
    {
        List<string> lines = [.. _traces];
        _traces.Clear();
        return lines;
    }

    void ForgetPortHit()
    {
        _portHit = null;
        PortBreakpointHit = false;
    }

    void ForgetUnusedHits()
    {
        foreach (DebugBreakpoint bp in _hits.Keys.Where(b => !_breakpoints.Contains(b)).ToList())
            _hits.Remove(bp);
    }

    /// <summary>A port reached by the Z80 (hooks of the engine): noted when a breakpoint is on it (and the colours
    /// given to the Gate Array, for the palettes of the lines).</summary>
    internal static void OnPortBreakpoint(ushort port, byte value, bool isOut)
    {
        CpcMachine m = _running;
        if (m == null)
            return;
        if (PaletteLinesActive && isOut && !m._rwRendering)
            m.NotePaletteChange(port, value);
        if (!PortBreakpointsActive || m._portHit != null || m._rwRendering)
            return;
        BreakpointKind kind = isOut ? BreakpointKind.PortOut : BreakpointKind.PortIn;
        foreach (DebugBreakpoint bp in m._breakpoints)
        {
            if (bp.Kind == kind && bp.MatchesPort(port))
            {
                m._portHit = (kind, port, value, m.NativeCPC->Z80->Regs.PrevPC.UShort.l);
                PortBreakpointHit = true;
                return;
            }
        }
    }

    /// <summary>
    /// The engine stopped (or a step was made): true when a breakpoint reached asks for the stop (its condition true,
    /// its pass reached). <paramref name="memory"/>: the reads and writes of the last instruction are looked at too.
    /// </summary>
    bool ShouldStop(bool memory)
    {
        tNativeCPC* cpc = NativeCPC;
        ushort pc = cpc->Z80->Regs.PC.UShort.l;
        (BreakpointKind Kind, ushort Port, byte Value, ushort Pc)? port = _portHit;
        ForgetPortHit();
        if (_tempBreakpoint == pc)
        {
            LastStop = null;
            return true;
        }
        bool stop = false;
        Z80State? regs = null;
        foreach (DebugBreakpoint bp in _breakpoints)
        {
            int portNumber = 0, value = 0;
            switch (bp.Kind)
            {
                case BreakpointKind.Execute:
                    if (bp.Address != pc || !AppliesNow(bp))
                        continue;
                    break;
                case BreakpointKind.Read:
                    if (!memory || cpc->memread_addr != bp.Address)
                        continue;
                    value = PeekZ80(bp.Address);
                    break;
                case BreakpointKind.Write:
                    if (!memory || cpc->memwrite_addr != bp.Address)
                        continue;
                    value = PeekZ80(bp.Address);
                    break;
                default:
                    if (port is not { } p || p.Kind != bp.Kind || !bp.MatchesPort(p.Port))
                        continue;
                    portNumber = p.Port;
                    value = p.Value;
                    break;
            }
            ConditionContext context = null;
            if (!string.IsNullOrWhiteSpace(bp.Condition) && Condition(bp.Condition) is BreakpointCondition condition)
            {
                regs ??= GetZ80State();
                context = new() { Regs = regs.Value, Peek = PeekZ80, Port = portNumber, Value = value };
                if (!condition.IsTrue(context))
                    continue;
            }
            int passes = _hits[bp] = HitCount(bp) + 1;
            if (passes < bp.HitTarget)
                continue;
            if (bp.Trace)
            {
                // a trace: a line, the machine goes on
                regs ??= GetZ80State();
                context ??= new() { Regs = regs.Value, Peek = PeekZ80, Port = portNumber, Value = value };
                AddTrace(bp, context, port?.Pc ?? pc);
                continue;
            }
            if (stop)
                continue;
            stop = true;
            LastStop = bp.IsPort && port is { } hit
                ? Lang.F(hit.Kind == BreakpointKind.PortOut ? "Debug.StopPortOut" : "Debug.StopPortIn", hit.Port, hit.Value, hit.Pc)
                : bp.Description;
        }
        return stop;
    }

    /// <summary>A line of the traces: the time (cycles since the reset), the address of the instruction, the message.</summary>
    void AddTrace(DebugBreakpoint bp, ConditionContext context, ushort pc)
    {
        string key = bp.TraceMessage ?? "";
        if (!_traceMessages.TryGetValue(key, out TraceMessage message))
            _traceMessages[key] = message = TraceMessage.Parse(key, ConditionNames, out _);
        string text = message?.Format(context) ?? key;
        if (_traces.Count >= MaxTraces)
            _traces.RemoveRange(0, MaxTraces / 10);
        _traces.Add($"{NativeCPC->timer_from_reset,12}  &{pc:X4}  {text}");
    }

    /// <summary>The condition read once (null: it cannot be read, the breakpoint stops as if it had none).</summary>
    BreakpointCondition Condition(string text)
    {
        if (!_conditions.TryGetValue(text, out BreakpointCondition c))
            _conditions[text] = c = BreakpointCondition.Parse(text, ConditionNames, out _);
        return c;
    }
}
