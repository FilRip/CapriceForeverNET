namespace CapriceForever.Libretro;

public static partial class LibretroCore
{
    /// <summary>
    /// A disk of the Disk Control: its file (null for a disk given in memory only), its name, its image (read when
    /// it is first inserted; changed by the CPC, kept while RetroArch runs).
    /// </summary>
    sealed class DiskImage(string path, string label, byte[] data)
    {
        public string Path = path;
        public string Label = label;
        public byte[] Data = data;
    }
}
