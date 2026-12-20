namespace CapriceForever.Core.Host;

/// <summary>
/// Memory explored: banks read by the Z80, banks written by the Z80, or the RAM itself (one block of 64 KB, chosen
/// by its number: 0 = the first 64 KB, 1 = 64-128 KB of a 6128 or of an extension...).
/// </summary>
public enum GraphicsMemory
{
    Z80Read,
    Z80Write,
    Ram
}
