namespace CapriceForever.Core.Debug;

/// <summary>
/// Bytes marked by the user in the disassembly (a line "db 16" in the box of an annotation): shown as data from
/// <paramref name="Start"/> for <paramref name="Length"/> bytes. <paramref name="Kind"/>: "db" (bytes), "dw" (words),
/// "text" (characters), "code" (instructions: no data found there by the assistant; length 0).
/// </summary>
public readonly record struct DataDirective(ushort Start, int Length, string Kind)
{
    public bool Contains(ushort address) => (ushort)(address - Start) < Length;
}
