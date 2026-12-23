// CapriceForever.Core - The entries of the firmware of the CPC (the jumpblocks of the RAM from &B900 to &BDF6 and
// the restarts of &0000-&003F): name (as in the SOFT 968 firmware guide) and what each one does, in French and in
// English, read from symbols/firmware.txt (SymbolFiles). The debugger shows the name in a CALL / JP and the
// description in the comment of the line.
using System.Collections.Generic;

namespace CapriceForever.Core.Debug;

public static class FirmwareCalls
{
    /// <summary>The entry of the firmware at this address (null: none, or not on a 464 when <paramref name="is464"/>).</summary>
    public static FirmwareCall? Find(ushort address, bool is464)
    {
        if (SymbolFiles.FirmwareAt(address) is not FirmwareCall call || (is464 && call.Not464))
            return null;
        return call;
    }

    /// <summary>All the entries (symbols/firmware.txt).</summary>
    public static IReadOnlyList<FirmwareCall> All => SymbolFiles.Firmware;
}
