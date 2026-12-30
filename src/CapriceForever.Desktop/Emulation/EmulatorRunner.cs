// Runs the emulated CPC on a background thread at 50 frames per second.
// Pacing: the audio queue when sound is available (no drift between image and sound),
// otherwise a 20 ms clock.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Audio;

namespace CapriceForever.Desktop.Emulation;

public sealed unsafe class EmulatorRunner : IDisposable
{
    public const int FrameRate = 50;

    readonly ConcurrentQueue<Action<CpcMachine>> _commands = new();
    readonly object _screenLock = new();
    readonly uint[] _screen = new uint[CpcMachine.VisibleWidth * CpcMachine.VisibleHeight];
    Thread _thread;
    volatile bool _stop;
    CpcMachine _machine;
    OpenALAudioOutput _audio;

    public bool Paused { get; set; }
    /// <summary>Drive light of the running machine (CpcMachine.DiskLed): 0 off, 1 A, 2 B, +4 writing.</summary>
    public int DiskLed => _machine?.DiskLed ?? 0;
    public bool AudioAvailable => _audio != null;
    public bool Muted { get; set; }
    public double Speed { get; private set; }
    /// <summary>Cartridge file of the running CPC+ (null otherwise).</summary>
    public string CartridgePath => _machine?.CartridgePath;
    /// <summary>Storage cards of the running machine (read for the status bar).</summary>
    public bool HasXMem => _machine?.HasXMem == true;
    public bool HasXMass => _machine?.HasXMass == true;
    public bool HasAlbireo => _machine?.HasAlbireo == true;
    public bool HasHd20 => _machine?.HasHd20 == true;
    /// <summary>HD20: 0 idle, 1 reading, 2 writing.</summary>
    public int Hd20Activity => _machine?.Hd20Activity ?? 0;
    public bool HasM4 => _machine?.HasM4 == true;
    /// <summary>|CTR of the M4 Board: the cartridge to start, given once (null: none).</summary>
    public string TakeM4CartridgeRequest() => _machine?.TakeM4CartridgeRequest();
    /// <summary>X-Mass: 0 idle, 1 reading, 2 writing.</summary>
    public int XMassActivity => _machine?.XMassActivity ?? 0;
    /// <summary>Auto-type in progress (text of the clipboard, command line) and characters left.</summary>
    public bool IsAutoTyping => _machine?.IsAutoTyping == true;
    public int AutoTypeRemaining => _machine?.AutoTypeRemaining ?? 0;

    /// <summary>Raised (on the emulation thread) when a new image is available.</summary>
    public event Action FrameReady;
    /// <summary>Raised (on the emulation thread) when the machine could not start.</summary>
    public event Action<Exception> Error;

    public void Start(CpcSettings settings, Action<CpcMachine> then = null)
    {
        _pendingThen = then;
        _audio = OpenALAudioOutput.TryCreate(CpcMachine.AudioFrequency, AudioDevice);
        _pendingSettings = settings;
        _thread = new Thread(Run) { IsBackground = true, Name = "CPC emulation" };
        _thread.Start();
    }

    CpcSettings _pendingSettings;

    /// <summary>Audio output chosen (name given by OpenALAudioOutput.ListDevices); null = default output of the system.</summary>
    public string AudioDevice { get; set; }

    /// <summary>Name of the audio output in use (null without sound).</summary>
    public string AudioDeviceName => _audio?.DeviceName;

    /// <summary>
    /// Changes the audio output (null = default of the system): the sound goes on through the new output, with the
    /// same volume. Done on the emulation thread, between two frames.
    /// </summary>
    public void SetAudioDevice(string name)
    {
        AudioDevice = name;
        _commands.Enqueue(m =>
        {
            float volume = _audio?.Volume ?? 1f;
            _audio?.Dispose();
            _audio = OpenALAudioOutput.TryCreate(CpcMachine.AudioFrequency, name);
            if (_audio != null)
                _audio.Volume = volume;
            if (m != null)
                m.AudioEnabled = _audio != null || _recorder != null || _video != null;
        });
    }

    /// <summary>Executes an action on the emulation thread, between two frames.</summary>
    public void Post(Action<CpcMachine> action) => _commands.Enqueue(action);

