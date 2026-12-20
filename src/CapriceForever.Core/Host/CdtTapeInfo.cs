using System.Collections.Generic;

namespace CapriceForever.Core.Host;

/// <summary>The tape inserted: name, CDT blocks (empty for a WAV / CSW tape), block played.</summary>
public sealed record CdtTapeInfo(string Name, bool IsCdt, List<CdtBlockInfo> Blocks, uint TotalMs, int CurrentBlock);
