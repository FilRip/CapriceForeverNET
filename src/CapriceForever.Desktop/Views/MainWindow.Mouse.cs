// The PC mouse used as a CPC peripheral (Entrées menu, Shift+F7 to Shift+F12 as in Caprice Forever):
// Symbiface II mouse, AMX mouse, Multiplay mouse, lightpen, Magnum Light Phaser, GunStick, West Phaser.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    CpcMouseDevice _mouseDevice;

    static string MouseDeviceName(CpcMouseDevice d) => d switch
    {
        CpcMouseDevice.Symbiface => Lang.T("Main.SymbifaceMouse"),
        CpcMouseDevice.Amx => Lang.T("Main.AMXMouse"),
        CpcMouseDevice.Lightpen => Lang.T("Main.LightPen"),
        CpcMouseDevice.MagnumLightPhaser => "Magnum Light Phaser",
        CpcMouseDevice.GunStick => "Gunstick",
        CpcMouseDevice.WestPhaser => "West Phaser",
        CpcMouseDevice.Multiplay => Lang.T("Main.MultiplayMouse"),
        _ => Lang.T("Main.Mouse2"),
    };

    static CpcMouseDevice? MouseDeviceForKey(Key key) => key switch
    {
        Key.F7 => CpcMouseDevice.Symbiface,
        Key.F8 => CpcMouseDevice.Amx,
        Key.F9 => CpcMouseDevice.Lightpen,
        Key.F10 => CpcMouseDevice.MagnumLightPhaser,
        Key.F11 => CpcMouseDevice.GunStick,
        Key.F12 => CpcMouseDevice.WestPhaser,
        _ => null,
    };

    void InitMouse()
    {
        // a new machine (model change...) gets the same device
        _runner.MachineStarted += m =>
        {
            m.SetMouseDevice(_mouseDevice);
            // a Cyboard, a Symbiface II or a RSF3: its mouse is the Symbiface II mouse, the mouse of the PC goes to it (when nothing else has it)
            if ((m.HasCyboard || m.HasSymbiface2 || m.HasRsf3) && _mouseDevice == CpcMouseDevice.None)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (_mouseDevice == CpcMouseDevice.None)
                        SetMouseDevice(CpcMouseDevice.Symbiface);
                });
        };
        Screen.PointerMoved += (_, e) =>
        {
            if (_mouseDevice == CpcMouseDevice.None)
                return;
            (double x, double y) = ScreenPosition(e);
            _runner.Post(m => m.MouseMove(x, y));
        };
        Screen.PointerPressed += (_, e) =>
        {
            if (_mouseDevice == CpcMouseDevice.None)
                return;
            PointerPoint point = e.GetCurrentPoint(Screen);
            CpcMouseButton button = point.Properties.PointerUpdateKind switch
            {
                PointerUpdateKind.RightButtonPressed => CpcMouseButton.Right,
                PointerUpdateKind.MiddleButtonPressed => CpcMouseButton.Middle,
                _ => CpcMouseButton.Left,
            };
            (double x, double y) = ScreenPosition(e);
            _runner.Post(m => m.MouseButtonChanged(button, true, x, y));
            e.Handled = true;
        };
        Screen.PointerReleased += (_, e) =>
        {
            if (_mouseDevice == CpcMouseDevice.None)
                return;
            CpcMouseButton button = e.InitialPressMouseButton switch
            {
                Avalonia.Input.MouseButton.Right => CpcMouseButton.Right,
                Avalonia.Input.MouseButton.Middle => CpcMouseButton.Middle,
                _ => CpcMouseButton.Left,
            };
            (double x, double y) = ScreenPosition(e);
            _runner.Post(m => m.MouseButtonChanged(button, false, x, y));
            e.Handled = true;
        };
        Screen.PointerExited += (_, _) =>
        {
            if (_mouseDevice != CpcMouseDevice.None)
                _runner.Post(m => m.MouseLeave());
        };
    }

    /// <summary>Pointer position over the CPC image, from 0 to 1 (outside the image: kept at the edge).</summary>
    (double X, double Y) ScreenPosition(PointerEventArgs e)
    {
        Point p = e.GetPosition(Screen);
        Rect r = Screen.ImageRect;
        if (r.Width <= 0 || r.Height <= 0)
            return (0, 0);
        return (System.Math.Clamp((p.X - r.X) / r.Width, 0, 0.9999), System.Math.Clamp((p.Y - r.Y) / r.Height, 0, 0.9999));
    }

    void OnMouseDevice(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && System.Enum.TryParse(tag, out CpcMouseDevice d))
            ToggleMouseDevice(d);
    }

    /// <summary>Chooses a device; choosing the current one again gives back the ordinary mouse.</summary>
    void ToggleMouseDevice(CpcMouseDevice device) => SetMouseDevice(_mouseDevice == device ? CpcMouseDevice.None : device);

    public void SetMouseDevice(CpcMouseDevice device)
    {
        _mouseDevice = device;
        _runner.Post(m => m.SetMouseDevice(device));
        MouseSymbifaceItem.IsChecked = device == CpcMouseDevice.Symbiface;
        MouseAmxItem.IsChecked = device == CpcMouseDevice.Amx;
        MouseLightpenItem.IsChecked = device == CpcMouseDevice.Lightpen;
        MouseMagnumItem.IsChecked = device == CpcMouseDevice.MagnumLightPhaser;
        MouseGunStickItem.IsChecked = device == CpcMouseDevice.GunStick;
        MouseWestPhaserItem.IsChecked = device == CpcMouseDevice.WestPhaser;
        MouseMultiplayItem.IsChecked = device == CpcMouseDevice.Multiplay;
        // lightguns and lightpen: a cross to aim; mice: the CPC program draws its own pointer
        Screen.Cursor = device switch
        {
            CpcMouseDevice.None => Cursor.Default,
            CpcMouseDevice.Amx or CpcMouseDevice.Symbiface or CpcMouseDevice.Multiplay => new Cursor(StandardCursorType.None),
            _ => new Cursor(StandardCursorType.Cross),
        };
        UpdateStatus();
    }
}
