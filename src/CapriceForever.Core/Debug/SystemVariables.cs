// CapriceForever.Core - The variables of the system in the RAM of the CPC (AMSDOS, BASIC, firmware), read from
// symbols/system_variables.txt (SymbolFiles; from the table "Use of memory by the Operating System", David
// Cantrell, 1996): what an address holds, on the 664 / 6128 and on the 464 (most addresses differ). The debugger
// shows it in the comment of a line that reads or writes there, for a register that points there and under the memory.
using System.Collections.Generic;

namespace CapriceForever.Core.Debug;

public static class SystemVariables
{
    /// <summary>The variable that holds this address (its first byte, or inside it: <paramref name="offset"/>), or null.</summary>
    public static SystemVariable? Find(ushort address, bool is464, out int offset)
    {
        foreach (SystemVariable v in SymbolFiles.Variables)
        {
            ushort start = is464 ? v.Address464 : v.Address6128;
            if (start == 0 || address < start || address >= start + v.Size)
                continue;
            offset = address - start;
            return v;
        }
        offset = 0;
        return null;
    }

    /// <summary>All the variables (symbols/system_variables.txt).</summary>
    public static IReadOnlyList<SystemVariable> All => SymbolFiles.Variables;
}
