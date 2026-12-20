namespace CapriceForever.Core.Host;

/// <summary>A map read from memory: for each cell (row after row) the tile (-1: none) and the address of its data.</summary>
public sealed record GraphicsMap(int[] Tiles, int[] Addresses, short[] Data);
