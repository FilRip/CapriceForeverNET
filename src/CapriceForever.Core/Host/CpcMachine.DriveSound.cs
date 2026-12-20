// CapriceForever.Core - Noises of the disk drive (Son > Mixage > Lecteur), for every machine that has a floppy
// drive (CPC 664 and 6128, CPC 464 with the DDI-1 / FD-1, CPC+):
// - the motor: SOUND_FDC_MOTOR_6128.wav lasts 200 ms, i.e. one turn of the disk at 300 rpm. It is played in a
//   loop while the motor turns (port &FA7E bit 0), rising during the 300 ms of the start and falling at the stop;
// - the head: SOUND_FDC_HEAD_6128.wav (12 ms) is the "clac" of the head moving by one track. It is played at
//   each step of the FDC (fdc_head_step, hook put by tools/patches.py), at the very sample where it happens:
//   a seek over several tracks gives the "brrrt" of the real drive, a reading track after track its "tac... tac".
// - the tape relay: SOUND_K7_RELAY_464.wav (7 ms) is the "clac" of the relay of the tape motor (PPI port C bit 4)
//   when the CPC starts the tape, to read or to write (volume of Mixage > Cassette). The bit is looked at after
//   each piece of execution of the engine, the click is placed at the sample reached then.
// The noises are mixed with the speaker in FlushAudio; nothing is heard at maximum speed (no sound at all then).
using System;
using System.Collections.Generic;
using System.IO;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Machine whose frame is running on this thread (target of the hooks of the engine).</summary>
    [ThreadStatic] static CpcMachine _running;

    static short[] _motorSound, _headSound, _relaySound;   // mono, at AudioFrequency
    readonly List<int> _relayClicks = [];   // relay clicks being played: position in the relay sound
    bool _tapeRelayOn;

    /// <summary>After a piece of execution: the tape relay closes (motor started) -> its click.</summary>
    void CheckTapeRelay()
    {
        bool on = (NativeCPC->PPI->portC & 0x10) != 0;
        if (on && !_tapeRelayOn && _mixVolume[(int)SoundSource.Tape] > 0 && _relayClicks.Count < 8 && AudioEnabled)
            _relayClicks.Add(-(int)(NativeCPC->PSG->FilledBufferSize / 4));
        _tapeRelayOn = on;
    }

    const int MotorStartSamples = AudioFrequency * 300 / 1000;   // FDC_MOTOR_START_DELAY_MS
    const int MotorStopSamples = AudioFrequency * 150 / 1000;

    readonly List<int> _headSteps = [];     // samples of the current buffer where the head stepped
    readonly List<int> _headClicks = [];    // clicks being played: position in the head sound
    float _motorGain, _motorTarget;
    int _motorPos;

    /// <summary>Step of the FDC head by one track (hook in fdc_head_step): position of the "clac" in the sound.</summary>
    internal static void OnFdcHeadStep()
    {
        CpcMachine m = _running;
        if (m == null || m.NativeCPC == null || m._headSteps.Count >= 64)
            return;
        m._headSteps.Add((int)(m.NativeCPC->PSG->FilledBufferSize / 4));
    }

    /// <summary>The motor turns (starting, ready, or stopping: the disk still turns).</summary>
    public bool DriveMotorOn => NativeCPC != null && NativeCPC->FDC->motor_state != Native.FDC_MOTOR_STOPPED;

    void UpdateDriveMotor()
    {
        if (NativeCPC == null)
            return;
        uint state = NativeCPC->FDC->motor_state;
        _motorTarget = state == Native.FDC_MOTOR_STARTING || state == Native.FDC_MOTOR_READY ? 1f : 0f;
    }

    /// <summary>Something of the drive is to be heard in the current buffer.</summary>
    bool DriveSoundActive
    {
        get
        {
            if (_mixVolume[(int)SoundSource.Drive] <= 0)
            {
                _headClicks.Clear();
                _headSteps.Clear();
                _motorGain = 0;
                _motorTarget = 0;
            }
            if (_motorTarget == 0 && _motorGain == 0 && _headSteps.Count == 0 && _headClicks.Count == 0 && _relayClicks.Count == 0)
                return false;
            LoadDriveSounds();
            // the steps of this buffer: a click starting at their sample (negative position = not yet)
            foreach (int p in _headSteps)
                _headClicks.Add(-p);
            _headSteps.Clear();
            return true;
        }
    }

    /// <summary>Sample <paramref name="i"/> of the buffer (mono, added to both channels).</summary>
    int DriveSoundSample(int i)
    {
        float s = 0;
        // motor: loop, gain going towards its target
        if (_motorGain != _motorTarget)
        {
            _motorGain = _motorGain < _motorTarget
                ? Math.Min(_motorTarget, _motorGain + 1f / MotorStartSamples)
                : Math.Max(_motorTarget, _motorGain - 1f / MotorStopSamples);
        }
        if (_motorGain > 0)
        {
            s += _motorSound[_motorPos] * _motorGain;
            if (++_motorPos >= _motorSound.Length)
                _motorPos = 0;
        }
        // head: the clicks being played (they may overlap with a fast step rate)
        for (int c = 0; c < _headClicks.Count; c++)
        {
            int idx = _headClicks[c] + i;
            if (idx >= 0 && idx < _headSound.Length)
                s += _headSound[idx];
        }
        s *= _mixVolume[(int)SoundSource.Drive];
        // tape relay
        for (int c = 0; c < _relayClicks.Count; c++)
        {
            int idx = _relayClicks[c] + i;
            if (idx >= 0 && idx < _relaySound.Length)
                s += _relaySound[idx] * _mixVolume[(int)SoundSource.Tape];
        }
        return (int)s;
    }

    /// <summary>End of the buffer of <paramref name="frames"/> samples: the clicks go on in the next one.</summary>
    void EndDriveSound(int frames)
    {
        for (int c = _relayClicks.Count - 1; c >= 0; c--)
        {
            int pos = _relayClicks[c] + frames;
            if (pos >= _relaySound.Length)
                _relayClicks.RemoveAt(c);
            else
                _relayClicks[c] = pos;
        }
        for (int c = _headClicks.Count - 1; c >= 0; c--)
        {
            int pos = _headClicks[c] + frames;
            if (pos >= _headSound.Length)
                _headClicks.RemoveAt(c);
            else
                _headClicks[c] = pos;
        }
    }

    static void LoadDriveSounds()
    {
        if (_motorSound != null)
            return;
        _headSound = LoadSound("Sounds.SOUND_FDC_HEAD_6128.wav");
        _motorSound = LoadSound("Sounds.SOUND_FDC_MOTOR_6128.wav");
        _relaySound = LoadSound("Sounds.SOUND_K7_RELAY_464.wav");
    }

    /// <summary>A PCM WAV of the resources, in mono at the speaker frequency (linear interpolation).</summary>
    static short[] LoadSound(string name)
    {
        using Stream stream = typeof(CpcMachine).Assembly.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException(name);
        using BinaryReader r = new(stream);
        r.ReadBytes(12);                                   // RIFF size WAVE
        int channels = 1, rate = AudioFrequency, bits = 16;
        short[] mono = null;
        while (stream.Position + 8 <= stream.Length)
        {
            string id = new(r.ReadChars(4));
            int size = r.ReadInt32();
            long next = stream.Position + size + (size & 1);
            if (id == "fmt ")
            {
                r.ReadInt16();
                channels = r.ReadInt16();
                rate = r.ReadInt32();
                r.ReadInt32();
                r.ReadInt16();
                bits = r.ReadInt16();
            }
            else if (id == "data")
            {
                int bytesPerFrame = channels * bits / 8;
                int n = size / bytesPerFrame;
                mono = new short[n];
                for (int i = 0; i < n; i++)
                {
                    int sum = 0;
                    for (int c = 0; c < channels; c++)
                        sum += bits == 16 ? r.ReadInt16() : (r.ReadByte() - 128) << 8;
                    mono[i] = (short)(sum / channels);
                }
            }
            stream.Position = next;
        }
        if (mono == null || mono.Length == 0)
            return new short[1];
        if (rate == AudioFrequency)
            return mono;
        int count = (int)((long)mono.Length * AudioFrequency / rate);
        short[] res = new short[Math.Max(1, count)];
        for (int i = 0; i < res.Length; i++)
        {
            double pos = (double)i * rate / AudioFrequency;
            int a = (int)pos;
            double f = pos - a;
            int b = Math.Min(a + 1, mono.Length - 1);
            res[i] = (short)(mono[Math.Min(a, mono.Length - 1)] * (1 - f) + mono[b] * f);
        }
        return res;
    }
}
