// CapriceForever.Core - What the explorer of the cartridge shows of it (CpcMachine.DescribeCartridge): its format,
// its blocks or groups, and for each bank its place (block or group, page there), the page of the window where the
// Plus sees it now (-1: not seen), the bytes of it kept in the file, and its name when it starts as an upper ROM.
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed class CartridgeSummary
{
    public string Format;
    public string Path;
    public bool Modified;
    /// <summary>Blocks (XPR, extended CPR) or groups (CRO); 1 for an ordinary cartridge.</summary>
    public int Count;
    public int Current;
    public int BlockBanks;
    public IReadOnlyList<string> Names;
    public int[] BankBlock, BankPage, BankWindowPage, BankSaved;
    public string[] BankRomName;

    public int Banks => BankBlock?.Length ?? 0;

    /// <summary>The same banks, places and names (the list of the banks need not be made again).</summary>
    public bool SameList(CartridgeSummary o) => o != null && o.Format == Format && o.Path == Path && o.Current == Current
        && System.Linq.Enumerable.SequenceEqual(o.BankWindowPage, BankWindowPage) && System.Linq.Enumerable.SequenceEqual(o.BankRomName, BankRomName);
}
