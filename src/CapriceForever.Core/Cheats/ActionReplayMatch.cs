namespace CapriceForever.Core.Cheats;

/// <summary>An address still matching: its value before the last filter and now.</summary>
public readonly record struct ActionReplayMatch(int Address, byte Before, byte Now);
