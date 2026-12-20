// CPC joysticks, the game controllers: read through SDL2 (XInput, DirectInput, Linux evdev, macOS). Not in the iOS
// version (IOS): SDL is not in that application (made to own the application, in place of UIKit), and the link of
// its functions would fail; there, the touch joystick and the keyboard stay (JoystickInput.cs).
#if !IOS
using System;
using System.Collections.Generic;
using System.Text;

using Silk.NET.SDL;
// (iOS has a namespace GameController: the type of SDL is named apart)
using SdlGameController = Silk.NET.SDL.GameController;

namespace CapriceForever.Desktop.Input;

public sealed unsafe partial class JoystickInput
{
    Sdl _sdl;
    bool _initDone, _available;
    readonly List<nint> _controllers = []; // GameController* (null when the device is a raw joystick)
    readonly List<nint> _joysticks = [];   // Joystick*

    public bool Available => _available;

    void Init()
    {
        _initDone = true;
        try
        {
            _sdl = Sdl.GetApi();
            _sdl.SetHint(Sdl.HintJoystickAllowBackgroundEvents, "1");
            // Windows: the "Raw Input" and "Windows.Gaming.Input" back-ends need a window created by SDL;
            // our window belongs to Avalonia, so only the triggers would be read. XInput (Xbox pads)
            // and DirectInput (other pads) work without SDL window.
            _sdl.SetHint("SDL_JOYSTICK_RAWINPUT", "0");
            _sdl.SetHint("SDL_JOYSTICK_WGI", "0");
            if (_sdl.Init(Sdl.InitGamecontroller | Sdl.InitJoystick) < 0)
                return;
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
        List<string> names = [];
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
                if (j == null)
                    continue;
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
            if (_controllers[i] != 0)
                _sdl.GameControllerClose((SdlGameController*)_controllers[i]);
            else
                _sdl.JoystickClose((Joystick*)_joysticks[i]);
        }
        _controllers.Clear();
        _joysticks.Clear();
    }

    int ReadDevice(int index, out bool start, System.Text.StringBuilder diag)
    {
        SdlGameController* c = (SdlGameController*)_controllers[index];
        Joystick* j = (Joystick*)_joysticks[index];
        int mask = 0;
        start = false;
        const int dead = 16000;
        if (c != null)
        {
            if (Button(c, GameControllerButton.DpadUp))
                mask |= Up;
            if (Button(c, GameControllerButton.DpadDown))
                mask |= Down;
            if (Button(c, GameControllerButton.DpadLeft))
                mask |= Left;
            if (Button(c, GameControllerButton.DpadRight))
                mask |= Right;
            int x = _sdl.GameControllerGetAxis(c, GameControllerAxis.Leftx);
            int y = _sdl.GameControllerGetAxis(c, GameControllerAxis.Lefty);
            if (x < -dead)
                mask |= Left;
            if (x > dead)
                mask |= Right;
            if (y < -dead)
                mask |= Up;
            if (y > dead)
                mask |= Down;
            if (Button(c, GameControllerButton.A) || Button(c, GameControllerButton.X))
                mask |= Fire1;
            if (Button(c, GameControllerButton.B) || Button(c, GameControllerButton.Y))
                mask |= Fire2;
            if (_sdl.GameControllerGetAxis(c, GameControllerAxis.Triggerright) > dead)
                mask |= Fire1;
            if (_sdl.GameControllerGetAxis(c, GameControllerAxis.Triggerleft) > dead)
                mask |= Fire2;
            start = Button(c, GameControllerButton.Start);
        }
        // Raw joystick: first hat and first two axes (directions not described by the SDL mapping)
        if (j != null)
        {
            int hats = _sdl.JoystickNumHats(j);
            if (hats > 0)
            {
                byte h = _sdl.JoystickGetHat(j, 0);
                if ((h & 1) != 0)
                    mask |= Up;
                if ((h & 2) != 0)
                    mask |= Right;
                if ((h & 4) != 0)
                    mask |= Down;
                if ((h & 8) != 0)
                    mask |= Left;
            }
            int axes = _sdl.JoystickNumAxes(j);
            if (c == null && axes >= 2)
            {
                int x = _sdl.JoystickGetAxis(j, 0), y = _sdl.JoystickGetAxis(j, 1);
                if (x < -dead)
                    mask |= Left;
                if (x > dead)
                    mask |= Right;
                if (y < -dead)
                    mask |= Up;
                if (y > dead)
                    mask |= Down;
            }
            int buttons = _sdl.JoystickNumButtons(j);
            if (c == null)
            {
                if (buttons > 0 && _sdl.JoystickGetButton(j, 0) != 0)
                    mask |= Fire1;
                if (buttons > 1 && _sdl.JoystickGetButton(j, 1) != 0)
                    mask |= Fire2;
            }
            if (diag != null)
            {
                diag.Append(Lang.F("JoystickInput.GamepadN", index + 1, ControllerNames[index], (c != null ? Lang.T("JoystickInput.Recognized") : Lang.T("JoystickInput.GenericJoystick"))));
                diag.Append(Lang.T("JoystickInput.Axes"));
                for (int a = 0; a < axes; a++)
                    diag.Append($" {_sdl.JoystickGetAxis(j, a),6}");
                diag.Append(Lang.T("JoystickInput.NHatsDPad"));
                for (int a = 0; a < hats; a++)
                    diag.Append($" {_sdl.JoystickGetHat(j, a)}");
                diag.Append(Lang.T("JoystickInput.NButtonsPressed"));
                for (int b = 0; b < buttons; b++)
                    if (_sdl.JoystickGetButton(j, b) != 0)
                        diag.Append($" {b}");
                diag.Append(Lang.T("JoystickInput.NCPC") + Describe(mask) + "\n\n");
            }
        }
        return mask;
    }

    /// <summary>Directions/fire (and START) of the two first controllers.</summary>
    void ReadControllers(int[] masks, bool[] start)
    {
        if (!_initDone)
            Init();
        if (_available)
        {
            Event ev;
            bool changed = false;
            while (_sdl.PollEvent(&ev) != 0)
            {
                EventType t = (EventType)ev.Type;
                if (t == EventType.Controllerdeviceadded || t == EventType.Controllerdeviceremoved || t == EventType.Joydeviceadded || t == EventType.Joydeviceremoved)
                    changed = true;
            }
            if (changed)
                Refresh();
            _sdl.GameControllerUpdate();
            _sdl.JoystickUpdate();
            StringBuilder diag = DiagnosticEnabled ? new System.Text.StringBuilder() : null;
            for (int i = 0; i < _joysticks.Count; i++)
            {
                int mask = ReadDevice(i, out bool st, diag);
                if (i < 2)
                {
                    masks[i] = mask;
                    start[i] = st;
                }
            }
            if (diag != null)
                Diagnostic = _joysticks.Count == 0 ? Lang.T("JoystickInput.NoGamepadDetected") : diag.ToString();
        }
    }

    bool Button(SdlGameController* c, GameControllerButton b) => _sdl.GameControllerGetButton(c, b) != 0;

    void CloseControllers()
    {
        if (_sdl == null)
            return;
        Close();
        if (_available)
            _sdl.QuitSubSystem(Sdl.InitGamecontroller | Sdl.InitJoystick);
    }
}
#endif
