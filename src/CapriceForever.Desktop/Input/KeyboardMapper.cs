// PC keyboard -> CPC keyboard matrix.
// The mapping is positional (physical keys): the PC key located where a CPC key is located
// presses that CPC key. The CPC ROM then interprets it according to its own layout
// (QWERTY for UK ROMs, AZERTY for French ROMs), exactly like a real machine.
// The mapping can be redefined key by key (Entrées > Redéfinir toutes les touches du clavier); it is then saved in
// keyboard.json next to settings.json and loaded at the next start.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Input;

namespace CapriceForever.Desktop.Input;

public static partial class KeyboardMapper
{
    // CPC keyboard matrix code = (line << 4) | bit
    static byte M(int line, int bit) => (byte)((line << 4) | bit);

    public static readonly byte CpcShift = M(2, 5);
    public static readonly byte CpcControl = M(2, 7);

    /// <summary>Mapping of origin (positional).</summary>
    public static readonly IReadOnlyDictionary<PhysicalKey, byte> Default = new Dictionary<PhysicalKey, byte>()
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

    static Dictionary<PhysicalKey, byte> _map = new(Default);

    /// <summary>Character shown by each physical key on this PC (seen when it is pressed), to name the keys.</summary>
    static readonly Dictionary<PhysicalKey, string> _symbols = [];

    public static bool TryGetCpcKey(PhysicalKey key, out byte code) => _map.TryGetValue(key, out code);

    /// <summary>Copy of the mapping in use.</summary>
    public static Dictionary<PhysicalKey, byte> Current => new(_map);

    /// <summary>True when the mapping is not the one of origin.</summary>
    public static bool IsCustom => _map.Count != Default.Count || _map.Any(p => !Default.TryGetValue(p.Key, out byte c) || c != p.Value);

    // ------------------------------------------------------------------ file
    static string FilePath => Path.Combine(AppSettings.Folder, "keyboard.json");

    public static string FileLocation => FilePath;

    /// <summary>
    /// Keyboard shown in the mapping window: 0 UK, 1 FR (AZERTY), 2 SP, 3 CPC codes. With FR, the PC keys
    /// not pressed yet are named as on a French AZERTY keyboard. By default, the language of the system.
    /// </summary>
    public static int Layout { get; set; } = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
    {
        "fr" => 1,
        "es" => 2,
        _ => 0,
    };

    /// <summary>Saves the choice of keyboard (the keys in use are kept).</summary>
    public static void SaveLayout() => Save();

    /// <summary>Loads keyboard.json (if any). Called once at start.</summary>
    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return;
            FileData data = JsonSerializer.Deserialize(File.ReadAllText(FilePath), AppJson.Default.FileData);
            if (data == null)
                return;
            if (data.Layout is int layout && layout is >= 0 and <= 3)
                Layout = layout;
            foreach ((string name, string symbol) in data.Symbols)
                if (Enum.TryParse(name, out PhysicalKey k))
                    _symbols[k] = symbol;
            if (data.Keys.Count == 0)
                return;
            Dictionary<PhysicalKey, byte> map = [];
            foreach ((string name, string code) in data.Keys)
                if (Enum.TryParse(name, out PhysicalKey k) && code.StartsWith("&") &&
                    byte.TryParse(code[1..], System.Globalization.NumberStyles.HexNumber, null, out byte c))
                    map[k] = c;
            _map = map;
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Puts a new mapping in use and saves it (the mapping of origin removes the file's keys).</summary>
    public static void Apply(Dictionary<PhysicalKey, byte> map)
    {
        _map = new Dictionary<PhysicalKey, byte>(map);
        Save();
    }

    static void Save()
    {
        try
        {
            FileData data = new()
            {
                Layout = Layout,
                Keys = IsCustom ? _map.OrderBy(p => p.Value).ToDictionary(p => p.Key.ToString(), p => $"&{p.Value:X2}") : [],
                Symbols = _symbols.ToDictionary(p => p.Key.ToString(), p => p.Value),
            };
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonSerializer.Serialize(data, AppJson.Default.FileData));
        }
        catch (Exception)
        {
        }
    }

    // ------------------------------------------------------------------ names
    /// <summary>Notes the character of a physical key (KeyDown of the PC keyboard).</summary>
    public static void NoteSymbol(PhysicalKey key, string symbol)
    {
        if (string.IsNullOrEmpty(symbol) || symbol.Length > 2 || char.IsControl(symbol[0]) || symbol == " ")
            return;
        _symbols[key] = symbol.ToUpperInvariant();
    }

