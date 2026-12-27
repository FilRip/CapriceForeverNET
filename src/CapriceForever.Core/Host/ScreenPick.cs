// CapriceForever.Core - A point of the screen picked (CpcMachine.ScreenPick.cs).
namespace CapriceForever.Core.Host;

/// <summary>
/// The point picked number <paramref name="Number"/>: its <paramref name="Line"/> in the image (0-271), the
/// <paramref name="Address"/> of the byte the Gate Array shows there (-1: in the border, none), and the part of the
/// screen with its own colours (<see cref="CpcMachine.PaletteSpans"/>) it is in (-1: one palette for all the frame).
/// </summary>
public sealed record ScreenPick(long Number, int Line, int Address, int Span);
