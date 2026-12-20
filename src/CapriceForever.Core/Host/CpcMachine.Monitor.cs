namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Monitor of the CPC (Engine_CPCSetColor): colour CTM644, green GT65, or red "night mode".</summary>
    public enum Monitor
    {
        Colour,
        Green,
        Night
    }
}
