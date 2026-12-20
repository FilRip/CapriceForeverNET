// Réseau > Remapper les touches envoyées: during a network game, a key pressed on this side is sent as another key
// (CpcMachine.SetNetRemap). Example: the second player of Double Dragon plays with A Q O P SPACE; with his gamepad,
// the up of the joystick is sent as A, the down as Q... Left column: what the player presses (a key of the keyboard,
// a direction or a button of the gamepad, the keyboard as joystick); right column: the key of the CPC sent instead
// (nothing: the key goes as it is). A click on a box waits for the key or the gamepad.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop.Views;

public sealed class NetRemapWindow : Window
{
    static byte M(int line, int bit) => (byte)(line << 4 | bit);

    /// <summary>The lines shown at first: the joystick (as JoystickInput sends it: fire 1 = bit 4, fire 2 = bit 5).</summary>
    public static readonly byte[] DefaultKeys = [M(9, 0), M(9, 1), M(9, 2), M(9, 3), M(9, 4), M(9, 5)];

    sealed class Row
    {
        public int From = -1, To = -1;
        public Button FromButton, ToButton;
    }

    readonly List<Row> _rows = [];
    readonly Grid _grid = new() { ColumnDefinitions = new ColumnDefinitions("200,Auto,200,Auto"), ColumnSpacing = 10, RowSpacing = 6 };
    readonly int _layout;
    readonly bool _keyboardJoystick;
    readonly Func<Task<byte[]>> _localKeys;
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 20, Opacity = 0.8 };
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(40) };
    Row _waitRow;
    bool _waitLeft;
    byte[] _baseline;
    bool _polling;
    PhysicalKey _taken;

    /// <summary>The lines validated by OK (null: cancelled).</summary>
    public List<NetKeyRemap> Result { get; private set; }

    /// <param name="layout">Keyboard of the machine, for the names of the keys: 0 UK, 1 FR, 2 SP.</param>
    /// <param name="keyboardJoystick">Keyboard as joystick (F8): arrows, left Ctrl and Alt are the joystick.</param>
    /// <param name="localKeys">The keys pressed now on the CPC (the gamepads are seen there).</param>
    public NetRemapWindow(IEnumerable<NetKeyRemap> lines, int layout, bool keyboardJoystick, Func<Task<byte[]>> localKeys)
    {
        _layout = layout;
        _keyboardJoystick = keyboardJoystick;
        _localKeys = localKeys;
        Title = Lang.T("NetRemap.Title");
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        List<NetKeyRemap> list = lines?.ToList() ?? [];
        // the joystick always there, then the other lines
        foreach (byte k in DefaultKeys)
        {
            NetKeyRemap line = list.FirstOrDefault(l => l.From == k);
            AddRow(k, line?.To ?? -1);
        }
        foreach (NetKeyRemap l in list.Where(l => l.From < 0 || !DefaultKeys.Contains((byte)l.From)))
            if (l.From >= 0 || l.To >= 0)
                AddRow(l.From, l.To);

        Button add = new() { Content = "+", MinWidth = 40, HorizontalContentAlignment = HorizontalAlignment.Center, FontWeight = FontWeight.Bold };
        ToolTip.SetTip(add, Lang.T("NetRemap.Add"));
        add.Click += (_, _) =>
        {
            Row r = AddRow(-1, -1);
            StartWait(r, true);
        };
        Button ok = new() { Content = "OK", MinWidth = 100, IsDefault = true };
        ok.Click += (_, _) =>
        {
            Result = Lines();
            Close();
        };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), MinWidth = 100 };
        cancel.Click += (_, _) => Close();

        Grid header = new() { ColumnDefinitions = new ColumnDefinitions("200,Auto,200,Auto"), ColumnSpacing = 10 };
        void Head(int col, string text)
        {
            TextBlock t = new() { Text = text, FontWeight = FontWeight.SemiBold };
            Grid.SetColumn(t, col);
            header.Children.Add(t);
        }
        Head(0, Lang.T("NetRemap.Pressed"));
        Head(1, ">");
        Head(2, Lang.T("NetRemap.Sent"));

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            MaxWidth = 640,
            Children =
            {
                new TextBlock { Text = Lang.T("NetRemap.Text"), TextWrapping = TextWrapping.Wrap },
                header,
                _grid,
                add,
                _status,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
            },
        };

        // the keys go to the box that waits (before the buttons: SPACE and RETURN must not click them)
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) =>
        {
            // the release of the key just taken does not click the box (SPACE): it would wait again
            if (_waitRow != null || e.PhysicalKey == _taken)
            {
                e.Handled = true;
                _taken = PhysicalKey.None;
            }
        }, RoutingStrategies.Tunnel);
        _poll.Tick += async (_, _) => await PollJoystick();
        Closed += (_, _) => _poll.Stop();
    }

    Row AddRow(int from, int to)
    {
        Row row = new() { From = from, To = to };
        int index = _rows.Count;
        _rows.Add(row);
        _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        row.FromButton = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
        row.ToButton = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
        row.FromButton.Click += (_, _) => StartWait(row, true);
        row.ToButton.Click += (_, _) => StartWait(row, false);
        TextBlock arrow = new() { Text = ">", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Bold };
        Button clear = new() { Content = Lang.T("NetRemap.Clear") };
        clear.Click += (_, _) =>
        {
            if (_waitRow == row)
                StopWait();
            row.To = -1;
            Show(row);
        };
        void Put(Control c, int col)
        {
            Grid.SetRow(c, index);
            Grid.SetColumn(c, col);
            _grid.Children.Add(c);
        }
        Put(row.FromButton, 0);
        Put(arrow, 1);
        Put(row.ToButton, 2);
        Put(clear, 3);
        Show(row);
        return row;
    }

    void Show(Row row)
    {
        string wait = Lang.T("NetRemap.PressKey");
        row.FromButton.Content = _waitRow == row && _waitLeft ? wait : row.From < 0 ? "…" : KeyName(row.From);
        row.ToButton.Content = _waitRow == row && !_waitLeft ? wait : row.To < 0 ? "" : KeyName(row.To);
    }

    /// <summary>The lines with a key pressed (a line without key sent is kept: it does nothing).</summary>
    List<NetKeyRemap> Lines() =>
        _rows.Where(r => r.From >= 0).Select(r => new NetKeyRemap { From = r.From, To = r.To }).ToList();

    /// <summary>The remapping used by the machine: the lines with the two keys.</summary>
    public static List<(byte From, byte To)> Active(IEnumerable<NetKeyRemap> lines) =>
        (lines ?? Enumerable.Empty<NetKeyRemap>()).Where(l => l.From is >= 0 and < 160 && l.To is >= 0 and < 160)
            .Select(l => ((byte)l.From, (byte)l.To)).ToList();

    // ------------------------------------------------------------------ waiting for a key
    async void StartWait(Row row, bool left)
    {
        Row old = _waitRow;
        _waitRow = row;
        _waitLeft = left;
        if (old != null && old != row)
            Show(old);
        Show(row);
        // the keys come to this window (its box has the focus)
        (left ? row.FromButton : row.ToButton).Focus();
        _status.Text = Lang.T(left ? "NetRemap.WaitPressed" : "NetRemap.WaitSent");
        // the gamepad: what is pressed from now
        try
        {
            _baseline = await _localKeys();
        }
        catch (Exception)
        {
            _baseline = null;
        }
        if (_waitRow == row)
            _poll.Start();
    }

    void StopWait()
    {
        Row row = _waitRow;
        _waitRow = null;
        _poll.Stop();
        _status.Text = "";
        if (row != null)
            Show(row);
    }

    void Assign(int code)
    {
        Row row = _waitRow;
        if (row == null)
            return;
        if (_waitLeft)
            row.From = code;
        else
            row.To = code;
        // the same key pressed twice: one line only
        if (_waitLeft)
            foreach (Row other in _rows.Where(r => r != row && r.From == code))
            {
                other.From = -1;
                Show(other);
            }
        StopWait();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (_waitRow == null || e.PhysicalKey == PhysicalKey.None)
            return;
        e.Handled = true;
        _taken = e.PhysicalKey;
        KeyboardMapper.NoteSymbol(e.PhysicalKey, e.KeySymbol);
        // keyboard as joystick: the arrows, left Ctrl and Alt are the joystick (on the left: what is pressed)
        if (_keyboardJoystick && _waitLeft)
        {
            int joy = e.PhysicalKey switch
            {
                PhysicalKey.ArrowUp => M(9, 0),
                PhysicalKey.ArrowDown => M(9, 1),
                PhysicalKey.ArrowLeft => M(9, 2),
                PhysicalKey.ArrowRight => M(9, 3),
                PhysicalKey.ControlLeft => M(9, 4),
                PhysicalKey.AltLeft => M(9, 5),
                _ => -1,
            };
            if (joy >= 0)
            {
                Assign(joy);
                return;
            }
        }
        if (KeyboardMapper.TryGetCpcKey(e.PhysicalKey, out byte code))
            Assign(code);
        else
            _status.Text = Lang.F("NetRemap.NotACpcKey", KeyboardMapper.Name(e.PhysicalKey));
    }

    /// <summary>A gamepad (or the touch joystick) pressed while waiting: its direction or its button.</summary>
    async Task PollJoystick()
    {
        if (_polling || _waitRow == null || _baseline == null)
            return;
        _polling = true;
        try
        {
            byte[] now = await _localKeys();
            if (now == null || _waitRow == null)
                return;
            for (int line = 0; line < 10; line++)
            {
                int pressed = _baseline[line] & ~now[line];      // bits that went to 0
                for (int bit = 0; bit < 8; bit++)
                    if ((pressed & (1 << bit)) != 0)
                    {
                        Assign(M(line, bit));
                        return;
                    }
                _baseline[line] = now[line];                     // released keys: may be pressed again
            }
        }
        catch (Exception)
        {
        }
        finally
        {
            _polling = false;
        }
    }

    // ------------------------------------------------------------------ names
    /// <summary>Name of a key of the CPC (matrix code) on the keyboard of the machine, or of the joystick.</summary>
    public string KeyName(int code)
    {
        int line = code >> 4, bit = code & 15;
        if (line == 9 && bit < 6)
            return Lang.T(bit switch
            {
                0 => "NetRemap.JoyUp",
                1 => "NetRemap.JoyDown",
                2 => "NetRemap.JoyLeft",
                3 => "NetRemap.JoyRight",
                4 => "NetRemap.JoyFire1",
                _ => "NetRemap.JoyFire2",
            });
        int index = line * 8 + bit;
        string[] normal = _layout switch
        {
            1 => CpcKeyboardLayouts.FR,
            2 => CpcKeyboardLayouts.SP,
            _ => CpcKeyboardLayouts.UK
        };
        if (index < 0 || index >= normal.Length)
            return $"&{code:X2}";
        string[] shift = _layout switch
        {
            1 => CpcKeyboardLayouts.FRShift,
            2 => CpcKeyboardLayouts.SPShift,
            _ => CpcKeyboardLayouts.UKShift
        };
        string n = normal[index], s = shift[index];
        if (n.Length == 0)
            return code == M(5, 7) ? Lang.T("KeyboardMapper.Space") : $"&{code:X2}";
        if (n.Length > 1 && string.Equals(n, s, StringComparison.Ordinal))
            return n;               // ESC, f7, CONTROL...
        if (string.Equals(n, s, StringComparison.OrdinalIgnoreCase))
            return n.ToUpperInvariant();  // letters
        return $"{s}  {n}";                                                                        // as on the keycap
    }

    // ------------------------------------------------------------------ tests
    public void PressForTest(int row, bool left, int code)
    {
        _waitRow = _rows[row];
        _waitLeft = left;
        Assign(code);
    }
    public void AddRowForTest() => AddRow(-1, -1);
    public void OkForTest()
    {
        Result = Lines();
        Close();
    }
}
