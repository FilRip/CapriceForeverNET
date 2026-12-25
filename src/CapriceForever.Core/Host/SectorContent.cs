// CapriceForever.Core - The bytes of a sector to disassemble or to list in BASIC (Outils > Disquette).
using CapriceForever.Core.Disk;

namespace CapriceForever.Core.Host;

/// <summary>
/// The bytes of a sector without its AMSDOS header (<paramref name="Header"/>, null when it has none); when the
/// sector is the first one of a file of the catalogue, the whole file (<paramref name="FileName"/>, its
/// <paramref name="Sectors"/>); <paramref name="SectorData"/>: the bytes of this sector only (without the header).
/// </summary>
public sealed record SectorContent(byte[] Data, byte[] SectorData, AmsdosHeader Header, string FileName, int Sectors, byte Id);
