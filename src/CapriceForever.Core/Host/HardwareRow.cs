namespace CapriceForever.Core.Host;

/// <summary>One line: name, value, explanation; Color = 0xRRGGBB to show a colour sample.</summary>
public sealed record HardwareRow(string Name, string Value, string Detail = "", int? Color = null)
{
    /// <summary>Register that the "-" and "+" buttons change (null: no buttons).</summary>
    public int? Adjust { get; init; }

    /// <summary>Gate Array pen (0-15, 16 = border) whose colour can be chosen by a click (null: none).</summary>
    public int? Ink { get; init; }

    /// <summary>PSG channel (0-2) of the line: button to mute it and vu-meter (null: none).</summary>
    public int? Channel { get; init; }

    /// <summary>DMA channel (0-2) of the ASIC: button to mute it and vu-meter (null: none).</summary>
    public int? Dma { get; init; }

    /// <summary>Sprite (0-15) of the ASIC: button to hide it on the screen (null: none).</summary>
    public int? Sprite { get; init; }

    /// <summary>Colour of the ASIC palette (0-31) that a click changes with red/green/blue bars (null: none).</summary>
    public int? AsicColour { get; init; }
}
