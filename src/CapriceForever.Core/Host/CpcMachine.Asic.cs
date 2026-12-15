// CapriceForever.Core - ASIC (CPC+) tools: palette changed by hand, sprites (images, hidden on the screen),
// DMA channels (level of each one, muted).
using System;

namespace CapriceForever.Core.Host;

/// <summary>State of the ASIC tools, shared by the engine hook (Native.AsicDmaWriteAY) and CpcMachine.</summary>
public static class AsicTools
{
    /// <summary>DMA channels whose volume writes into the PSG are replaced by 0.</summary>
    public static readonly bool[] DmaMuted = new bool[3];

    /// <summary>Frame of the last write of each DMA channel to each PSG voice (tone or volume).</summary>
    public static readonly long[,] VoiceOwner = new long[3, 3];

    /// <summary>Sprites not drawn on the screen (bit n = sprite n).</summary>
    public static int HiddenSprites;

    public static long Frame;
}

public unsafe partial class CpcMachine
{
    bool HasAsic => IsPlus && NativeCPC->ASIC != null && NativeCPC->ASIC->RegisterPage != null;

    /// <summary>Writes an ASIC register (&amp;4000-&amp;7FFF of the register page) as the Z80 would, page connected or not.</summary>
    public void WriteAsic(ushort address, byte value)
    {
        if (!HasAsic || address < 0x4000 || address > 0x7FFF) return;
        NativeCPC->ASIC->RegisterPage[address - 0x4000] = value;
        Native.Engine_WriteASIC(NativeCPC, address, value);
    }

    // ------------------------------------------------------------------ palette
    /// <summary>Colour n of the ASIC palette (0-15 pens, 16 border, 17-31 sprite colours 1-15): red, green, blue 0-15.</summary>
    public (int R, int G, int B) GetAsicColour(int index)
    {
        if (!HasAsic) return default;
        byte* page = NativeCPC->ASIC->RegisterPage;
        int lo = page[0x2400 + index * 2], hi = page[0x2401 + index * 2];
        return (lo >> 4, hi & 15, lo & 15);
    }

    /// <summary>Changes a colour of the ASIC palette at once, as the program would by writing &amp;6400-&amp;643F.</summary>
    public void SetAsicColour(int index, int r, int g, int b)
    {
        if (!HasAsic || index < 0 || index > 31) return;
        byte lo = (byte)((r & 15) << 4 | (b & 15)), hi = (byte)(g & 15);
        byte* page = NativeCPC->ASIC->RegisterPage;
        page[0x2400 + index * 2] = lo;
        page[0x2401 + index * 2] = hi;
        Native.Engine_WriteASIC(NativeCPC, (uint)(0x6400 + index * 2), lo);
        Native.Engine_WriteASIC(NativeCPC, (uint)(0x6401 + index * 2), hi);
    }

    // ------------------------------------------------------------------ sprites
    /// <summary>The 16 sprites: 256 pixels each (16 x 16, colour 0 = transparent), and the RGB of colours 1-15.</summary>
    public (byte[] Pixels, int[] Colours) GetSprites()
    {
        var pixels = new byte[16 * 256];
        var colours = new int[16];
        if (!HasAsic) return (pixels, colours);
        byte* data = NativeCPC->ASIC->sprites;
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(data[i] & 15);
        for (int c = 1; c < 16; c++)
        {
            var (r, g, b) = GetAsicColour(16 + c);
            colours[c] = (r * 17) << 16 | (g * 17) << 8 | b * 17;
        }
        return (pixels, colours);
    }

    public bool IsSpriteHidden(int sprite) => (AsicTools.HiddenSprites & (1 << sprite)) != 0;

    /// <summary>
    /// Hides a sprite on the screen (or shows it again). The magnification seen by the program stays the one it wrote:
    /// only the drawing of the ASIC is told "magnification 0".
    /// </summary>
    public void SetSpriteHidden(int sprite, bool hidden)
    {
        if (hidden) AsicTools.HiddenSprites |= 1 << sprite;
        else AsicTools.HiddenSprites &= ~(1 << sprite);
        if (!HasAsic) return;
        byte programValue = NativeCPC->ASIC->RegisterPage[0x2004 + sprite * 8];
        Native.Engine_WriteASIC(NativeCPC, (uint)(0x6004 + sprite * 8), hidden ? (byte)0 : programValue);
        NativeCPC->ASIC->RegisterPage[0x2004 + sprite * 8] = programValue;
    }

    /// <summary>A hidden sprite stays hidden when the program writes its magnification again (called by RunFrame).</summary>
    void EnforceHiddenSprites()
    {
        AsicTools.Frame = FrameCount;
        int hidden = AsicTools.HiddenSprites;
        if (hidden == 0 || !HasAsic) return;
        tASIC* a = NativeCPC->ASIC;
        for (int s = 0; s < 16; s++)
        {
            if ((hidden & (1 << s)) == 0 || (a->sprites_mag_x[s] == 0 && a->sprites_mag_y[s] == 0)) continue;
            byte programValue = a->RegisterPage[0x2004 + s * 8];
            Native.Engine_WriteASIC(NativeCPC, (uint)(0x6004 + s * 8), 0);
            a->RegisterPage[0x2004 + s * 8] = programValue;
        }
    }

    // ------------------------------------------------------------------ DMA
    public bool IsDmaMuted(int channel) => AsicTools.DmaMuted[channel];

    /// <summary>Mutes a DMA channel: its volume writes into the PSG become 0 (the channel itself goes on running).</summary>
    public void SetDmaMuted(int channel, bool muted)
    {
        AsicTools.DmaMuted[channel] = muted;
        if (!muted || !IsPlus) return;
        // the voices it was playing go quiet at once
        for (int v = 0; v < 3; v++)
            if (FrameCount - AsicTools.VoiceOwner[channel, v] < 50)
                Native.audio_set_AY_Register(NativeCPC->PSG, (uint)(8 + v), 0);
    }

    /// <summary>
    /// Level (0 to 1) of each DMA channel since the previous call: the level of the PSG voices it wrote to
    /// during the last second.
    /// </summary>
    public float[] ReadDmaLevels()
    {
        var voices = (float[])_voicePeak.Clone();
        Array.Clear(_voicePeak);
        var levels = new float[3];
        if (!HasAsic) return levels;
        for (int ch = 0; ch < 3; ch++)
        {
            if (AsicTools.DmaMuted[ch]) continue;
            for (int v = 0; v < 3; v++)
                if (AsicTools.VoiceOwner[ch, v] > 0 && FrameCount - AsicTools.VoiceOwner[ch, v] < 50)
                    levels[ch] = Math.Max(levels[ch], voices[v]);
        }
        return levels;
    }
}
