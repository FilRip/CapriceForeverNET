using System.Collections.Generic;

namespace CapriceForever.Core.Host;

/// <summary>What the CPC does at a frame of a network game.</summary>
public sealed class NetFrameData
{
    /// <summary>Matrix of the keyboard (10 lines, the keys of the two players).</summary>
    public byte[] Matrix;
    /// <summary>Actions of the host on the machine at this frame (type + data, as in the SNR 2 sessions), or null.</summary>
    public List<byte[]> Events;
    /// <summary>The host sends its whole machine again (it restarted): the machine of this side must start from it.</summary>
    public byte[] NewState;
}
