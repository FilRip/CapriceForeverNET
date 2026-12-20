namespace CapriceForever.Desktop;

/// <summary>A line of Réseau > Remapper les touches envoyées (codes of the CPC matrix: line * 16 + bit; -1: none).</summary>
public sealed class NetKeyRemap
{
    public int From { get; set; } = -1;
    public int To { get; set; } = -1;
}
