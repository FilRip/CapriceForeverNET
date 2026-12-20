using System;
using System.Collections.Generic;
using System.Linq;

namespace CapriceForever.Core.Disk;

/// <summary>Result of a conversion: the disk image and the files (written or not).</summary>
public sealed record TapeToDiskResult(byte[] Disk, List<TapeFile> Files, int FreeKB)
{
    public int Written => Files.Count(f => f.Written);
}
