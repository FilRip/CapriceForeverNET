// Outils > Éditeur d'entrées/sorties (TFormINOUTEditor of the original, "Input/Output decoder"): what an OUT or
// an IN does on the CPC. The port (A15-A0) and the value (D7-D0) are chosen bit by bit or typed in hexadecimal; the
// circuits selected and the operation are explained below, with the current state of the machine. For an IN the
// value is read on the port. "Instruction à PC" takes the IN or OUT at PC; "Suivre PC" does it again at each frame
// and at each step of the debugger (the window follows the program).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class IoEditorWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));

    readonly EmulatorRunner _runner;
    readonly ComboBox _direction = new() { ItemsSource = new[] { Lang.T("IoEditor.OUTWrite"), Lang.T("IoEditor.Read") }, SelectedIndex = 0, MinWidth = 150 };
    readonly ToggleButton[] _portBits = new ToggleButton[16];
    readonly ToggleButton[] _valueBits = new ToggleButton[8];
    readonly TextBox _port = new() { FontFamily = Mono, Width = 90 };
    readonly TextBox _value = new() { FontFamily = Mono, Width = 70 };
    readonly CheckBox _follow = new() { Content = Lang.T("Debugger.FollowPC") };
    readonly TextBlock _instruction = new() { FontFamily = Mono, Foreground = Dim };
    readonly SelectableTextBlock _operations = new() { FontFamily = Mono, FontSize = 13, TextWrapping = TextWrapping.Wrap };
    readonly DispatcherTimer _timer;
    ushort _portValue = 0x7F00;
    byte _val;
    int _lastPc = -1;
    bool _filling, _busy;

    public IoEditorWindow(MainWindow main, EmulatorRunner runner)
    {
        _runner = runner;
        Title = Lang.T("IoEditor.InputOutputEditor");
        Icon = main.Icon;
        Width = 880;
        Height = 560;
        MinWidth = 820;
        MinHeight = 400;

        // A15 ... A0 and D7 ... D0, the bits at 1 lit
        StackPanel portRow = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (int b = 15; b >= 0; b--)
        {
            int bit = b;
            ToggleButton t = BitButton($"A{b}");
            t.Click += (_, _) => SetPort((ushort)(_portValue ^ (1 << bit)));
            _portBits[b] = t;
            portRow.Children.Add(t);
            if (b % 4 == 0 && b > 0)
                portRow.Children.Add(new Border { Width = 8 });
        }
        StackPanel valueRow = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (int b = 7; b >= 0; b--)
        {
            int bit = b;
            ToggleButton t = BitButton($"D{b}");
            t.Click += (_, _) => SetValue((byte)(_val ^ (1 << bit)));
            _valueBits[b] = t;
            valueRow.Children.Add(t);
            if (b == 4)
                valueRow.Children.Add(new Border { Width = 8 });
        }
        ToolTip.SetTip(portRow, Lang.T("IoEditor.AddressLinesPortChipChosenWhenLine0")
                                + Lang.T("IoEditor.A13UpperROMA12PrinterA11PPIA10A7Disk"));

        _port.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                ApplyPort();
        };
        _port.LostFocus += (_, _) => ApplyPort();
        _value.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                ApplyValue();
        };
        _value.LostFocus += (_, _) => ApplyValue();
        _direction.SelectionChanged += async (_, _) =>
        {
            if (!_filling)
                await Update();
        };

        Button peek = new() { Content = Lang.T("IoEditor.InstructionPC") };
        peek.Click += async (_, _) => await PeekPc(force: true);
        ToolTip.SetTip(peek, Lang.T("IoEditor.TakesPortValueOUTInstructionAddress"));
        ToolTip.SetTip(_follow, Lang.T("IoEditor.TakesInstructionPCAgainEachFrameEach"));

        Control Row(string label, params Control[] items)
        {
            StackPanel p = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
            p.Children.Add(new TextBlock { Text = label, Width = 70, VerticalAlignment = VerticalAlignment.Center });
            foreach (Control c in items)
                p.Children.Add(c);
            return p;
        }
        StackPanel top = new()
        {
            Spacing = 8,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _direction, peek, _follow, _instruction } },
                Row(Lang.T("IoEditor.Port"), _port, portRow),
                Row(Lang.T("IoEditor.Value"), _value, valueRow),
                new TextBlock { Text = Lang.T("IoEditor.Operations"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) },
            },
        };
        foreach (Control c in new Control[] { _follow, _instruction, _port, _value })
            c.VerticalAlignment = VerticalAlignment.Center;
        DockPanel root = new() { Margin = new Thickness(12) };
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 4, 0, 0),
            Child = new ScrollViewer { Content = _operations },
        });
        Content = root;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Background, async (_, _) =>
        {
            // as the original: the instruction at PC when following, or when the machine is paused (step by step)
            if (_follow.IsChecked == true || _runner.Paused)
                await PeekPc(force: false);
        });
        Opened += async (_, _) =>
        {
            ShowBits();
            await Update();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    static ToggleButton BitButton(string text) => new()
    {
        Content = text,
        FontFamily = Mono,
        FontSize = 11,
        Padding = new Thickness(0),
        Width = 34,
        Height = 28,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    bool Output => _direction.SelectedIndex != 1;

    // ------------------------------------------------------------------ test helpers
    public Task SetForTest(ushort port, byte value, bool output)
    {
        _filling = true;
        _direction.SelectedIndex = output ? 0 : 1;
        _filling = false;
        _portValue = port;
        _val = value;
        return Update();
    }
    public Task PeekForTest() => PeekPc(force: true);
    public string OperationsForTest => _operations.Text;
    public (ushort Port, byte Value, bool Output, string Instruction) StateForTest => (_portValue, _val, Output, _instruction.Text);

    // ------------------------------------------------------------------ port and value
    void SetPort(ushort port)
    {
        _portValue = port;
        _ = Update();
    }
    void SetValue(byte value)
    {
        _val = value;
        _ = Update();
    }

    static bool TryHex(string text, int max, out int v)
    {
        string t = (text ?? "").Trim().TrimStart('&', '#', '$');
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            t = t[2..];
        return int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= max;
    }

    void ApplyPort()
    {
        if (TryHex(_port.Text, 0xFFFF, out int v) && v != _portValue)
            SetPort((ushort)v);
        else
            _port.Text = $"&{_portValue:X4}";
    }

    void ApplyValue()
    {
        if (!Output)
        {
            _value.Text = $"&{_val:X2}";
            return;
        }      // IN: the value is read on the port
        if (TryHex(_value.Text, 0xFF, out int v) && v != _val)
            SetValue((byte)v);
        else
            _value.Text = $"&{_val:X2}";
    }

    void ShowBits()
    {
        for (int b = 0; b < 16; b++)
            Light(_portBits[b], (_portValue & (1 << b)) != 0);
        for (int b = 0; b < 8; b++)
        {
            Light(_valueBits[b], (_val & (1 << b)) != 0);
            _valueBits[b].IsEnabled = Output;
        }
        if (!_port.IsFocused)
            _port.Text = $"&{_portValue:X4}";
        if (!_value.IsFocused)
            _value.Text = $"&{_val:X2}";
        _value.IsReadOnly = !Output;
    }

    static void Light(ToggleButton t, bool on) => t.IsChecked = on;      // bit at 1: button pressed (accent colour)

    /// <summary>For an IN the value is read on the port; then the explanation of the operation.</summary>
    async Task Update()
    {
        ushort port = _portValue;
        byte value = _val;
        bool output = Output;
        (byte? Read, List<string> Lines) r = await _runner.InvokeAsync(m =>
        {
            byte? read = output ? value : m.ReadPort(port);
            return (Read: read, Lines: m.DecodeIo(port, read ?? 0xFF, output));
        });
        if (r.Lines == null)
        {
            _operations.Text = Lang.T("ActionReplay.NoMachineRunning");
            return;
        }
        if (!output)
            _val = r.Read ?? 0xFF;
        ShowBits();
        _operations.Text = string.Join(Environment.NewLine, r.Lines);
    }

    /// <summary>The IN or OUT instruction at PC (only when PC has changed, unless asked).</summary>
    async Task PeekPc(bool force)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            IoInstruction io = await _runner.InvokeAsync(m => m.IoAtPc());
            if (io.Text == null)
                return;
            if (!force && io.PC == _lastPc)
                return;
            _lastPc = io.PC;
            if (!io.IsIo)
            {
                _instruction.Text = Lang.F("IoEditor.PCNotOUT", io.PC, io.Text);
                return;
            }
            _instruction.Text = $"PC = &{io.PC:X4} : {io.Text}";
            _filling = true;
            _direction.SelectedIndex = io.Output ? 0 : 1;
            _filling = false;
            _portValue = io.Port;
            _val = io.Value;
            await Update();
        }
        finally
        {
            _busy = false;
        }
    }
}
