namespace CapriceForever.Core.Host;

/// <summary>A sector of a <see cref="DiskDump"/>: its first byte in the dump, its track, side, ID (R) and size.</summary>
public sealed record DiskDumpSector(int Offset, int Track, int Side, byte R, int Size);
