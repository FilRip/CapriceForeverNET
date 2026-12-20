namespace CapriceForever.Core.Host;

/// <summary>
/// How a map gives the tiles of its cells (Mapper of the explorer): one byte per cell; RL0 (a 0 followed by a count
/// gives that many cells of tile 0); words big endian (2 bytes, high byte first); compressed and linear (a count byte:
/// bit 7 set, the next count &amp; 127 bytes are tiles; otherwise the next byte is repeated count times).
/// </summary>
public enum MapIndexing
{
    LinearBytes,
    CompressedRL0,
    WordsBigEndian,
    CompressedLinear
}
