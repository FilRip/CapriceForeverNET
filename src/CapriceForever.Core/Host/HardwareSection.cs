using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed record HardwareSection(string Title, List<HardwareRow> Rows)
{
    /// <summary>The images of the 16 sprites are shown on the right of this section.</summary>
    public bool ShowSprites { get; init; }
}
