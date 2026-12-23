namespace CapriceForever.Core.Debug;

/// <summary>
/// What the assistant of the disassembly does (Paramètres de l'assistant): the comments on the calls to the firmware
/// (names, descriptions, restarts read with their address), on the variables of the system and the screen (SCREEN),
/// on the hardware and the code (ports, loops, copies, HALT...), the texts and the tables of bytes found as data.
/// </summary>
public sealed class AssistantOptions
{
    public bool Firmware { get; init; } = true;
    public bool SystemVariables { get; init; } = true;
    public bool Hardware { get; init; } = true;
    public bool Texts { get; init; } = true;

    public static readonly AssistantOptions All = new();
}
