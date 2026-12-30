// CapriceForever.Core - A run of bytes modified, for the window Modifications (CpcMachine.Modifications.cs): bytes
// that follow each other in one place (the RAM, a ROM, a sector of a disk, a bank of the cartridge). One byte: its
// value before and after; several: the range alone.
namespace CapriceForever.Core.Host;

public sealed class ModificationRun
{
    public ModificationKind Kind { get; init; }

    /// <summary>Block of the debugger (RAM: 0 for the first 64 KB, n for the RAM from n × 64 KB; ROM: its block).</summary>
    public int Block { get; init; }

    /// <summary>First and last address (RAM, ROM: as the CPC sees them; disk: offsets in the sector; cartridge: in the bank).</summary>
    public int Start { get; init; }
    public int End { get; init; }

    /// <summary>One byte: its value before and after the change (-1: several bytes, or a sector that was not there).</summary>
    public int Before { get; init; } = -1;
    public int After { get; init; } = -1;

    /// <summary>A disk: the drive, the track, the side, the index of the sector on the track and its ID R.</summary>
    public DiskDrive Drive { get; init; }
    public int Track { get; init; }
    public int Side { get; init; }
    public int SectorIndex { get; init; }
    public byte SectorId { get; init; }

    /// <summary>A sector that was not on the disk (formatted again, another ID): the whole sector.</summary>
    public bool NewSector { get; init; }

    /// <summary>The cartridge: the bank.</summary>
    public int Bank { get; init; }

    public int Length => End - Start + 1;
}
