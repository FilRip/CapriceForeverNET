// CPC joysticks: game controllers (SDL2: XInput, DirectInput, Linux evdev, macOS)
// and the "keyboard as joystick" option. Called on the emulation thread before each frame.
//
// CPC joystick 1 = keyboard matrix line 9, joystick 2 = line 6 (shared with keys 6 5 R T G F):
//   bit 0 up, 1 down, 2 left, 3 right, 4 fire 2, 5 fire 1
using System;
using System.Collections.Generic;
using CapriceForever.Core.Host;
using Silk.NET.SDL;
// (iOS has a namespace GameController: the type of SDL is named apart)
using SdlGameController = Silk.NET.SDL.GameController;

namespace CapriceForever.Desktop.Input;

public sealed unsafe class JoystickInput : IDisposable
{
    public const int Up = 1, Down = 2, Left = 4, Right = 8, Fire1 = 16, Fire2 = 32; // Feu 1 = touche 76 ("X" en BASIC), feu 2 = 77 ("Z")
    static readonly int[] JoyLine = { 9, 6 };

    Sdl _sdl;
    bool _initDone, _available;
    readonly List<nint> _controllers = new(); // GameController* (null when the device is a raw joystick)
    readonly List<nint> _joysticks = new();   // Joystick*
    readonly int[] _applied = new int[2];      // bits currently pressed by this class
    readonly int[] _startApplied = new int[2];

    /// <summary>Directions/fire pressed with the keyboard (keyboard as joystick), set by the UI thread.</summary>
    public volatile int KeyboardMask;

    /// <summary>Directions/fire pressed on the touch joystick (Entrées > Afficher le joystick tactile), set by the UI thread.</summary>
    public volatile int TouchMask;

    /// <summary>Names of the connected game controllers.</summary>
    public string[] ControllerNames { get; private set; } = Array.Empty<string>();

    public bool Available => _available;

    /// <summary>The START button presses SPACE (most games start with it).</summary>
    public bool StartIsSpace { get; set; } = true;

    void Init()
    {
        _initDone = true;
        // iOS: SDL is not in the application (it would take the place of UIKit): no gamepad read
        if (OperatingSystem.IsIOS()) return;
        try
        {
            _sdl = Sdl.GetApi();
            _sdl.SetHint(Sdl.HintJoystickAllowBackgroundEvents, "1");
            // Windows: the "Raw Input" and "Windows.Gaming.Input" back-ends need a window created by SDL;
            // our window belongs to Avalonia, so only the triggers would be read. XInput (Xbox pads)
            // and DirectInput (other pads) work without SDL window.
            _sdl.SetHint("SDL_JOYSTICK_RAWINPUT", "0");
            _sdl.SetHint("SDL_JOYSTICK_WGI", "0");
            if (_sdl.Init(Sdl.InitGamecontroller | Sdl.InitJoystick) < 0) return;
            _available = true;
            Refresh();
        }
        catch (Exception)
        {
            _available = false;
        }
    }

    void Refresh()
    {
        Close();
        int n = _sdl.NumJoysticks();
        var names = new List<string>();
        for (int i = 0; i < n; i++)
        {
            SdlGameController* c = null;
            Joystick* j;
            string name;
            if (_sdl.IsGameController(i) == SdlBool.True && (c = _sdl.GameControllerOpen(i)) != null)
            {
                j = _sdl.GameControllerGetJoystick(c);
                name = _sdl.GameControllerNameS(c);
            }
            else
            {
                j = _sdl.JoystickOpen(i);
                if (j == null) continue;
                name = _sdl.JoystickNameS(j);
            }
            _controllers.Add((nint)c);
            _joysticks.Add((nint)j);
            names.Add(string.IsNullOrEmpty(name) ? Lang.T("JoystickInput.Gamepad") : name);
        }
        ControllerNames = names.ToArray();
    }

