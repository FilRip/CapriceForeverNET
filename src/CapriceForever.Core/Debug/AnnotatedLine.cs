namespace CapriceForever.Core.Debug;

/// <summary>A disassembled line seen by the assistant: its text with the names of the addresses, and its comment (or null).</summary>
public readonly record struct AnnotatedLine(string Text, string Comment);
