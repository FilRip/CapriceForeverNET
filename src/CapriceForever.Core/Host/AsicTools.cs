namespace CapriceForever.Core.Host;

/// <summary>State of the ASIC tools, shared by the engine hook (Native.AsicDmaWriteAY) and CpcMachine.</summary>
public static class AsicTools
{
    /// <summary>DMA channels whose volume writes into the PSG are replaced by 0.</summary>
    public static readonly bool[] DmaMuted = new bool[3];

    /// <summary>Frame of the last write of each DMA channel to each PSG voice (tone or volume).</summary>
    public static readonly long[,] VoiceOwner = new long[3, 3];

    /// <summary>Sprites not drawn on the screen (bit n = sprite n).</summary>
    public static int HiddenSprites;

    public static long Frame;
}
