namespace CapriceForever.Core.Disk;

/// <summary>Sectors of a disk, by track and ID (side 0).</summary>
public interface ISectorDisk
{
    int Tracks { get; }
    bool WriteProtected { get; }
    byte[] Read(int track, byte id);
    bool Write(int track, byte id, byte[] data);
}
