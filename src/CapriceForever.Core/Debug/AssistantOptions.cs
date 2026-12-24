namespace CapriceForever.Core.Debug;

/// <summary>
/// What the assistant of the disassembly does (Paramètres de l'assistant): the comments on the calls to the firmware
/// (names, descriptions, restarts read with their address), on the variables of the system and the screen (SCREEN),
/// on the hardware and the code (ports, loops, copies, HALT...), the texts and the tables of bytes found as data, the
/// code coverage (the instructions that ran are code).
/// </summary>
public sealed class AssistantOptions
{
    public bool Firmware { get; init; } = true;
    public bool SystemVariables { get; init; } = true;
    public bool Hardware { get; init; } = true;
    public bool Texts { get; init; } = true;
    /// <summary>The code coverage: the bytes that ran are code (never data, the disassembly follows them).</summary>
    public bool Coverage { get; init; } = true;

    public static readonly AssistantOptions All = new();
}
