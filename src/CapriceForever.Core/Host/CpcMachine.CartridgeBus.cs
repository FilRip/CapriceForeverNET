// CapriceForever.Core - Cartridges that switch the 512 KB the Plus sees (CartridgeImage: XPR, CRO, extended CPR):
// every read of the CPU in the cartridge goes to the image (hook of read_mem_plus); when it changes its block or its
// group, the new window is copied into the 32 pages of the machine (the pointers of the engine do not change).
// The block or group comes back at a reset to the first one; the snapshots keep it (CpcMachine.SnapshotCartridge.cs).
using System;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>A cartridge that switches its content is plugged: the reads of the CPU go to OnCartridgeRead.</summary>
    internal static bool CartridgeBusActive;

    CartridgeImage _cartridgeImage;

    /// <summary>The cartridge of the CPC+ as its file holds it (null: no cartridge).</summary>
    public CartridgeImage CartridgeImage => _cartridgeImage;

    internal static byte OnCartridgeRead(tNativeCPC* cpc, uint address)
    {
        byte* p = (&cpc->membank_read_0)[(address >> 14) & 3] + (address & 16383);
        byte value = *p;
        CpcMachine m = _running;
        if (m?._cartridgeImage == null || m._cartridgeData == null)
            return value;
        long offset = p - m._cartridgeData;
        if (offset < 0 || offset >= CartridgeImage.Pages * Native.ROM_SIZE)
            return value;
        if (m._cartridgeImage.OnRead((int)(offset / Native.ROM_SIZE), (int)(offset % Native.ROM_SIZE), ref value))
            m.CopyCartridgeWindow();
        return value;
    }

    void CopyCartridgeWindow()
    {
        for (int i = 0; i < _cartridgeImage.Window.Length; i++)
            _cartridgeImage.Window[i].AsSpan(0, Native.ROM_SIZE).CopyTo(new Span<byte>(_cartridgeData + i * Native.ROM_SIZE, Native.ROM_SIZE));
    }

    /// <summary>Reset: the first block, the first group.</summary>
    void ResetCartridgeBus()
    {
        if (_cartridgeImage != null && _cartridgeData != null && _cartridgeImage.Reset())
            CopyCartridgeWindow();
    }
}
