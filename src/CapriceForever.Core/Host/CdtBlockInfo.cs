namespace CapriceForever.Core.Host;

/// <summary>A block of a CDT tape in the list.</summary>
public sealed record CdtBlockInfo(int Index, int Id, string Label, int Length, uint OffsetMs, uint DurationMs);
