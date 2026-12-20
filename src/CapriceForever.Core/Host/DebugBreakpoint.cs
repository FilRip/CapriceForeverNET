namespace CapriceForever.Core.Host;

/// <summary>Breakpoint of the debugger. For the ROM areas it is tied to the ROM mapped when it was created.</summary>
public sealed record DebugBreakpoint(BreakpointKind Kind, ushort Address, bool LowerRom, bool UpperRom, int UpperRomIndex)
{
    public string Description => Kind switch
    {
        BreakpointKind.Execute => Lang.F("Debug.Execution", Address),
        BreakpointKind.Read => Lang.F("Debug.Read", Address),
        _ => Lang.F("Debug.Write", Address),
    } + (LowerRom && Address < 0x4000 ? Lang.T("Debug.LowerROM") : UpperRom && Address >= 0xC000 ? $" (ROM {UpperRomIndex})" : "");
}
