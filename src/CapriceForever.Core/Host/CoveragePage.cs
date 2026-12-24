// CapriceForever.Core - The code coverage of a page of 16 KB of the memory (RAM bank, ROM): for each byte where an
// instruction started, the times it ran and the cycles it took; the addresses called (CALL, RST): the routines.
namespace CapriceForever.Core.Host;

public sealed class CoveragePage
{
    public const int Size = 0x4000;

    public readonly int[] Count = new int[Size];
    public readonly long[] Cycles = new long[Size];
    public readonly bool[] Entry = new bool[Size];
}
