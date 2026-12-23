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

    public static readonly DasmOptions Default = new();
}
