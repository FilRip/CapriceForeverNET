namespace CapriceForever.Core.Imaging;

/// <summary>
/// The colours of a .PAL file (see <see cref="PalFile"/>): the screen mode, the hardware colours (0-31) of the 16
/// pens and of the border (those of the first frame of the colour animation).
/// </summary>
public sealed record PalPalette(int Mode, int[] Pens, int Border);
