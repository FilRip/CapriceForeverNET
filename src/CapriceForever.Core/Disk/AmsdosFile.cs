using System.Collections.Generic;

namespace CapriceForever.Core.Disk;

/// <summary>A file of the catalogue (all its extents).</summary>
public sealed class AmsdosFile
{
    public int User { get; init; }
    public string Name
    {
        get; init;
    }           // without spaces
    public string Extension { get; init; }
    public bool ReadOnly { get; init; }
    public bool Hidden { get; init; }
    /// <summary>Size in records of 128 bytes (sum of the extents).</summary>
    public int Records { get; init; }
    public IReadOnlyList<int> Blocks { get; init; }
    internal List<int> Entries { get; init; }

    public string FullName => Extension.Length > 0 ? $"{Name}.{Extension}" : Name;
    /// <summary>Size of a block in KB (1, or 2 on a ROMDOS D10 disk).</summary>
    public int BlockKB { get; init; } = 1;
    /// <summary>Size as AMSDOS shows it (blocks).</summary>
    public int SizeKB => Blocks.Count * BlockKB;
    public string Key => $"{User}:{FullName}";
}
