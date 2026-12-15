// PC keyboard -> CPC keyboard matrix.
// The mapping is positional (physical keys): the PC key located where a CPC key is located
// presses that CPC key. The CPC ROM then interprets it according to its own layout
// (QWERTY for UK ROMs, AZERTY for French ROMs), exactly like a real machine.
using System.Collections.Generic;
using Avalonia.Input;

namespace CapriceForever.Desktop.Input;

public static class KeyboardMapper
{
    // CPC keyboard matrix code = (line << 4) | bit
    static byte M(int line, int bit) => (byte)((line << 4) | bit);

    public static readonly byte CpcShift = M(2, 5);
    public static readonly byte CpcControl = M(2, 7);

    static readonly Dictionary<PhysicalKey, byte> Map = new()
    {
        // Line 0
        [PhysicalKey.ArrowUp] = M(0, 0),
        [PhysicalKey.ArrowRight] = M(0, 1),
        [PhysicalKey.ArrowDown] = M(0, 2),
        [PhysicalKey.NumPad9] = M(0, 3),
        [PhysicalKey.NumPad6] = M(0, 4),
        [PhysicalKey.NumPad3] = M(0, 5),
        [PhysicalKey.NumPadEnter] = M(0, 6),
        [PhysicalKey.NumPadDecimal] = M(0, 7),
        // Line 1
        [PhysicalKey.ArrowLeft] = M(1, 0),
        [PhysicalKey.AltLeft] = M(1, 1),       // COPY
        [PhysicalKey.NumPad7] = M(1, 2),
        [PhysicalKey.NumPad8] = M(1, 3),
        [PhysicalKey.NumPad5] = M(1, 4),
        [PhysicalKey.NumPad1] = M(1, 5),
        [PhysicalKey.NumPad2] = M(1, 6),
        [PhysicalKey.NumPad0] = M(1, 7),
        // Line 2
        [PhysicalKey.Delete] = M(2, 0),        // CLR
        [PhysicalKey.BracketRight] = M(2, 1),  // [ {
        [PhysicalKey.Enter] = M(2, 2),         // RETURN
        [PhysicalKey.Backslash] = M(2, 3),     // ] }
        [PhysicalKey.NumPad4] = M(2, 4),
        [PhysicalKey.ShiftLeft] = M(2, 5),
        [PhysicalKey.ShiftRight] = M(2, 5),
        [PhysicalKey.IntlBackslash] = M(2, 6), // \ ` (key left of Z on ISO keyboards)
        [PhysicalKey.ControlLeft] = M(2, 7),
        [PhysicalKey.ControlRight] = M(2, 7),
        // Line 3
        [PhysicalKey.Equal] = M(3, 0),         // ^ £
        [PhysicalKey.Minus] = M(3, 1),         // - =
        [PhysicalKey.BracketLeft] = M(3, 2),   // @ |
        [PhysicalKey.P] = M(3, 3),
        [PhysicalKey.Quote] = M(3, 4),         // ; +
        [PhysicalKey.Semicolon] = M(3, 5),     // : *
        [PhysicalKey.Slash] = M(3, 6),         // / ?
        [PhysicalKey.Period] = M(3, 7),        // . >
        // Line 4
        [PhysicalKey.Digit0] = M(4, 0),
        [PhysicalKey.Digit9] = M(4, 1),
        [PhysicalKey.O] = M(4, 2),
        [PhysicalKey.I] = M(4, 3),
        [PhysicalKey.L] = M(4, 4),
        [PhysicalKey.K] = M(4, 5),
        [PhysicalKey.M] = M(4, 6),
        [PhysicalKey.Comma] = M(4, 7),
        // Line 5
        [PhysicalKey.Digit8] = M(5, 0),
        [PhysicalKey.Digit7] = M(5, 1),
        [PhysicalKey.U] = M(5, 2),
        [PhysicalKey.Y] = M(5, 3),
        [PhysicalKey.H] = M(5, 4),
        [PhysicalKey.J] = M(5, 5),
        [PhysicalKey.N] = M(5, 6),
        [PhysicalKey.Space] = M(5, 7),
        // Line 6
        [PhysicalKey.Digit6] = M(6, 0),
        [PhysicalKey.Digit5] = M(6, 1),
        [PhysicalKey.R] = M(6, 2),
        [PhysicalKey.T] = M(6, 3),
        [PhysicalKey.G] = M(6, 4),
        [PhysicalKey.F] = M(6, 5),
        [PhysicalKey.B] = M(6, 6),
        [PhysicalKey.V] = M(6, 7),
        // Line 7
        [PhysicalKey.Digit4] = M(7, 0),
        [PhysicalKey.Digit3] = M(7, 1),
        [PhysicalKey.E] = M(7, 2),
        [PhysicalKey.W] = M(7, 3),
        [PhysicalKey.S] = M(7, 4),
        [PhysicalKey.D] = M(7, 5),
        [PhysicalKey.C] = M(7, 6),
        [PhysicalKey.X] = M(7, 7),
        // Line 8
        [PhysicalKey.Digit1] = M(8, 0),
        [PhysicalKey.Digit2] = M(8, 1),
        [PhysicalKey.Escape] = M(8, 2),
        [PhysicalKey.Q] = M(8, 3),
        [PhysicalKey.Tab] = M(8, 4),
        [PhysicalKey.A] = M(8, 5),
        [PhysicalKey.CapsLock] = M(8, 6),
        [PhysicalKey.Z] = M(8, 7),
        // Line 9 (joystick 0 is mapped separately) - DEL
        [PhysicalKey.Backspace] = M(9, 7),
    };

    // Joystick 0 (line 9) on the PC numeric keypad is not used: the keypad is the CPC keypad.
    public static readonly byte JoyUp = M(9, 0), JoyDown = M(9, 1), JoyLeft = M(9, 2), JoyRight = M(9, 3),
        JoyFire2 = M(9, 4), JoyFire1 = M(9, 5);

    public static bool TryGetCpcKey(PhysicalKey key, out byte code) => Map.TryGetValue(key, out code);
}
