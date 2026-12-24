using System;

namespace CapriceForever.Core.Debug;

/// <summary>
/// How the assistant disassembles: <see cref="Automatic"/> (the automatic comments: restarts of the firmware read with
/// their address, texts and repeated bytes found as data), the data marked by the user (<see cref="Data"/>: the
/// directive that holds an address, or starts there for "code"), the PC (never inside data found by the assistant).
/// </summary>
public sealed class DasmOptions
{
    public bool Automatic { get; init; } = true;
    public Func<ushort, DataDirective?> Data { get; init; }
    public ushort? Pc { get; init; }
    /// <summary>What the assistant does with <see cref="Automatic"/>: texts and repeated bytes (Texts), restarts (Firmware).</summary>
    public AssistantOptions Assistant { get; init; } = AssistantOptions.All;
    /// <summary>The code coverage: an instruction started at this address and ran (null: not known).</summary>
    public Func<ushort, bool> Executed { get; init; }

    public static readonly DasmOptions Default = new();
}
