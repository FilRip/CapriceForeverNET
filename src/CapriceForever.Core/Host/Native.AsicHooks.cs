// CapriceForever.Core - Hooks called by the generated engine (put there by tools/patches.py): debugging tools, drive noises.
using CapriceForever.Core.Host;

namespace CapriceForever.Core;

public static unsafe partial class Native
{
    /// <summary>
    /// Write of a DMA channel into a PSG register (hook put in the generated engine by tools/patches.py):
    /// the voice is noted as played by this channel, its volume is 0 when the channel is muted.
    /// </summary>
    public static void AsicDmaWriteAY(tNativeCPC* NativeCPC, int channel, uint register, byte value)
    {
        int voice = register switch { 0 or 1 or 8 => 0, 2 or 3 or 9 => 1, 4 or 5 or 10 => 2, _ => -1 };
        if (voice >= 0) AsicTools.VoiceOwner[channel, voice] = AsicTools.Frame + 1;
        if (AsicTools.DmaMuted[channel] && register is >= 8 and <= 10) value = 0;
        audio_set_AY_Register(NativeCPC->PSG, register, value);
    }
}

public static unsafe partial class Native
{
    /// <summary>Step of the FDC head by one track (hook put at the start of fdc_head_step by tools/patches.py).</summary>
    public static void FdcHeadStepSound(tFDC* FDC) => CpcMachine.OnFdcHeadStep();
}
