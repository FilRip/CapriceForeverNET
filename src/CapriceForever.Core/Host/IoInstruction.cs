namespace CapriceForever.Core.Host;

/// <summary>IN or OUT instruction at PC: its port and its value (written, or read now from the port).</summary>
public readonly record struct IoInstruction(ushort PC, bool IsIo, bool Output, ushort Port, byte Value, string Text);
