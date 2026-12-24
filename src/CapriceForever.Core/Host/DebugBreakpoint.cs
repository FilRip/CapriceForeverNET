namespace CapriceForever.Core.Host;

/// <summary>
/// Breakpoint of the debugger. For the ROM areas it is tied to the ROM mapped when it was created. A breakpoint on a
/// port (OUT, IN) stops after the instruction that reaches it: <see cref="PortMask"/> &amp;FF00 compares only the high
/// byte of the port (&amp;7Fxx: the Gate Array, as the CPC decodes it). <see cref="Condition"/>: an expression
/// (BreakpointCondition) that must be true; <see cref="HitTarget"/>: the stop only from that pass (when the condition is true).
/// <see cref="Trace"/>: instead of stopping, a line is written in the traces (Debug/TraceMessage.cs: <see cref="TraceMessage"/>,
/// with values between braces, A = {A} HL = {HL}...).
/// </summary>
public sealed record DebugBreakpoint(BreakpointKind Kind, ushort Address, bool LowerRom, bool UpperRom, int UpperRomIndex,
    string Condition = null, int HitTarget = 0, ushort PortMask = 0xFFFF, bool Trace = false, string TraceMessage = null)
{
    public bool IsPort => Kind is BreakpointKind.PortOut or BreakpointKind.PortIn;

    /// <summary>The port reached is the one of the breakpoint (its high byte only with the mask &amp;FF00).</summary>
    public bool MatchesPort(ushort port) => (port & PortMask) == (Address & PortMask);

    /// <summary>"&amp;7Fxx" (high byte only) or "&amp;7F00".</summary>
    public string PortText => PortMask == 0xFF00 ? $"&{Address >> 8:X2}xx" : $"&{Address:X4}";

    public string Description => Kind switch
    {
        BreakpointKind.Execute => Lang.F("Debug.Execution", Address),
        BreakpointKind.Read => Lang.F("Debug.Read", Address),
        BreakpointKind.Write => Lang.F("Debug.Write", Address),
        BreakpointKind.PortOut => Lang.F("Debug.PortOut", PortText),
        _ => Lang.F("Debug.PortIn", PortText),
    } + (!IsPort && LowerRom && Address < 0x4000 ? Lang.T("Debug.LowerROM") : !IsPort && UpperRom && Address >= 0xC000 ? $" (ROM {UpperRomIndex})" : "")
      + (string.IsNullOrWhiteSpace(Condition) ? "" : Lang.F("Debug.Condition", Condition.Trim()))
      + (HitTarget > 1 ? Lang.F("Debug.HitTarget", HitTarget) : "")
      + (Trace ? Lang.F("Debug.TraceOnly", string.IsNullOrWhiteSpace(TraceMessage) ? Lang.T("Debug.TraceRegisters") : TraceMessage.Trim()) : "");
}
