// CPC joysticks: game controllers (SDL2: XInput, DirectInput, Linux evdev, macOS; JoystickInput.Sdl.cs),
// the "keyboard as joystick" option and the touch joystick. Called on the emulation thread before each frame.
//
// CPC joystick 1 = keyboard matrix line 9, joystick 2 = line 6 (shared with keys 6 5 R T G F):
//   bit 0 up, 1 down, 2 left, 3 right, 4 fire 2, 5 fire 1
using System;
using System.Collections.Generic;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Input;

public sealed unsafe partial class JoystickInput : IDisposable
{
    public const int Up = 1, Down = 2, Left = 4, Right = 8, Fire1 = 16, Fire2 = 32; // Feu 1 = touche 76 ("X" en BASIC), feu 2 = 77 ("Z")
    static readonly int[] JoyLine = [9, 6];

    readonly int[] _applied = new int[2];      // bits currently pressed by this class
    readonly int[] _startApplied = new int[2];

    /// <summary>Directions/fire pressed with the keyboard (keyboard as joystick), set by the UI thread.</summary>
    public volatile int KeyboardMask;

    /// <summary>Directions/fire pressed on the touch joystick (Entrées > Afficher le joystick tactile), set by the UI thread.</summary>
    public volatile int TouchMask;

    /// <summary>Names of the connected game controllers.</summary>
    public string[] ControllerNames { get; private set; } = Array.Empty<string>();

    /// <summary>The START button presses SPACE (most games start with it).</summary>
    public bool StartIsSpace { get; set; } = true;

    /// <summary>When set, <see cref="Diagnostic"/> describes the raw state of every device.</summary>
    public volatile bool DiagnosticEnabled;
    public volatile string Diagnostic = "";

    CpcMachine _lastMachine;

    /// <summary>Reads the controllers and updates the CPC keyboard matrix.</summary>
    public void Update(CpcMachine m)
    {
        if (m != _lastMachine)
        {
            Reset();
            _lastMachine = m;
        }
        int[] masks = new int[2];
        bool[] start = new bool[2];
        ReadControllers(masks, start);
        masks[0] |= KeyboardMask | TouchMask;

        for (int j = 0; j < 2; j++)
        {
            int line = JoyLine[j];
            int changedBits = masks[j] ^ _applied[j];
            for (int bit = 0; bit < 6; bit++)
            {
                if ((changedBits & (1 << bit)) == 0)
                    continue;
                ushort code = (ushort)((line << 4) | bit);
                bool down = (masks[j] & (1 << bit)) != 0;
                if (m.CheatModeTakesKey(code, down))
                    continue;      // Decathlon / Combat School: left / right = speed
                if (down)
                    m.PressMatrixKey(code);
                else
                    m.ReleaseMatrixKey(code);
            }
            _applied[j] = masks[j];
            // START -> SPACE
            int s = StartIsSpace && start[j] ? 1 : 0;
            if (s != _startApplied[j])
            {
                ushort space = 5 << 4 | 7;
                if (s != 0)
                    m.PressMatrixKey(space);
                else
                    m.ReleaseMatrixKey(space);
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
        List<string> parts = [];
        if ((mask & Up) != 0)
            parts.Add(Lang.T("JoystickInput.UP"));
        if ((mask & Down) != 0)
            parts.Add(Lang.T("Main.DOWN"));
        if ((mask & Left) != 0)
            parts.Add(Lang.T("JoystickInput.LEFT"));
        if ((mask & Right) != 0)
            parts.Add(Lang.T("JoystickInput.RIGHT"));
        if ((mask & Fire1) != 0)
            parts.Add(Lang.T("JoystickInput.FIRE1"));
        if ((mask & Fire2) != 0)
            parts.Add(Lang.T("JoystickInput.FIRE2"));
        return parts.Count == 0 ? "-" : string.Join(" ", parts);
    }

    public void Dispose() => CloseControllers();

#if IOS
    // iOS: no SDL in the application (JoystickInput.Sdl.cs): no game controller
    public bool Available => false;
    void ReadControllers(int[] masks, bool[] start)
    {
    }
    void CloseControllers()
    {
    }
#endif
}
