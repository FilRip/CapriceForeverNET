namespace CapriceForever.Core.Disk;

/// <summary>Sectors of a disk, by track, side and ID.</summary>
public interface ISectorDisk
{
    int Tracks { get; }
    /// <summary>Sides of the disk (1 or 2).</summary>
    int Sides { get; }
    bool WriteProtected { get; }
    byte[] Read(int track, int side, byte id);
    bool Write(int track, int side, byte id, byte[] data);

    /// <summary>A sector of the side 0.</summary>
    byte[] Read(int track, byte id) => Read(track, 0, id);

    /// <summary>A sector of the side 0.</summary>
    bool Write(int track, byte id, byte[] data) => Write(track, 0, id, data);
}
