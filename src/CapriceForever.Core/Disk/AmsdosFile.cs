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
    /// <summary>Size as AMSDOS shows it (blocks of 1 KB).</summary>
    public int SizeKB => Blocks.Count;
    public string Key => $"{User}:{FullName}";
}