    /// <summary>Name of a PC key for the user (its character on this keyboard when known).</summary>
    public static string Name(PhysicalKey key)
    {
        string fixedName = key switch
        {
            PhysicalKey.ArrowUp => Lang.T("KeyboardMapper.UpArrow"),
            PhysicalKey.ArrowDown => Lang.T("KeyboardMapper.DownArrow"),
            PhysicalKey.ArrowLeft => Lang.T("KeyboardMapper.LeftArrow"),
            PhysicalKey.ArrowRight => Lang.T("KeyboardMapper.RightArrow"),
            PhysicalKey.ShiftLeft => Lang.T("KeyboardMapper.LeftShift"),
            PhysicalKey.ShiftRight => Lang.T("KeyboardMapper.RightShift"),
            PhysicalKey.ControlLeft => Lang.T("KeyboardMapper.LeftCtrl"),
            PhysicalKey.ControlRight => Lang.T("KeyboardMapper.RightCtrl"),
            PhysicalKey.AltLeft => "Alt",
            PhysicalKey.AltRight => "Alt Gr",
            PhysicalKey.MetaLeft => "Windows",
            PhysicalKey.MetaRight => Lang.T("KeyboardMapper.RightWindows"),
            PhysicalKey.Space => Lang.T("KeyboardMapper.Space"),
            PhysicalKey.Enter => Lang.T("KeyboardMapper.Enter"),
            PhysicalKey.NumPadEnter => Lang.T("KeyboardMapper.EnterKeypad"),
            PhysicalKey.Backspace => Lang.T("KeyboardMapper.Backspace"),
            PhysicalKey.Escape => Lang.T("KeyboardMapper.Esc"),
            PhysicalKey.Tab => "Tab",
            PhysicalKey.CapsLock => Lang.T("KeyboardMapper.CapsLock"),
            PhysicalKey.Delete => Lang.T("KeyboardMapper.Delete"),
            PhysicalKey.Insert => Lang.T("KeyboardMapper.Insert"),
            PhysicalKey.Home => Lang.T("KeyboardMapper.Home"),
            PhysicalKey.End => Lang.T("KeyboardMapper.End"),
            PhysicalKey.PageUp => Lang.T("KeyboardMapper.PageUp"),
            PhysicalKey.PageDown => Lang.T("KeyboardMapper.PageDown"),
            PhysicalKey.NumLock => Lang.T("KeyboardMapper.NumLock"),
            PhysicalKey.NumPadDecimal => Lang.T("KeyboardMapper.Keypad"),
            PhysicalKey.NumPadAdd => Lang.T("KeyboardMapper.Keypad2"),
            PhysicalKey.NumPadSubtract => Lang.T("KeyboardMapper.Keypad3"),
            PhysicalKey.NumPadMultiply => Lang.T("KeyboardMapper.Keypad4"),
            PhysicalKey.NumPadDivide => Lang.T("KeyboardMapper.Keypad5"),
            PhysicalKey.ContextMenu => "Menu",
            _ when _symbols.ContainsKey(key) => null,
            // French AZERTY keyboard (PC): the keys that differ from QWERTY
            PhysicalKey.Q when Layout == 1 => "A",
            PhysicalKey.W when Layout == 1 => "Z",
            PhysicalKey.A when Layout == 1 => "Q",
            PhysicalKey.Z when Layout == 1 => "W",
            PhysicalKey.Semicolon when Layout == 1 => "M",
            PhysicalKey.M when Layout == 1 => ",",
            PhysicalKey.Comma when Layout == 1 => ";",
            PhysicalKey.Period when Layout == 1 => ":",
            PhysicalKey.Slash when Layout == 1 => "!",
            PhysicalKey.Quote when Layout == 1 => "Ù",
            PhysicalKey.BracketLeft when Layout == 1 => "^",
            PhysicalKey.BracketRight when Layout == 1 => "$",
            PhysicalKey.Backslash when Layout == 1 => "*",
            PhysicalKey.Backquote when Layout == 1 => "²",
            PhysicalKey.Minus when Layout == 1 => ")",
            PhysicalKey.IntlBackslash when Layout == 1 => "<",
            PhysicalKey.Digit1 when Layout == 1 => "&",
            PhysicalKey.Digit2 when Layout == 1 => "É",
            PhysicalKey.Digit3 when Layout == 1 => "\"",
            PhysicalKey.Digit4 when Layout == 1 => "'",
            PhysicalKey.Digit5 when Layout == 1 => "(",
            PhysicalKey.Digit6 when Layout == 1 => "-",
            PhysicalKey.Digit7 when Layout == 1 => "È",
            PhysicalKey.Digit8 when Layout == 1 => "_",
            PhysicalKey.Digit9 when Layout == 1 => "Ç",
            PhysicalKey.Digit0 when Layout == 1 => "À",
            // not pressed yet on this PC: the character of a US keyboard at this place
            PhysicalKey.Minus => "-",
            PhysicalKey.Equal => "=",
            PhysicalKey.BracketLeft => "[",
            PhysicalKey.BracketRight => "]",
            PhysicalKey.Backslash => "\\",
            PhysicalKey.Semicolon => ";",
            PhysicalKey.Quote => "'",
            PhysicalKey.Comma => ",",
            PhysicalKey.Period => ".",
            PhysicalKey.Slash => "/",
            PhysicalKey.Backquote => "`",
            PhysicalKey.IntlBackslash => "< >",
            >= PhysicalKey.NumPad0 and <= PhysicalKey.NumPad9 => Lang.F("KeyboardMapper.Keypad6", key - PhysicalKey.NumPad0),
            >= PhysicalKey.F1 and <= PhysicalKey.F24 => $"F{key - PhysicalKey.F1 + 1}",
            _ => null,
        };
        if (fixedName != null)
            return fixedName;
        if (_symbols.TryGetValue(key, out string symbol))
            return symbol;
        string name = key.ToString();
        if (name.StartsWith("Digit"))
            return name[5..];
        return name;
    }
}
