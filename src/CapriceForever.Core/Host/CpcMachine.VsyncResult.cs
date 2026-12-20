namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Result of <see cref="RunToVsync"/>.</summary>
    public enum VsyncResult
    {
        Reached,
        Breakpoint,
        NoVsync
    }
}
