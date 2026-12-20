// winkeydown= / winkeyup= of the scripts: the virtual key codes of Windows (VK_xxx, as in the original) turned into
// the keys of Avalonia, on every system.
using Avalonia.Input;

namespace CapriceForever.Desktop.Scripts;

static class VirtualKeys
{
    public static (Key Key, PhysicalKey Physical) From(int vk)
    {
        if (vk >= 0x41 && vk <= 0x5A)
            return (Key.A + (vk - 0x41), PhysicalKey.A + (vk - 0x41));               // A..Z
        if (vk >= 0x30 && vk <= 0x39)
            return (Key.D0 + (vk - 0x30), PhysicalKey.Digit0 + (vk - 0x30));       // 0..9
        if (vk >= 0x60 && vk <= 0x69)
            return (Key.NumPad0 + (vk - 0x60), PhysicalKey.NumPad0 + (vk - 0x60)); // pavé 0..9
        if (vk >= 0x70 && vk <= 0x7B)
            return (Key.F1 + (vk - 0x70), PhysicalKey.F1 + (vk - 0x70));           // F1..F12
        return vk switch
        {
            0x08 => (Key.Back, PhysicalKey.Backspace),
            0x09 => (Key.Tab, PhysicalKey.Tab),
            0x0D => (Key.Enter, PhysicalKey.Enter),
            0x10 or 0xA0 => (Key.LeftShift, PhysicalKey.ShiftLeft),
            0xA1 => (Key.RightShift, PhysicalKey.ShiftRight),
            0x11 or 0xA2 => (Key.LeftCtrl, PhysicalKey.ControlLeft),
            0xA3 => (Key.RightCtrl, PhysicalKey.ControlRight),
            0x12 or 0xA4 => (Key.LeftAlt, PhysicalKey.AltLeft),
            0xA5 => (Key.RightAlt, PhysicalKey.AltRight),
            0x13 => (Key.Pause, PhysicalKey.Pause),
            0x14 => (Key.CapsLock, PhysicalKey.CapsLock),
            0x1B => (Key.Escape, PhysicalKey.Escape),
            0x20 => (Key.Space, PhysicalKey.Space),
            0x21 => (Key.PageUp, PhysicalKey.PageUp),
            0x22 => (Key.PageDown, PhysicalKey.PageDown),
            0x23 => (Key.End, PhysicalKey.End),
            0x24 => (Key.Home, PhysicalKey.Home),
            0x25 => (Key.Left, PhysicalKey.ArrowLeft),
            0x26 => (Key.Up, PhysicalKey.ArrowUp),
            0x27 => (Key.Right, PhysicalKey.ArrowRight),
            0x28 => (Key.Down, PhysicalKey.ArrowDown),
            0x2D => (Key.Insert, PhysicalKey.Insert),
            0x2E => (Key.Delete, PhysicalKey.Delete),
            0x6A => (Key.Multiply, PhysicalKey.NumPadMultiply),
            0x6B => (Key.Add, PhysicalKey.NumPadAdd),
            0x6D => (Key.Subtract, PhysicalKey.NumPadSubtract),
            0x6E => (Key.Decimal, PhysicalKey.NumPadDecimal),
            0x6F => (Key.Divide, PhysicalKey.NumPadDivide),
            0xBA => (Key.OemSemicolon, PhysicalKey.Semicolon),
            0xBB => (Key.OemPlus, PhysicalKey.Equal),
            0xBC => (Key.OemComma, PhysicalKey.Comma),
            0xBD => (Key.OemMinus, PhysicalKey.Minus),
            0xBE => (Key.OemPeriod, PhysicalKey.Period),
            0xBF => (Key.OemQuestion, PhysicalKey.Slash),
            0xC0 => (Key.OemTilde, PhysicalKey.Backquote),
            0xDB => (Key.OemOpenBrackets, PhysicalKey.BracketLeft),
            0xDC => (Key.OemPipe, PhysicalKey.Backslash),
            0xDD => (Key.OemCloseBrackets, PhysicalKey.BracketRight),
            0xDE => (Key.OemQuotes, PhysicalKey.Quote),
            0xE2 => (Key.OemBackslash, PhysicalKey.IntlBackslash),
            _ => (Key.None, PhysicalKey.None),
        };
    }
}
