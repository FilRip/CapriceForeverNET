namespace CapriceForever.Core.Disk;

/// <summary>Kind of a sector in the map of the disk.</summary>
public enum SectorUse : byte
{
    Free,
    Directory,
    Reserved,
    File,
    Missing
}
