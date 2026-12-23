namespace CapriceForever.Core.Debug;

/// <summary>An entry of the firmware (a vector of a jumpblock or a restart): its name and what it does.</summary>
/// <param name="Not464">Only on the 664 and the 6128 (and the Plus): the 464 has something else there.</param>
public readonly record struct FirmwareCall(ushort Address, string Name, string French, string English, bool Not464 = false);
