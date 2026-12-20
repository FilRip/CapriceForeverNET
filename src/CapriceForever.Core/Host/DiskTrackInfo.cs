namespace CapriceForever.Core.Host;

/// <summary>A track of one side of the disk and its sectors (in the order of the track).</summary>
public sealed record DiskTrackInfo(int Track, int Side, DiskSectorInfo[] Sectors);
