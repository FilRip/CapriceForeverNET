namespace CapriceForever.Core.Debug;

/// <summary>
/// A variable of the system in the RAM (AMSDOS, BASIC, firmware): its address on the 664 / 6128 and on the 464
/// (0: not on that machine), its size in bytes and what it holds.
/// </summary>
public readonly record struct SystemVariable(ushort Address6128, ushort Address464, int Size, string French, string English);
