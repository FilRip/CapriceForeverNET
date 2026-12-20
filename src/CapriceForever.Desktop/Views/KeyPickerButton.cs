// A button that shows a key of the PC; a click waits for the key to give it (Paramètres de la machine > Retour
// arrière: the keys to go back, forward again, pause).
using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop.Views;

public sealed class KeyPickerButton : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    PhysicalKey _key;
    bool _waiting;
    PhysicalKey _taken;

    /// <summary>The key chosen (None: no key).</summary>
    public PhysicalKey Key
    {
        get => _key;
        set
        {
            _key = value;
            Show();
        }
    }

    /// <summary>Name of the key (Avalonia.Input.PhysicalKey), as kept in the profile; "": none.</summary>
    public string KeyName
    {
        get => _key == PhysicalKey.None ? "" : _key.ToString();
        set => Key = Enum.TryParse(value, out PhysicalKey k) ? k : PhysicalKey.None;
    }

    public KeyPickerButton()
    {
        MinWidth = 160;
        Click += (_, _) =>
        {
            _waiting = !_waiting;
            Show();
        };
        // the keys go to the button that waits (before the button itself: SPACE and RETURN do not click it)
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!_waiting || e.PhysicalKey == PhysicalKey.None)
                return;
            e.Handled = true;
            _taken = e.PhysicalKey;
            _waiting = false;
            _key = e.PhysicalKey;
            Show();
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (_waiting || e.PhysicalKey == _taken)
            {
                e.Handled = true;
                _taken = PhysicalKey.None;
            }
        }, RoutingStrategies.Tunnel);
        LostFocus += (_, _) =>
        {
            if (_waiting)
            {
                _waiting = false;
                Show();
            }
        };
        Show();
    }

    void Show() => Content = _waiting ? Lang.T("NetRemap.PressKey")
        : _key == PhysicalKey.None ? Lang.T("Settings.NoKey") : KeyboardMapper.Name(_key);

    // tests
    public void PressForTest(PhysicalKey key)
    {
        _waiting = false;
        Key = key;
    }
}