    void Close()
    {
        for (int i = 0; i < _joysticks.Count; i++)
        {
            if (_controllers[i] != 0) _sdl.GameControllerClose((SdlGameController*)_controllers[i]);
            else _sdl.JoystickClose((Joystick*)_joysticks[i]);
        }
        _controllers.Clear();
        _joysticks.Clear();
    }

    /// <summary>When set, <see cref="Diagnostic"/> describes the raw state of every device.</summary>
    public volatile bool DiagnosticEnabled;
    public volatile string Diagnostic = "";

    int ReadDevice(int index, out bool start, System.Text.StringBuilder diag)
    {
        var c = (SdlGameController*)_controllers[index];
        var j = (Joystick*)_joysticks[index];
        int mask = 0;
        start = false;
        const int dead = 16000;
        if (c != null)
        {
            if (Button(c, GameControllerButton.DpadUp)) mask |= Up;
            if (Button(c, GameControllerButton.DpadDown)) mask |= Down;
            if (Button(c, GameControllerButton.DpadLeft)) mask |= Left;
            if (Button(c, GameControllerButton.DpadRight)) mask |= Right;
            int x = _sdl.GameControllerGetAxis(c, GameControllerAxis.Leftx);
            int y = _sdl.GameControllerGetAxis(c, GameControllerAxis.Lefty);
            if (x < -dead) mask |= Left;
            if (x > dead) mask |= Right;
            if (y < -dead) mask |= Up;
            if (y > dead) mask |= Down;
            if (Button(c, GameControllerButton.A) || Button(c, GameControllerButton.X)) mask |= Fire1;
            if (Button(c, GameControllerButton.B) || Button(c, GameControllerButton.Y)) mask |= Fire2;
            if (_sdl.GameControllerGetAxis(c, GameControllerAxis.Triggerright) > dead) mask |= Fire1;
            if (_sdl.GameControllerGetAxis(c, GameControllerAxis.Triggerleft) > dead) mask |= Fire2;
            start = Button(c, GameControllerButton.Start);
        }
        // Raw joystick: first hat and first two axes (directions not described by the SDL mapping)
        if (j != null)
        {
            int hats = _sdl.JoystickNumHats(j);
            if (hats > 0)
            {
                byte h = _sdl.JoystickGetHat(j, 0);
                if ((h & 1) != 0) mask |= Up;
                if ((h & 2) != 0) mask |= Right;
                if ((h & 4) != 0) mask |= Down;
                if ((h & 8) != 0) mask |= Left;
            }
            int axes = _sdl.JoystickNumAxes(j);
            if (c == null && axes >= 2)
            {
                int x = _sdl.JoystickGetAxis(j, 0), y = _sdl.JoystickGetAxis(j, 1);
                if (x < -dead) mask |= Left;
                if (x > dead) mask |= Right;
                if (y < -dead) mask |= Up;
                if (y > dead) mask |= Down;
            }
            int buttons = _sdl.JoystickNumButtons(j);
            if (c == null)
            {
                if (buttons > 0 && _sdl.JoystickGetButton(j, 0) != 0) mask |= Fire1;
                if (buttons > 1 && _sdl.JoystickGetButton(j, 1) != 0) mask |= Fire2;
            }
            if (diag != null)
            {
                diag.Append(Lang.F("JoystickInput.GamepadN", index + 1, ControllerNames[index], (c != null ? Lang.T("JoystickInput.Recognized") : Lang.T("JoystickInput.GenericJoystick"))));
                diag.Append(Lang.T("JoystickInput.Axes"));
                for (int a = 0; a < axes; a++) diag.Append($" {_sdl.JoystickGetAxis(j, a),6}");
                diag.Append(Lang.T("JoystickInput.NHatsDPad"));
                for (int a = 0; a < hats; a++) diag.Append($" {_sdl.JoystickGetHat(j, a)}");
                diag.Append(Lang.T("JoystickInput.NButtonsPressed"));
                for (int b = 0; b < buttons; b++) if (_sdl.JoystickGetButton(j, b) != 0) diag.Append($" {b}");
                diag.Append(Lang.T("JoystickInput.NCPC") + Describe(mask) + "\n\n");
            }
        }
        return mask;
    }