    /// <summary>Executes a function on the emulation thread and returns its result
    /// (default value when no machine is running).</summary>
    public System.Threading.Tasks.Task<T> InvokeAsync<T>(Func<CpcMachine, T> func)
    {
        System.Threading.Tasks.TaskCompletionSource<T> tcs = new(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        if (_thread == null || !_thread.IsAlive)
        {
            tcs.SetResult(default);
            return tcs.Task;
        }
        _commands.Enqueue(m =>
        {
            try
            {
                tcs.SetResult(func(m));
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        // no machine: the command is dropped, answer default after a while
        System.Threading.Tasks.Task.Delay(3000).ContinueWith(_ => tcs.TrySetResult(default));
        return tcs.Task;
    }

    /// <summary>Restarts the emulator with another machine configuration, then runs <paramref name="then"/>.</summary>
    public void Restart(CpcSettings settings, Action<CpcMachine> then = null)
    {
        _pendingThen = then;
        _pendingSettings = settings;
    }

    Action<CpcMachine> _pendingThen;

    /// <summary>Copies the last image (visible area, 0x00RRGGBB) into <paramref name="dst"/>.</summary>
    public void CopyScreen(uint* dst, int dstStrideBytes)
    {
        lock (_screenLock)
        {
            fixed (uint* src = _screen)
            {
                for (int y = 0; y < CpcMachine.VisibleHeight; y++)
                    Buffer.MemoryCopy(src + y * CpcMachine.VisibleWidth, (byte*)dst + y * dstStrideBytes,
                        CpcMachine.VisibleWidth * 4, CpcMachine.VisibleWidth * 4);
            }
        }
    }

    /// <summary>Called on the emulation thread just before the machine is replaced (session being recorded...).</summary>
    public event Action<CpcMachine> MachineClosing;

    void CreateMachine(CpcSettings settings)
    {
        if (_machine != null)
        {
            try
            {
                MachineClosing?.Invoke(_machine);
            }
            catch (Exception ex)
            {
                Error?.Invoke(ex);
            }
        }
        List<byte[]> ym = _machine?.StopYmRecording();     // a YM recording goes on with the new machine
        _machine?.Dispose();
        _machine = null;
        _audio?.Stop();
        CpcMachine m = new(settings);
        if (ym != null)
            m.StartYmRecording(ym);
        uint err = m.Start();
        if (err != 0)
            throw new InvalidOperationException(Lang.F("EmulatorRunner.EngineDidNotStartCode0x", err));
        m.AudioOutput = OnAudio;
        m.AudioEnabled = _audio != null || _recorder != null || _video != null;
        _machine = m;
        try
        {
            MachineCreated?.Invoke(m);
            MachineStarted?.Invoke(m);
        }
        catch (Exception ex)
        {
            Error?.Invoke(ex);
        }
    }

    /// <summary>Called on the emulation thread after each machine creation (display settings...).</summary>
    public Action<CpcMachine> MachineCreated { get; set; }

    /// <summary>Debugger: called on the emulation thread after each machine creation (breakpoints...).</summary>
    public event Action<CpcMachine> MachineStarted;

    /// <summary>Debugger: the emulation stopped on a breakpoint (raised on the emulation thread).</summary>
    public event Action BreakpointReached;

    void OnBreakpointHit()
    {
        Paused = true;
        PublishFrame();
        BreakpointReached?.Invoke();
    }

    /// <summary>Shows the current (partly drawn) image: to call on the emulation thread (InvokeAsync).</summary>
    public void PublishNow()
    {
        if (_machine != null)
            PublishFrame();
    }

    short[] _out = [];
    double _dcInL, _dcInR, _dcOutL, _dcOutR;

    /// <summary>Volume of the sound card (1 = 100 %; audiovolume= of the scripts, up to 3 = 300 %).</summary>
    public float OutputVolume
    {
        get => _audio?.Volume ?? 1f;
        set
        {
            if (_audio != null)
                _audio.Volume = Math.Clamp(value, 0f, 3f);
        }
    }

    /// <summary>Amplification of the CPC sound (1 = level of the original Caprice Forever).</summary>
    public double Gain { get; set; } = 2.0;

    // ------------------------------------------------------------------ speed
    public const double MinSpeed = 0.05, MaxSpeed = 10.0;
    double _speedFactor = 1.0;

    /// <summary>
    /// Speed of the emulation (1 = the real CPC, 0.5 = half, 2 = twice). The sound follows: played faster or slower,
    /// so higher or lower, as a tape turning at another speed. The recordings (WAV, video) keep the CPC sound.
    /// </summary>
    public double SpeedFactor
    {
        get => _speedFactor;
        set => _speedFactor = Math.Clamp(value, MinSpeed, MaxSpeed);
    }

    WavRecorder.Resampler _speedResampler;
    double _speedResamplerFactor = 1.0;
    readonly System.Collections.Generic.List<short> _speedAudio = [];

    /// <summary>Sound for the sound card at the chosen speed: resampled (pitch), sent by blocks of about 20 ms.</summary>
    void SubmitAtSpeed(ReadOnlySpan<short> samples)
    {
        double f = _speedFactor;
        if (Math.Abs(f - 1.0) < 1e-6)
        {
            if (_speedAudio.Count > 0)
            {
                _audio.Submit(_speedAudio.ToArray());
                _speedAudio.Clear();
            }
            _audio.Submit(samples);
            return;
        }
        if (_speedResampler == null || _speedResamplerFactor != f)
        {
            _speedResampler = new WavRecorder.Resampler(CpcMachine.AudioFrequency, Math.Max(1000, (int)Math.Round(CpcMachine.AudioFrequency / f)));
            _speedResamplerFactor = f;
        }
        foreach (short v in _speedResampler.Process(samples))
            _speedAudio.Add(v);
        // the card queue is counted in blocks: blocks of one frame of real time (20 ms) whatever the speed
        int block = CpcMachine.AudioFrequency / FrameRate * 2;
        if (_speedAudio.Count >= block)
        {
            _audio.Submit(_speedAudio.ToArray());
            _speedAudio.Clear();
        }
    }

    /// <summary>Maximum speed (no waiting for the clock or the sound card, sound off).</summary>
    public bool Turbo { get; set; }

    /// <summary>Automatic maximum speed while the disk drive is working.</summary>
    public bool AutoTurboDisk { get; set; }
    /// <summary>Automatic maximum speed while a tape is loading.</summary>
    public bool AutoTurboTape { get; set; }
    /// <summary>True while the automatic turbo is running.</summary>
    public bool AutoTurboActive { get; private set; }

    /// <summary>No maximum speed (network game: the two machines go at the same speed), the automatic one neither.</summary>
    public bool NoFastMode { get; set; }

    bool FastMode => (Turbo && !NoFastMode) || AutoTurboActive;
    bool _tapeMotorWasOn, _tapeTurboSuspended, _keysWerePressed, _wasFast;
    double _lastFastPublish;

    WavRecorder _recorder;

    /// <summary>WAV recording in progress (null: none). Read on any thread.</summary>
    public WavRecorder Recorder => _recorder;

    /// <summary>Starts recording the sound in a WAV file (on the emulation thread). Throws if the file cannot be created.</summary>
    /// <param name="sampleRate">frequency of the file: 0 = that of the emulator (62500 Hz)</param>
    public System.Threading.Tasks.Task<int> StartRecording(string path, int sampleRate = 0)
    {
        return InvokeAsync(m =>
        {
            _recorder?.Dispose();
            _recorder = new WavRecorder(path, CpcMachine.AudioFrequency, sampleRate > 0 ? sampleRate : CpcMachine.AudioFrequency);
            m.AudioEnabled = true;            // the CPC sound is computed even without a sound card
            return 0;
        });
    }

    /// <summary>Stops the recording and closes the file. Returns its duration.</summary>
    public System.Threading.Tasks.Task<TimeSpan> StopRecording()
    {
        return InvokeAsync(m =>
        {
            WavRecorder r = _recorder;
            _recorder = null;
            if (r == null)
                return TimeSpan.Zero;
            TimeSpan d = r.Duration;
            r.Dispose();
            m.AudioEnabled = _audio != null || _video != null;
            return d;
        });
    }

    // ------------------------------------------------------------------ YM
    string _ymPath;

    /// <summary>File of the YM recording in progress (null: none). Read on any thread.</summary>
    public string YmPath => _ymPath;

    /// <summary>Duration of the YM recording in progress (50 frames per second).</summary>
    public TimeSpan YmDuration => TimeSpan.FromSeconds((_machine?.YmFrameCount ?? 0) / 50.0);

    /// <summary>
    /// Starts recording the registers of the PSG for a YM file (on the emulation thread). The file is made at once:
    /// throws if it cannot be created.
    /// </summary>
    public System.Threading.Tasks.Task<int> StartYmRecording(string path)
    {
        File.WriteAllBytes(path, []);
        return InvokeAsync(m =>
        {
            m.StartYmRecording();
            _ymPath = path;
            return 0;
        });
    }

    /// <summary>Stops the YM recording and writes the file. Returns its duration (null: none running).</summary>
    public System.Threading.Tasks.Task<TimeSpan?> StopYmRecording()
    {
        string path = _ymPath;
        return InvokeAsync(m =>
        {
            _ymPath = null;
            return m.StopYmRecording();
        }).ContinueWith(t =>
        {
            List<byte[]> frames = t.Result;
            if (frames == null || path == null)
                return (TimeSpan?)null;
            WriteYmFile(frames, path);
            return TimeSpan.FromSeconds(frames.Count / 50.0);
        }, System.Threading.Tasks.TaskScheduler.Default);
    }

    /// <summary>Writes the YM file of these frames (nothing when null).</summary>
    void WriteYmFile(List<byte[]> frames, string path = null)
    {
        path ??= _ymPath;
        if (frames == null || path == null)
            return;
        File.WriteAllBytes(path, YmFile.Build(frames, Path.GetFileNameWithoutExtension(path), "", "Caprice Forever .NET (Amstrad CPC)"));
    }

    // ------------------------------------------------------------------ video
    VideoRecorder _video;

    /// <summary>Video recording in progress (null: none). Read on any thread.</summary>
    public VideoRecorder Video => _video;

    /// <summary>The video recording stopped by itself (writing error): raised on the emulation thread.</summary>
    public event Action<VideoRecorder> VideoFailed;

    /// <summary>Starts recording a video (.avi built in, .mp4 with ffmpeg). Throws if the file cannot be created.</summary>
    public System.Threading.Tasks.Task<int> StartVideo(string path)
    {
        return InvokeAsync(m =>
        {
            _video?.Dispose();
            _video = null;
            _video = new VideoRecorder(path, CpcMachine.VisibleWidth, CpcMachine.VisibleHeight, CpcMachine.AudioFrequency);
            m.AudioEnabled = true;            // the CPC sound is computed even without a sound card
            return 0;
        });
    }

    /// <summary>Stops the video: the images still being encoded are written, the file is completed
    /// (for an MP4, ffmpeg puts the image and the sound together). Returns the recorder (Error set on failure).</summary>
    public System.Threading.Tasks.Task<VideoRecorder> StopVideo()
    {
        return InvokeAsync(m =>
        {
            VideoRecorder r = _video;
            _video = null;
            if (r != null)
                m.AudioEnabled = _audio != null || _recorder != null;
            return r;
        }).ContinueWith(t =>
        {
            t.Result?.Dispose();            // can take a while (end of the encoding)
            return t.Result;
        }, System.Threading.Tasks.TaskScheduler.Default);
    }

    /// <summary>Called on the emulation thread after each complete frame (scripts of Cheats > Scripts).</summary>
    public event Action<CpcMachine> FrameCompleted;

    /// <summary>After a complete frame: its image goes to the video, then the scripts run.</summary>
    void CaptureVideoFrame()
    {
        if (!_machine.BreakpointHit && FrameCompleted != null)
        {
            try
            {
                FrameCompleted(_machine);
            }
            catch (Exception ex)
            {
                Error?.Invoke(ex);
            }
        }
        VideoRecorder v = _video;
        if (v == null || _machine.BreakpointHit)
            return;
        v.AddFrame(_machine.ScreenBits + CpcMachine.VisibleY * CpcMachine.ScreenWidth, CpcMachine.ScreenWidth);
        if (v.Error != null)
        {
            _video = null;
            _machine.AudioEnabled = _audio != null || _recorder != null;
            System.Threading.Tasks.Task.Run(v.Dispose);
            VideoFailed?.Invoke(v);
        }
    }

    void OnAudio(ReadOnlySpan<short> samples)
    {
        bool fast = FastMode;
        // the video keeps the sound at maximum speed too (it plays at the real speed of the CPC)
        if ((_audio == null && _recorder == null && _video == null) || (fast && _video == null))
            return;
        if (_out.Length != samples.Length)
            _out = new short[samples.Length];
        // The PSG levels are always positive: remove the DC offset (first order high-pass
        // filter at ~10 Hz, like the capacitor of the CPC audio output), then amplify.
        const double R = 0.999;
        double gain = Gain;
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            double l = samples[i], r = samples[i + 1];
            _dcOutL = l - _dcInL + R * _dcOutL;
            _dcInL = l;
            _dcOutR = r - _dcInR + R * _dcOutR;
            _dcInR = r;
            _out[i] = Clip(_dcOutL * gain);
            _out[i + 1] = Clip(_dcOutR * gain);
        }
        // the recordings keep the sound even when the loudspeakers are muted
        _video?.AddAudio(_out);
        if (fast)
            return;
        try
        {
            _recorder?.Write(_out);
        }
        catch (Exception ex)
        {
            _recorder?.Dispose();
            _recorder = null;
            Error?.Invoke(ex);
        }
        if (_audio == null)
            return;
        if (Muted)
            Array.Clear(_out);
        SubmitAtSpeed(_out);
    }

    static short Clip(double v) => v > 32767 ? (short)32767 : v < -32768 ? (short)-32768 : (short)v;

    void Run()
    {
        Stopwatch clock = Stopwatch.StartNew();
        double nextFrame = 0;
        Stopwatch speedClock = Stopwatch.StartNew();
        int speedFrames = 0;
        while (!_stop)
        {
            try
            {
                CpcSettings s = Interlocked.Exchange(ref _pendingSettings, null);
                if (s != null)
                {
                    CreateMachine(s);
                    nextFrame = clock.Elapsed.TotalMilliseconds;
                    Action<CpcMachine> then = Interlocked.Exchange(ref _pendingThen, null);
                    try
                    {
                        then?.Invoke(_machine);
                    }
                    catch (Exception ex)
                    {
                        Error?.Invoke(ex);
                    }
                }
                while (_commands.TryDequeue(out Action<CpcMachine> cmd))
                {
                    if (_machine == null)
                        continue;
                    try
                    {
                        cmd(_machine);
                    }
                    catch (Exception ex)
                    {
                        Error?.Invoke(ex);
                    }
                }

                if (_machine == null || Paused)
                {
                    if (_machine != null && RewindDirection != 0)
                        RewindTick(clock);
                    else
                    {
                        StopRewindSound();
                        // stopped there: the image without the interference
                        if (_rewindNoisy && _machine != null)
                        {
                            _rewindNoisy = false;
                            _machine.RewindRedraw();
                            PublishFrame();
                        }
                        Thread.Sleep(10);
                    }
                    nextFrame = clock.Elapsed.TotalMilliseconds;
                    continue;
                }
                StopRewindSound();
                _rewindNoisy = false;

                InputUpdate?.Invoke(_machine);

                // Automatic turbo while loading (disk drive working, tape playing)
                bool disk = _machine.UpdateDiskActivity();
                // Tape: some games leave the motor on after loading. A key or joystick pressed by the player
                // while the tape turns stops the automatic turbo until the motor is started again.
                bool tapeMotor = _machine.IsTapeMotorOn;
                if (tapeMotor && !_tapeMotorWasOn)
                    _tapeTurboSuspended = false;
                _tapeMotorWasOn = tapeMotor;
                bool keys = !_machine.IsAutoTyping && _machine.AnyKeyPressed;
                if (keys && !_keysWerePressed && tapeMotor)
                    _tapeTurboSuspended = true;
                _keysWerePressed = keys;
                AutoTurboActive = !NoFastMode && ((AutoTurboDisk && disk) || (AutoTurboTape && !_tapeTurboSuspended && _machine.IsTapeLoading));

                // Pacing: the clock (never faster than real time) ...
                double now = clock.Elapsed.TotalMilliseconds;
                bool fast = FastMode;
                if (fast != _wasFast)
                {
                    // No sound is sent at maximum speed: the OpenAL source runs dry and stops, and a stopped
                    // source never gives its buffers back. Empty it when entering and leaving the fast mode,
                    // otherwise the wait for the sound card below never ends (frozen emulation).
                    _audio?.Stop();
                    _wasFast = fast;
                }
                if (fast)
                {
                    nextFrame = now;
                    _machine.RunFrame();
                    CaptureVideoFrame();
                    if (_machine.BreakpointHit)
                    {
                        OnBreakpointHit();
                        continue;
                    }
                    CaptureRewind();
                    // screen refreshed 25 times per second at most: the interface stays responsive
                    if (now - _lastFastPublish >= 40)
                    {
                        _lastFastPublish = now;
                        PublishFrame();
                    }
                    CountSpeed(speedClock, ref speedFrames);
                    continue;
                }
                bool audioStarving = _audio != null && _audio.Queued < 2;
                if (now < nextFrame && !audioStarving)
                {
                    Thread.Sleep(Math.Max(0, (int)(nextFrame - now) - 1));
                    while (clock.Elapsed.TotalMilliseconds < nextFrame)
                        Thread.SpinWait(50);
                }
                nextFrame = Math.Max(nextFrame + 1000.0 / (FrameRate * _speedFactor), clock.Elapsed.TotalMilliseconds - 100);
                // ... and the sound card: keep 2 to 4 frames of sound in advance
                if (_audio != null)
                {
                    Stopwatch wait = Stopwatch.StartNew();
                    while (!_stop && _audio.Queued >= 4)
                    {
                        // safety: a source that does not play any more is restarted instead of waited for
                        if (!_audio.IsPlaying || wait.ElapsedMilliseconds > 200)
                        {
                            _audio.Stop();
                            break;
                        }
                        Thread.Sleep(2);
                    }
                }

                _machine.RunFrame();
                CaptureVideoFrame();
                if (_machine.BreakpointHit)
                {
                    OnBreakpointHit();
                    continue;
                }
                CaptureRewind();
                PublishFrame();
                CountSpeed(speedClock, ref speedFrames);
            }
            catch (Exception ex)
            {
                _machine?.Dispose();
                _machine = null;
                Error?.Invoke(ex);
            }
        }
    }


    // ------------------------------------------------------------------ rewind (CpcMachine.Rewind.cs)
    /// <summary>The states are not kept (network game, session or video being recorded...): set by the interface.</summary>
    public volatile bool RewindBlocked;

    /// <summary>While paused: -1 goes back, 1 forward again, 0 stays (the keys held, set by the interface).</summary>
    public volatile int RewindDirection;

    /// <summary>Frames gone back from the last one kept (shown in the status bar).</summary>
    public int RewindFramesForward { get; private set; }
    /// <summary>Speed of the rewind now (frames by frame), 0 when it does not move.</summary>
    public double RewindSpeed { get; private set; }

    double _rewindNext, _rewindHeld, _rewindAccum;
    int _rewindLastDirection, _rewindTick;
    bool _rewindSounding, _rewindNoisy;
    short[] _rewindSamples;

    /// <summary>A tape is being recorded (no rewind then: its recording is not part of the states).</summary>
    public bool TapeRecording { get; private set; }

    void CaptureRewind()
    {
        TapeRecording = _machine.IsTapeRecording;
        if (RewindBlocked || TapeRecording)
        {
            if (_machine.RewindFramesBack > 0 || _machine.RewindFramesForward > 0)
                _machine.RewindClear();
        }
        else
            _machine.RewindCapture();
        RewindFramesForward = 0;
    }

    /// <summary>
    /// The debugger, paused (emulation thread: InvokeAsync): one state of the rewind back (-1) or forward (1)
    /// (CpcMachine.RewindStep), its image shown. True when the machine moved.
    /// </summary>
    public bool RewindStep(int direction)
    {
        if (_machine == null || RewindBlocked || TapeRecording || !_machine.RewindStep(direction))
            return false;
        RewindFramesForward = _machine.RewindFramesForward;
        PublishFrame();
        return true;
    }

    /// <summary>Frames kept before the position (seconds that can be gone back).</summary>
    public int RewindFramesBack => _machine?.RewindFramesBack ?? 0;

    /// <summary>
    /// A frame (20 ms) of rewind while paused: slowly at first, faster the longer the key is held (at most 6 frames
    /// by frame); the image drawn again with bands of interference, the sound of a tape rewinding.
    /// </summary>
    void RewindTick(Stopwatch clock)
    {
        double now = clock.Elapsed.TotalMilliseconds;
        int dir = RewindDirection;
        if (dir != _rewindLastDirection)
        {
            _rewindHeld = 0;
            _rewindAccum = 1;
            _rewindNext = now;
            _rewindLastDirection = dir;
        }
        if (now < _rewindNext)
        {
            Thread.Sleep(Math.Max(1, (int)(_rewindNext - now)));
            return;
        }
        _rewindNext = Math.Max(_rewindNext + 1000.0 / FrameRate, now - 40);
        _rewindHeld += 1.0 / FrameRate;
        // 0.5 frame by frame at first, twice faster each second held, at most 6
        double speed = Math.Min(6.0, 0.5 * Math.Pow(2, _rewindHeld));
        _rewindAccum += speed;
        int steps = (int)_rewindAccum;
        _rewindAccum -= steps;
        int moved = steps > 0 ? _machine.RewindMove(dir * steps) : 0;
        RewindFramesForward = _machine.RewindFramesForward;
        bool moving = moved != 0 || (steps == 0 && (dir < 0 ? _machine.RewindFramesBack > 0 : _machine.RewindFramesForward > 0));
        RewindSpeed = moving ? speed : 0;
        if (moved != 0)
        {
            _machine.DrawRewindNoise(++_rewindTick);
            _rewindNoisy = true;
            PublishFrame();
        }
        if (moving && _audio != null)
        {
            int n = CpcMachine.AudioFrequency / FrameRate * 2;
            if (_rewindSamples == null || _rewindSamples.Length != n)
                _rewindSamples = new short[n];
            _machine.RewindSound(_rewindSamples, speed);
            // never more than a few frames of sound in advance
            if (_audio.Queued < 4)
                _audio.Submit(_rewindSamples);
            _rewindSounding = true;
        }
        else
            StopRewindSound();
    }

    void StopRewindSound()
    {
        if (RewindDirection == 0)
        {
            RewindSpeed = 0;
            _rewindLastDirection = 0;
        }
        if (!_rewindSounding)
            return;
        _rewindSounding = false;
        _audio?.Stop();
    }

    /// <summary>Called on the emulation thread before each frame (joysticks).</summary>
    public event Action<CpcMachine> InputUpdate;

    void PublishFrame()
    {
        lock (_screenLock)
        {
            fixed (uint* dst = _screen)
            {
                uint* src = _machine.ScreenBits + CpcMachine.VisibleY * CpcMachine.ScreenWidth;
                for (int y = 0; y < CpcMachine.VisibleHeight; y++)
                    Buffer.MemoryCopy(src + y * CpcMachine.ScreenWidth, dst + y * CpcMachine.VisibleWidth,
                        CpcMachine.VisibleWidth * 4, CpcMachine.VisibleWidth * 4);
            }
        }
        FrameReady?.Invoke();
    }

    void CountSpeed(Stopwatch speedClock, ref int speedFrames)
    {
        speedFrames++;
        if (speedClock.ElapsedMilliseconds >= 1000)
        {
            Speed = speedFrames * 1000.0 / speedClock.ElapsedMilliseconds / FrameRate;
            speedFrames = 0;
            speedClock.Restart();
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(2000);
        _recorder?.Dispose();         // the WAV file gets its final size
        _recorder = null;
        _video?.Dispose();            // the video is completed
        _video = null;
        WriteYmFile(_machine?.StopYmRecording());   // the YM file with what was recorded
        _machine?.Dispose();
        _audio?.Dispose();
    }
}
