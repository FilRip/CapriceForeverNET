namespace CapriceForever.Core.Disk;

/// <summary>Format of a disk for the file system: AMSDOS DATA or SYSTEM, or ROMDOS D10 (read by ParaDOS).</summary>
public enum AmsdosFormat
{
    Data,
    System,
    RomdosD10
}
