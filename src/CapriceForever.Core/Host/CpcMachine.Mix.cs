// CapriceForever.Core - Volume of each sound source (Son > Mixage): speaker (PSG), tape (loading noise),
// speech (Techni-Musique, dk'tronics, SSA-1), Digiblaster, PlayCity, disk drive noises. 1 = level of origin.
using System;
using System.Runtime.InteropServices;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    readonly float[] _mixVolume = [1, 1, 1, 1, 1, 1];
    int[] _speakerLevels;      // level tables of origin of the PSG (A L/R, B L/R, C L/R: 6 x 32)
    int _tapeLevel = -1;       // level of origin of the tape noise

    public float GetVolume(SoundSource source) => _mixVolume[(int)source];

    /// <summary>Volume of a source, from 0 (silent) to 2 (twice the level of origin).</summary>
    public void SetVolume(SoundSource source, float volume)
    {
        _mixVolume[(int)source] = Math.Clamp(volume, 0f, 4f);
        tPSG* psg = NativeCPC->PSG;
        if (source == SoundSource.Speaker)
        {
            // the PSG voices: the level tables are scaled (the PSG window mutes by pointing elsewhere)
            if (_levelAL == null)
            {
                _levelAL = psg->Level_AL;
                _levelAR = psg->Level_AR;
                _levelBL = psg->Level_BL;
                _levelBR = psg->Level_BR;
                _levelCL = psg->Level_CL;
                _levelCR = psg->Level_CR;
            }
            int*[] tables = [_levelAL, _levelAR, _levelBL, _levelBR, _levelCL, _levelCR];
            if (_speakerLevels == null)
            {
                _speakerLevels = new int[6 * 32];
                for (int t = 0; t < 6; t++)
                    Marshal.Copy((nint)tables[t], _speakerLevels, t * 32, 32);
            }
            float v = _mixVolume[0];
            for (int t = 0; t < 6; t++)
                for (int i = 0; i < 32; i++)
                    tables[t][i] = (int)Math.Round(_speakerLevels[t * 32 + i] * v);
        }
        else if (source == SoundSource.Tape)
        {
            if (_tapeLevel < 0)
                _tapeLevel = psg->LevelTape;
            psg->LevelTape = (int)Math.Round(_tapeLevel * _mixVolume[1]);
        }
        // speech, Digiblaster, PlayCity and disk drive: in FlushAudio
    }
}
