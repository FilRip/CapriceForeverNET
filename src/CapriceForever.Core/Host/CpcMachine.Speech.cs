// CapriceForever.Core - Speech synthesizers with the GI SP0256-AL2 chip (allophones): dk'tronics Speech Synthesizer
// and Amstrad SSA-1. Only one of the two is plugged at a time (MachineProfile.Speech).
//
// The CPC writes an allophone number (0 to 63) to the port of the interface and reads its status there:
// - dk'tronics: port &FBFE, read: bit 7 = LRQ (1 = busy, 0 = a new allophone can be written), the others at 1;
// - SSA-1: port &FBEE (only A10, A4 and A0 decoded: &FAEE, used by its RSX driver, is the same), read:
//   bit 7 = SBY (1 = silent, 0 = speaking), bit 6 = LRQ (1 = busy, 0 = ready), the others at 1.
// The chip has a one-allophone input latch: an allophone written while one is spoken waits there (LRQ = 1) and is
// taken when the current one ends; written while the chip is silent, it starts after a short load time.
// The time is that of the Z80 (cycles of the engine), so programs that poll the status run as on a real CPC,
// at any speed of the emulation.
//
// The sound is that of JavaCPC (Markus Hohmann, jemu.core.device.speech): one recorded WAV per allophone, a set
// for each interface (wava: SSA-1, wavs: dk'tronics, as JavaCPC plays them). The allophones are played one after
// the other, mixed with the speaker in FlushAudio at the volume of Son > Mixage > Synthèse vocale; the length of
// each recording is also the time the chip spends on that allophone.
using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Names of the 64 allophones of the SP0256-AL2 (also the names of the recordings).</summary>
    public static readonly string[] Allophones =
    [
        "PA1", "PA2", "PA3", "PA4", "PA5", "OY", "AY", "EH", "KK3", "PP", "JH", "NN1", "IH", "TT2", "RR1", "AX",
        "MM", "TT1", "DH1", "IY", "EY", "DD1", "UW1", "AO", "AA", "YY2", "AE", "HH1", "BB1", "TH", "UH", "UW2",
        "AW", "DD2", "GG3", "VV", "GG1", "SH", "ZH", "RR2", "FF", "KK2", "KK1", "ZZ", "NG", "LL", "WW", "XR",
        "WH", "YY1", "CH", "ER1", "ER2", "OW", "DH2", "SS", "NN2", "HH2", "OR", "AR", "YR", "GG2", "EL", "BB2",
    ];

    const int SpeechLoadCycles = 400;              // allophone written while silent: 100 µs before it is spoken
    const int CyclesPerFrameUnit = 80000;          // NativeCPC->cycle_count counts down 4 MHz / 50 Hz

    /// <summary>Ports of a speech synthesizer are looked at by the engine (hook of tools/patches.py).</summary>
    internal static bool SpeechPortsActive;

    static short[][] _ssa1Sounds, _dkSounds;       // the recordings, at the speaker frequency

    SpeechSynthesizer _speech;
    long _speechFrameBase;                         // cycles of the Z80 before the current frame unit
    int _spoPlaying = -1;                          // allophone spoken (-1: silent)
    long _spoEnd;                                  // its end (cycles)
    int _spoLatch = -1;                            // allophone waiting in the input latch (-1: empty)
    long _spoLoadAt;                               // time the latch is taken when the chip is silent

    // audio: the allophones to play, one after the other
    readonly Queue<short[]> _spoQueue = new();
    short[] _spoSound;
    int _spoPos, _spoDelay;
    int _spoQueuedSamples;

    /// <summary>Speech synthesizer of the machine.</summary>
    public SpeechSynthesizer Speech => _speech;

    /// <summary>Allophones written since the start (tests, monitoring).</summary>
    public int SpokenAllophones { get; private set; }

    /// <summary>The chip is speaking (or has an allophone waiting).</summary>
    public bool SpeechBusy
    {
        get
        {
            SpeechUpdate(SpeechNow);
            return _spoPlaying >= 0 || _spoLatch >= 0;
        }
    }

    void SetupSpeech()
    {
        _speech = _settings.Speech;
        SpeechPortsActive = _speech != SpeechSynthesizer.None;
        if (_speech != SpeechSynthesizer.None)
            LoadSpeechSounds();
        SpeechReset();
    }

    void SpeechReset()
    {
        _spoPlaying = _spoLatch = -1;
        _spoQueue.Clear();
        _spoSound = null;
        _spoQueuedSamples = 0;
    }

    /// <summary>After a piece of execution of the engine: a new frame unit of the cycle counter.</summary>
    void SpeechAfterExecute(uint code)
    {
        if ((code & Native.EC_CYCLE_COUNT) != 0)
            _speechFrameBase += CyclesPerFrameUnit;
    }

    long SpeechNow => NativeCPC == null ? 0 : _speechFrameBase + (CyclesPerFrameUnit - NativeCPC->cycle_count);

    short[] SpeechSound(int allophone)
    {
        short[][] set = _speech == SpeechSynthesizer.Ssa1 ? _ssa1Sounds : _dkSounds;
        return set?[allophone & 63] ?? _ssa1Sounds?[allophone & 63] ?? new short[1];
    }

    long SpeechCycles(int allophone) => Math.Max(1, (long)SpeechSound(allophone).Length * 4_000_000 / AudioFrequency);

    /// <summary>The chip up to <paramref name="now"/>: end of the allophones, the latch taken.</summary>
    void SpeechUpdate(long now)
    {
        for (int guard = 0; guard < 8; guard++)
        {
            if (_spoPlaying >= 0)
            {
                if (now < _spoEnd)
                    return;
                long end = _spoEnd;
                _spoPlaying = -1;
                if (_spoLatch >= 0)
                {
                    Start(_spoLatch, end);
                    _spoLatch = -1;
                }
            }
            else if (_spoLatch >= 0 && now >= _spoLoadAt)
            {
                Start(_spoLatch, _spoLoadAt);
                _spoLatch = -1;
            }
            else
                return;
        }

        void Start(int allophone, long at)
        {
            _spoPlaying = allophone;
            _spoEnd = at + SpeechCycles(allophone);
        }
    }

    bool IsSpeechPort(ushort port) => _speech switch
    {
        SpeechSynthesizer.DkTronics => port == 0xFBFE,
        SpeechSynthesizer.Ssa1 => (port & 0xFC00) == 0xF800 && (port & 0x0011) == 0,
        _ => false,
    };

    /// <summary>Read of a port (hook in z80_IN_handler): the status of the chip.</summary>
    internal static void OnSpeechIn(ushort port, byte* value, byte* update)
    {
        CpcMachine m = _running;
        if (m == null || !m.IsSpeechPort(port))
            return;
        m.SpeechUpdate(m.SpeechNow);
        bool lrq = m._spoLatch >= 0;                          // busy: the latch is full
        bool standby = m._spoPlaying < 0 && m._spoLatch < 0;
        byte status = m._speech == SpeechSynthesizer.Ssa1
            ? (byte)(0x3F | (standby ? 0x80 : 0) | (lrq ? 0x40 : 0))
            : (byte)(0x7F | (lrq ? 0x80 : 0));
        *value &= status;
        (*update)++;
    }

    /// <summary>Write to a port (hook in z80_OUT_handler): an allophone.</summary>
    internal static void OnSpeechOut(ushort port, byte value)
    {
        CpcMachine m = _running;
        if (m == null || !m.IsSpeechPort(port))
            return;
        long now = m.SpeechNow;
        m.SpeechUpdate(now);
        int allophone = value & 63;
        if (m._spoPlaying < 0 && m._spoLatch < 0)
            m._spoLoadAt = now + SpeechLoadCycles;
        m._spoLatch = allophone;                              // a write while busy replaces the waiting one
        m.SpokenAllophones++;
        m.QueueSpeechSound(m.SpeechSound(allophone));
    }

    void QueueSpeechSound(short[] sound)
    {
        if (!AudioEnabled || _mixVolume[(int)SoundSource.Speech] <= 0)
            return;
        if (_spoQueuedSamples > AudioFrequency * 4)
            return;  // far behind (fast emulation): dropped
        if (_spoSound == null)
        {
            _spoSound = sound;
            _spoPos = 0;
            _spoDelay = (int)(NativeCPC->PSG->FilledBufferSize / 4);   // starts at this sample of the buffer
        }
        else
            _spoQueue.Enqueue(sound);
        _spoQueuedSamples += sound.Length;
    }

    bool SpeechSoundActive => _spoSound != null;

    /// <summary>Sample <paramref name="i"/> of the buffer (called for each sample, in order).</summary>
    int SpeechSample(int i)
    {
        if (_spoSound == null || i < _spoDelay)
            return 0;
        int s = _spoSound[_spoPos++];
        _spoQueuedSamples--;
        if (_spoPos >= _spoSound.Length)
        {
            _spoSound = _spoQueue.Count > 0 ? _spoQueue.Dequeue() : null;
            _spoPos = 0;
        }
        return (int)(s / 2 * _mixVolume[(int)SoundSource.Speech]);    // full scale recordings: half level, as the TMPI
    }

    void EndSpeechSound() => _spoDelay = 0;

    static void LoadSpeechSounds()
    {
        if (_ssa1Sounds != null)
            return;
        short[][] ssa1 = new short[64][];
        short[][] dk = new short[64][];
        for (int i = 0; i < 64; i++)
        {
            string name = Allophones[i].ToLowerInvariant() + ".wav";
            ssa1[i] = TryLoadSound("Speech.SSA1." + name);
            dk[i] = TryLoadSound("Speech.DKTronics." + name) ?? ssa1[i];    // no GG1 in the dk'tronics set
        }
        _ssa1Sounds = ssa1;
        _dkSounds = dk;
    }

    static short[] TryLoadSound(string name)
    {
        if (typeof(CpcMachine).Assembly.GetManifestResourceInfo(name) == null)
            return null;
        return LoadSound(name);
    }
}
