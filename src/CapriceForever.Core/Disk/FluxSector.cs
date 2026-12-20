namespace CapriceForever.Core.Disk;

/// <summary>Sector found on a decoded track (tSector of the original, only the fields used by the converters).</summary>
public sealed class FluxSector
{
    public readonly byte[] CHRN = new byte[Native.SECTOR_CHRN_NBELEMENT];
    public readonly byte[] Flags = new byte[2];       // ST1, ST2
    public int Data = -1;                              // index in the track data
    public int Gap2 = -1;
    public int Gap3 = -1;                              // custom GAP3 kept in the image (-1 = standard GAP3)
    public uint Size;
    public uint DeclaredSize;
    public uint WeakCount;
    public uint Gap3Length;
}
