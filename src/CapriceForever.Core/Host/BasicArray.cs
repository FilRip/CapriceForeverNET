using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed record BasicArray(string Name, string Type, int[] Dimensions, int Address, int Size, IReadOnlyList<(string Index, string Value)> Elements, bool Truncated);
