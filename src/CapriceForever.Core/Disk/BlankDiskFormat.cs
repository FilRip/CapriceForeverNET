namespace CapriceForever.Core.Disk;

public enum BlankDiskFormat
{
    Data,
    System,
    /// <summary>ROMDOS D10 (read by ParaDOS too): 80 tracks, 2 sides, 10 sectors.</summary>
    RomdosD10
}
