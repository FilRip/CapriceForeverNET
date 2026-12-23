namespace CapriceForever.Core.Debug;

/// <summary>
/// An instruction that uses an address: its own address, what it does with it (<see cref="Kind"/>: "call", "rst",
/// "jump", "read", "write", "address", "data") and its text.
/// </summary>
public readonly record struct CrossReference(ushort Address, string Kind, string Text);
