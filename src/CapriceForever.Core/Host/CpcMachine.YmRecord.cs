// CapriceForever.Core - Son > Enregistrer le son dans un fichier YM: the registers of the PSG (AY-3-8912) at each
// frame (50 Hz), for the players of YM files (StSound, Ay_Emul, ZXTune...).
//
// At the end of each frame, the 14 registers of the PSG are noted. Register 13 (shape of the envelope) restarts the
// envelope each time it is written: it is noted only for the frames where the CPC wrote it, &FF otherwise (the
// convention of the YM files). The writes are seen by the hook put in audio_set_AY_Register by tools/patches.py.
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>A YM recording runs in one machine at least: the hook of the engine is called.</summary>
    internal static bool YmHookActive => _ymRecordings > 0;
    static int _ymRecordings;

    List<byte[]> _ymFrames;          // null: no recording
    bool _ymEnvelopeWritten;

    /// <summary>A YM recording runs.</summary>
    public bool YmRecording => _ymFrames != null;

    /// <summary>Frames recorded (50 per second).</summary>
    public int YmFrameCount => _ymFrames?.Count ?? 0;

    /// <summary>
    /// Starts the recording of the registers of the PSG (one frame after another), after the frames of
    /// <paramref name="previous"/> when given (the recording of the machine replaced, that goes on).
    /// </summary>
    public void StartYmRecording(List<byte[]> previous = null)
    {
        if (_ymFrames == null)
            System.Threading.Interlocked.Increment(ref _ymRecordings);
        _ymFrames = previous ?? [];
        _ymEnvelopeWritten = true;      // the shape of the envelope at the start
    }

    /// <summary>Stops the recording: the frames recorded, 16 registers each (null: no recording).</summary>
    public List<byte[]> StopYmRecording()
    {
        List<byte[]> frames = _ymFrames;
        if (frames != null)
            System.Threading.Interlocked.Decrement(ref _ymRecordings);
        _ymFrames = null;
        return frames;
    }

    /// <summary>A register of a PSG written (hook): register 13 of the PSG of the CPC, for this frame.</summary>
    internal static void OnAyRegisterWrite(tPSG* psg, uint register)
    {
        CpcMachine m = _running;
        if (register == 13 && m != null && m._ymFrames != null && m.NativeCPC != null && psg == m.NativeCPC->PSG)
            m._ymEnvelopeWritten = true;
    }

    /// <summary>End of a frame: its registers.</summary>
    void TickYmRecording()
    {
        if (_ymFrames == null || NativeCPC == null)
            return;
        byte[] r = new byte[16];
        tPSG* psg = NativeCPC->PSG;
        for (int i = 0; i < 13; i++)
            r[i] = psg->RegisterAY.Index[i];
        // the volumes: bit 4 (the envelope instead of the volume) is kept by the engine apart (Envelope_EnX = 0)
        if (psg->Envelope_EnA == 0)
            r[8] |= 0x10;
        if (psg->Envelope_EnB == 0)
            r[9] |= 0x10;
        if (psg->Envelope_EnC == 0)
            r[10] |= 0x10;
        r[13] = _ymEnvelopeWritten ? psg->RegisterAY.Index[13] : (byte)0xFF;
        _ymEnvelopeWritten = false;
        _ymFrames.Add(r);
    }
}
