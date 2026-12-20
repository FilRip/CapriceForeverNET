namespace CapriceForever.Core.Host;

/// <summary>The disk in a drive.</summary>
public sealed record DiskInfo(string Name, bool Extended, int Tracks, int Sides, string Format, bool WriteProtected,
    bool Modified, DiskTrackInfo[] TrackList);
