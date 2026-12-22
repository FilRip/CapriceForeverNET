namespace CapriceForever.Core.Host;

/// <summary>
/// The bytes of a whole disk (graphics explorer): track after track, side 0 then side 1, the sectors of a track in
/// the order of their IDs (R); where each sector is.
/// </summary>
public sealed record DiskDump(byte[] Data, DiskDumpSector[] Sectors, int Tracks, int Sides);
