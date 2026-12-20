// CapriceForever.Core - PSG tools: channels muted in the sound output, level of each channel (vu-meters).
using System;
using System.Runtime.InteropServices;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    // a table of levels at 0: a channel that reads it makes no sound (the PSG itself goes on normally)
    static readonly int* SilentLevels = (int*)NativeMemory.AllocZeroed(64 * sizeof(int));
    readonly bool[] _psgMuted = new bool[3];
    int* _levelAL, _levelAR, _levelBL, _levelBR, _levelCL, _levelCR;     // tables of the PSG (volume: Mixage)

    /// <summary>Channel A, B or C (0-2) muted in the sound output.</summary>
    public bool IsPsgChannelMuted(int channel) => _psgMuted[channel];

    public void SetPsgChannelMuted(int channel, bool muted)
    {
        tPSG* p = NativeCPC->PSG;
        if (_levelAL == null)
        {
            _levelAL = p->Level_AL;
            _levelAR = p->Level_AR;
            _levelBL = p->Level_BL;
            _levelBR = p->Level_BR;
            _levelCL = p->Level_CL;
            _levelCR = p->Level_CR;
        }
        _psgMuted[channel] = muted;
        switch (channel)
        {
            case 0:
                p->Level_AL = muted ? SilentLevels : _levelAL;
                p->Level_AR = muted ? SilentLevels : _levelAR;
                break;
            case 1:
                p->Level_BL = muted ? SilentLevels : _levelBL;
                p->Level_BR = muted ? SilentLevels : _levelBR;
                break;
            case 2:
                p->Level_CL = muted ? SilentLevels : _levelCL;
                p->Level_CR = muted ? SilentLevels : _levelCR;
                break;
        }
    }

    // ------------------------------------------------------------------ levels
    readonly float[] _psgPeak = new float[3];
    readonly int[] _psgLastAmplitude = new int[3];
    readonly float[] _voicePeak = new float[3];

    /// <summary>
    /// Takes the level of the 3 channels (called many times per frame by RunFrame).
    /// AY volumes are logarithmic (about 3 dB per step): the volume number is already close to the perceived level.
    /// A channel whose tone and noise are off only makes a sound when its volume moves (samples, digidrums).
    /// </summary>
    void SamplePsgLevels()
    {
        tPSG* p = NativeCPC->PSG;
        byte mixer = p->RegisterAY.UChar.Mixer;
        for (int ch = 0; ch < 3; ch++)
        {
            byte volume = p->RegisterAY.Index[8 + ch];
            int amplitude = (volume & 0x10) != 0 ? p->AmplitudeEnv : (volume & 15) * 2 + 1;   // 0-31
            if ((volume & 0x1F) == 0)
                amplitude = 0;
            bool tone = (mixer & (1 << ch)) == 0, noise = (mixer & (8 << ch)) == 0;
            float level;
            if (tone || noise)
            {
                int period = p->RegisterAY.Index[ch * 2] | (p->RegisterAY.Index[ch * 2 + 1] & 15) << 8;
                // a tone above the hearing (period 0 to 4: 15 kHz and more) is heard as nothing
                level = tone && !noise && period < 5 ? 0 : amplitude / 31f;
            }
            else
                level = Math.Abs(amplitude - _psgLastAmplitude[ch]) / 31f * 2;
            _psgLastAmplitude[ch] = amplitude;
            level = Math.Min(1f, level);
            if (level > _voicePeak[ch])
                _voicePeak[ch] = level;      // level before the mute of this window (DMA meters)
            if (_psgMuted[ch])
                level = 0;
            if (level > _psgPeak[ch])
                _psgPeak[ch] = Math.Min(1f, level);
        }
    }

    /// <summary>Highest level (0 to 1) of each channel since the previous call.</summary>
    public float[] ReadPsgLevels()
    {
        float[] levels = (float[])_psgPeak.Clone();
        Array.Clear(_psgPeak);
        return levels;
    }
}
