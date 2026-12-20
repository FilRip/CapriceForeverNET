namespace CapriceForever.Core.Host;

/// <summary>Place of a byte on the disk: track, side, sector (index on the track) and offset in its data.</summary>
public readonly record struct DiskPosition(int Track, int Side, int Index, int Offset);