    /// <summary>Reads the controllers and updates the CPC keyboard matrix.</summary>
    CpcMachine _lastMachine;

    public void Update(CpcMachine m)
    {
        if (!_initDone) Init();
        if (m != _lastMachine) { Reset(); _lastMachine = m; }
        var masks = new int[2];
        var start = new bool[2];
        if (_available)
        {
            Event ev;
            bool changed = false;
            while (_sdl.PollEvent(&ev) != 0)
            {
                var t = (EventType)ev.Type;
                if (t == EventType.Controllerdeviceadded || t == EventType.Controllerdeviceremoved || t == EventType.Joydeviceadded || t == EventType.Joydeviceremoved)
                    changed = true;
            }
            if (changed) Refresh();
            _sdl.GameControllerUpdate();
            _sdl.JoystickUpdate();
            var diag = DiagnosticEnabled ? new System.Text.StringBuilder() : null;
            for (int i = 0; i < _joysticks.Count; i++)
            {
                int mask = ReadDevice(i, out bool st, diag);
                if (i < 2) { masks[i] = mask; start[i] = st; }
            }
            if (diag != null) Diagnostic = _joysticks.Count == 0 ? Lang.T("JoystickInput.NoGamepadDetected") : diag.ToString();
        }
        masks[0] |= KeyboardMask | TouchMask;

        for (int j = 0; j < 2; j++)
        {
            int line = JoyLine[j];
            int changedBits = masks[j] ^ _applied[j];
            for (int bit = 0; bit < 6; bit++)
            {
                if ((changedBits & (1 << bit)) == 0) continue;
                ushort code = (ushort)((line << 4) | bit);
                bool down = (masks[j] & (1 << bit)) != 0;
                if (m.CheatModeTakesKey(code, down)) continue;      // Decathlon / Combat School: left / right = speed
                if (down) m.PressMatrixKey(code); else m.ReleaseMatrixKey(code);
            }
            _applied[j] = masks[j];
            // START -> SPACE
            int s = StartIsSpace && start[j] ? 1 : 0;
            if (s != _startApplied[j])
            {
                ushort space = 5 << 4 | 7;
                if (s != 0) m.PressMatrixKey(space); else m.ReleaseMatrixKey(space);
                _startApplied[j] = s;
            }
        }
    }

    /// <summary>Forgets the pressed state (after a machine restart: the matrix is new).</summary>
    public void Reset()
    {
        Array.Clear(_applied);
        Array.Clear(_startApplied);
    }

    static string Describe(int mask)
    {
        var parts = new List<string>();
        if ((mask & Up) != 0) parts.Add(Lang.T("JoystickInput.UP"));
        if ((mask & Down) != 0) parts.Add(Lang.T("Main.DOWN"));
        if ((mask & Left) != 0) parts.Add(Lang.T("JoystickInput.LEFT"));
        if ((mask & Right) != 0) parts.Add(Lang.T("JoystickInput.RIGHT"));
        if ((mask & Fire1) != 0) parts.Add(Lang.T("JoystickInput.FIRE1"));
        if ((mask & Fire2) != 0) parts.Add(Lang.T("JoystickInput.FIRE2"));
        return parts.Count == 0 ? "-" : string.Join(" ", parts);
    }

    bool Button(SdlGameController* c, GameControllerButton b) => _sdl.GameControllerGetButton(c, b) != 0;

    public void Dispose()
    {
        if (_sdl == null) return;
        Close();
        if (_available) _sdl.QuitSubSystem(Sdl.InitGamecontroller | Sdl.InitJoystick);
    }
}
