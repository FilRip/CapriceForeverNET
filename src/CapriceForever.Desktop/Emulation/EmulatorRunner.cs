// Runs the emulated CPC on a background thread at 50 frames per second.
// Pacing: the audio queue when sound is available (no drift between image and sound),
// otherwise a 20 ms clock.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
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
    public bool AudioAvailable => _audio != null;
    public bool Muted { get; set; }
    public double Speed { get; private set; }
    /// <summary>Cartridge file of the running CPC+ (null otherwise).</summary>
    public string CartridgePath => _machine?.CartridgePath;

    /// <summary>Raised (on the emulation thread) when a new image is available.</summary>
    public event Action FrameReady;
    /// <summary>Raised (on the emulation thread) when the machine could not start.</summary>
    public event Action<Exception> Error;

    public void Start(CpcSettings settings)
    {
        _audio = OpenALAudioOutput.TryCreate(CpcMachine.AudioFrequency);
        _pendingSettings = settings;
        _thread = new Thread(Run) { IsBackground = true, Name = "CPC emulation" };
        _thread.Start();
    }

    CpcSettings _pendingSettings;

    /// <summary>Executes an action on the emulation thread, between two frames.</summary>
    public void Post(Action<CpcMachine> action) => _commands.Enqueue(action);

    /// <summary>Executes a function on the emulation thread and returns its result
    /// (default value when no machine is running).</summary>
    public System.Threading.Tasks.Task<T> InvokeAsync<T>(Func<CpcMachine, T> func)
    {
        var tcs = new System.Threading.Tasks.TaskCompletionSource<T>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        if (_thread == null || !_thread.IsAlive) { tcs.SetResult(default); return tcs.Task; }
        _commands.Enqueue(m =>
        {
            try { tcs.SetResult(func(m)); }
            catch (Exception ex) { tcs.SetException(ex); }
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

    void CreateMachine(CpcSettings settings)
    {
        _machine?.Dispose();
        _machine = null;
        _audio?.Stop();
        var m = new CpcMachine(settings);
        uint err = m.Start();
        if (err != 0) throw new InvalidOperationException($"Le moteur n'a pas démarré (code 0x{err:X8})");
        m.AudioOutput = OnAudio;
        m.AudioEnabled = _audio != null || _recorder != null;
        _machine = m;
        try { MachineCreated?.Invoke(m); MachineStarted?.Invoke(m); }
        catch (Exception ex) { Error?.Invoke(ex); }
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
    public void PublishNow() { if (_machine != null) PublishFrame(); }

    short[] _out = Array.Empty<short>();
    double _dcInL, _dcInR, _dcOutL, _dcOutR;

    /// <summary>Amplification of the CPC sound (1 = level of the original Caprice Forever).</summary>
    public double Gain { get; set; } = 2.0;

    /// <summary>Maximum speed (no waiting for the clock or the sound card, sound off).</summary>
    public bool Turbo { get; set; }

    /// <summary>Automatic maximum speed while the disk drive is working.</summary>
    public bool AutoTurboDisk { get; set; }
    /// <summary>Automatic maximum speed while a tape is loading.</summary>
    public bool AutoTurboTape { get; set; }
    /// <summary>True while the automatic turbo is running.</summary>
    public bool AutoTurboActive { get; private set; }

    bool FastMode => Turbo || AutoTurboActive;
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
            var r = _recorder;
            _recorder = null;
            if (r == null) return TimeSpan.Zero;
            var d = r.Duration;
            r.Dispose();
            m.AudioEnabled = _audio != null;
            return d;
        });
    }

    void OnAudio(ReadOnlySpan<short> samples)
    {
        if ((_audio == null && _recorder == null) || FastMode) return;
        if (_out.Length != samples.Length) _out = new short[samples.Length];
        // The PSG levels are always positive: remove the DC offset (first order high-pass
        // filter at ~10 Hz, like the capacitor of the CPC audio output), then amplify.
        const double R = 0.999;
        double gain = Gain;
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            double l = samples[i], r = samples[i + 1];
            _dcOutL = l - _dcInL + R * _dcOutL; _dcInL = l;
            _dcOutR = r - _dcInR + R * _dcOutR; _dcInR = r;
            _out[i] = Clip(_dcOutL * gain);
            _out[i + 1] = Clip(_dcOutR * gain);
        }
        // the recording keeps the sound even when the loudspeakers are muted
        try { _recorder?.Write(_out); }
        catch (Exception ex) { _recorder?.Dispose(); _recorder = null; Error?.Invoke(ex); }
        if (_audio == null) return;
        if (Muted) Array.Clear(_out);
        _audio.Submit(_out);
    }

    static short Clip(double v) => v > 32767 ? (short)32767 : v < -32768 ? (short)-32768 : (short)v;

    void Run()
    {
        var clock = Stopwatch.StartNew();
        double nextFrame = 0;
        var speedClock = Stopwatch.StartNew();
        int speedFrames = 0;
        while (!_stop)
        {
            try
            {
                var s = Interlocked.Exchange(ref _pendingSettings, null);
                if (s != null)
                {
                    CreateMachine(s);
                    nextFrame = clock.Elapsed.TotalMilliseconds;
                    var then = Interlocked.Exchange(ref _pendingThen, null);
                    try { then?.Invoke(_machine); }
                    catch (Exception ex) { Error?.Invoke(ex); }
                }
                while (_commands.TryDequeue(out var cmd))
                {
                    if (_machine == null) continue;
                    try { cmd(_machine); }
                    catch (Exception ex) { Error?.Invoke(ex); }
                }

                if (_machine == null || Paused)
                {
                    Thread.Sleep(10);
                    nextFrame = clock.Elapsed.TotalMilliseconds;
                    continue;
                }

                InputUpdate?.Invoke(_machine);

                // Automatic turbo while loading (disk drive working, tape playing)
                bool disk = _machine.UpdateDiskActivity();
                // Tape: some games leave the motor on after loading. A key or joystick pressed by the player
                // while the tape turns stops the automatic turbo until the motor is started again.
                bool tapeMotor = _machine.IsTapeMotorOn;
                if (tapeMotor && !_tapeMotorWasOn) _tapeTurboSuspended = false;
                _tapeMotorWasOn = tapeMotor;
                bool keys = !_machine.IsAutoTyping && _machine.AnyKeyPressed;
                if (keys && !_keysWerePressed && tapeMotor) _tapeTurboSuspended = true;
                _keysWerePressed = keys;
                AutoTurboActive = (AutoTurboDisk && disk) || (AutoTurboTape && !_tapeTurboSuspended && _machine.IsTapeLoading);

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
                    if (_machine.BreakpointHit) { OnBreakpointHit(); continue; }
                    // screen refreshed 25 times per second at most: the interface stays responsive
                    if (now - _lastFastPublish >= 40) { _lastFastPublish = now; PublishFrame(); }
                    CountSpeed(speedClock, ref speedFrames);
                    continue;
                }
                bool audioStarving = _audio != null && _audio.Queued < 2;
                if (now < nextFrame && !audioStarving)
                {
                    Thread.Sleep(Math.Max(0, (int)(nextFrame - now) - 1));
                    while (clock.Elapsed.TotalMilliseconds < nextFrame) Thread.SpinWait(50);
                }
                nextFrame = Math.Max(nextFrame + 1000.0 / FrameRate, clock.Elapsed.TotalMilliseconds - 100);
                // ... and the sound card: keep 2 to 4 frames of sound in advance
                if (_audio != null)
                {
                    var wait = Stopwatch.StartNew();
                    while (!_stop && _audio.Queued >= 4)
                    {
                        // safety: a source that does not play any more is restarted instead of waited for
                        if (!_audio.IsPlaying || wait.ElapsedMilliseconds > 200) { _audio.Stop(); break; }
                        Thread.Sleep(2);
                    }
                }

                _machine.RunFrame();
                if (_machine.BreakpointHit) { OnBreakpointHit(); continue; }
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
        _machine?.Dispose();
        _audio?.Dispose();
    }
}
