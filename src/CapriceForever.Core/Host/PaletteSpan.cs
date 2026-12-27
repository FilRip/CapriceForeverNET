// CapriceForever.Core - A part of the screen with its palette (CpcMachine.PaletteLines.cs).
namespace CapriceForever.Core.Host;

/// <summary>
/// The lines <paramref name="FirstLine"/> to <paramref name="LastLine"/> of the frame (from its top) and their colours:
/// <paramref name="Hw"/>, 17 hardware colours (0-31), pens 0 to 15 then the border.
/// </summary>
public sealed record PaletteSpan(int FirstLine, int LastLine, int[] Hw);
