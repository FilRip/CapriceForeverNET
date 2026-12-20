using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

/// <summary>The link with the other player.</summary>
public interface INetPlay
{
    /// <summary>This side is the host (its actions go to the two machines; those of the guest are refused).</summary>
    bool IsHost { get; }

    /// <summary>
    /// Gives the keys (and the actions, <paramref name="localEvents"/>, may be null) of this side for a frame to
    /// come and returns what the CPC does at this frame (the keys of the two players, the actions of the host);
    /// null: the link is lost. <paramref name="stateHash"/> gives the imprint of the machine now, to check that
    /// both sides are still identical.
    /// </summary>
    NetFrameData Exchange(byte[] localKeys, List<byte[]> localEvents, Func<ulong> stateHash);

    /// <summary>Why the link ended (null while it lives).</summary>
    string EndReason { get; }
}
