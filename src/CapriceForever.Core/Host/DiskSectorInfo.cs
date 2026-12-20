namespace CapriceForever.Core.Host;

/// <summary>A sector of a track: its ID (C H R N), its status bytes and the size of its data.</summary>
public sealed record DiskSectorInfo(int Index, byte C, byte H, byte R, byte N, byte St1, byte St2, int Size, int DeclaredSize, int Copies);
