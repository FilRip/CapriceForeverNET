using System.Collections.Generic;
using System.Linq;

namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    /// <summary>A file or folder of an ISO image: its name, its extents (sector, length) in the image.</summary>
    sealed class IsoEntry
    {
        public string Name;
        public bool IsFolder;
        public bool MoreExtents;                              // the next record continues this file
        public readonly List<(uint Lba, uint Length)> Extents = [];

        public long Size => Extents.Sum(e => (long)e.Length);
    }
}
