namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Result of <see cref="StepOutPart"/>.</summary>
    public enum StepOutResult
    {
        Reached,
        Breakpoint,
        Running
    }
}
