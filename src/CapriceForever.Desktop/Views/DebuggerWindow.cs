// Z80 debugger: disassembly, registers, stack, memory, breakpoints, step by step.
// Every access to the machine goes through the emulation thread (EmulatorRunner.InvokeAsync).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class DebuggerWindow : Window
{
    // number of disassembled lines: follows the height of the list (window resized)
    int DasmLines = 36;
    const double DasmLineHeight = 19;
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

    readonly EmulatorRunner _runner;
    readonly MainWindow _main;
    readonly List<DebugBreakpoint> _breakpoints = new();   // kept here: reapplied to each new machine
    readonly DispatcherTimer _timer;

    readonly ListBox _dasm = new() { FontFamily = Mono, FontSize = 13, Padding = new Thickness(0, 19, 0, 0) };   // empty line at the top
    readonly Grid _registers = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), HorizontalAlignment = HorizontalAlignment.Left };
    readonly Dictionary<string, TextBlock> _regCells = new();
    readonly TextBlock _regInfo = new() { FontFamily = Mono, FontSize = 13 };
    Z80State _lastRegs;
    readonly TextBlock _stack = new() { FontFamily = Mono, FontSize = 13 };
    readonly TextBlock _memory = new() { FontFamily = Mono, FontSize = 13 };
    readonly ListBox _bpList = new() { FontFamily = Mono, FontSize = 12, MinHeight = 80 };
    readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly Button _runButton = new();
    readonly TextBox _dasmAddress = new() { Width = 80, Watermark = "&0000" };
    readonly CheckBox _followPc = new() { Content = "Suivre PC", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox _memAddress = new() { Width = 80, Text = "&0000" };
    readonly TextBox _pokeAddress = new() { Width = 80, Watermark = "adresse" };
    readonly TextBox _pokeValue = new() { Width = 60, Watermark = "octet" };
    readonly ComboBox _regName = new() { ItemsSource = new[] { "PC", "SP", "AF", "BC", "DE", "HL", "IX", "IY", "AF'", "BC'", "DE'", "HL'" }, SelectedIndex = 0, Width = 80 };
    readonly TextBox _regValue = new() { Width = 80, Watermark = "&0000" };
    readonly ComboBox _bpKind = new() { ItemsSource = new[] { "Exécution", "Lecture", "Écriture" }, SelectedIndex = 0, Width = 110 };
    readonly TextBox _bpAddress = new() { Width = 80, Watermark = "&0000" };

    ushort _dasmStart;
    ushort _memStart;
    List<CpcMachine.DasmLine> _lines = new();
    bool _refreshing;

    public DebuggerWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = "Débogueur Z80";
        Width = 1180;
        Height = 760;
        Icon = main.Icon;

        _runner.BreakpointReached += OnBreakpointReached;
        _runner.MachineStarted += OnMachineStarted;
        Closed += (_, _) =>
        {
            _timer.Stop();
            _runner.BreakpointReached -= OnBreakpointReached;
            _runner.MachineStarted -= OnMachineStarted;
        };

        // compact lines in the lists (disassembly, breakpoints)
        Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<ListBoxItem>(x))
        {
            Setters =
            {
                new Avalonia.Styling.Setter(ListBoxItem.PaddingProperty, new Thickness(6, 1)),
                new Avalonia.Styling.Setter(ListBoxItem.MinHeightProperty, 0.0),
            },
        });
        Content = BuildLayout();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, async (_, _) =>
        {
            if (!_runner.Paused) await RefreshAsync();
        });
        _timer.Start();
        Opened += async (_, _) => await RefreshAsync(centerOnPc: true);
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    // ------------------------------------------------------------------ layout
    Control BuildLayout()
    {
        Button B(string text, string tip, Func<Task> action)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 0) };
            ToolTip.SetTip(b, tip);
            b.Click += async (_, _) => await action();
            return b;
        }
        BuildRegisterCells();
        _regName.SelectionChanged += (_, _) => ShowSelectedRegister();
        _runButton.Click += async (_, _) => await ToggleRun();
        ToolTip.SetTip(_runButton, "F5");
        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(8),
            Children =
            {
                _runButton,
                B("Pas à pas (F7)", "Exécute une instruction", StepInto),
                B("Pas par-dessus (F8)", "Exécute un CALL, RST, DJNZ ou LDIR... d'un seul coup", StepOver),
                B("Jusqu'à la ligne sélectionnée (F4)", "Exécute jusqu'à la ligne sélectionnée du désassemblage", RunToCursor),
                B("Point d'arrêt (F9)", "Ajoute ou retire un point d'arrêt sur la ligne sélectionnée (ou double-clic)", ToggleBreakpointAtCursor),
                _status,
            },
        };

        // disassembly
        _dasm.DoubleTapped += async (_, _) => await ToggleBreakpointAtCursor();
        _dasm.PointerWheelChanged += async (_, e) =>
        {
            e.Handled = true;
            _followPc.IsChecked = false;
            await ScrollDasm(e.Delta.Y < 0 ? 3 : -3);
        };
        var go = new Button { Content = "Aller" };
        go.Click += async (_, _) => await GoTo();
        _dasmAddress.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await GoTo(); };
        var dasmPanel = new DockPanel
        {
            Children =
            {
                Dock(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 4),
                    Children = { Label("Désassemblage"), _dasmAddress, go, _followPc },
                }, Avalonia.Controls.Dock.Top),
                _dasm,
            },
        };

        // registers + stack
        var setReg = new Button { Content = "Modifier" };
        setReg.Click += async (_, _) => await SetRegister();
        var regPanel = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                Label("Registres (double-clic pour modifier)"), _registers, _regInfo,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _regName, _regValue, setReg } },
                Label("Pile"), _stack,
            },
        };

        // memory
        _memAddress.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await MemGoTo(); };
        var memGo = new Button { Content = "Aller" };
        memGo.Click += async (_, _) => await MemGoTo();
        var poke = new Button { Content = "Écrire" };
        poke.Click += async (_, _) => await Poke();
        _memory.PointerWheelChanged += async (_, e) =>
        {
            e.Handled = true;
            _memStart = (ushort)(_memStart + (e.Delta.Y < 0 ? 0x40 : -0x40));
            await RefreshAsync();
        };
        var memPanel = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Label("Mémoire (vue du Z80)"), _memAddress, memGo, _pokeAddress, _pokeValue, poke } },
                new Border { Background = Brushes.Transparent, Child = _memory },
            },
        };

        // breakpoints
        var addBp = new Button { Content = "Ajouter" };
        addBp.Click += async (_, _) => await AddBreakpoint();
        var delBp = new Button { Content = "Supprimer" };
        delBp.Click += async (_, _) => await RemoveSelectedBreakpoint();
        var clearBp = new Button { Content = "Tout supprimer" };
        clearBp.Click += async (_, _) => { _breakpoints.Clear(); await PushBreakpoints(); };
        // the list of breakpoints takes the remaining height of the window
        var bpPanel = new DockPanel
        {
            Children =
            {
                Dock(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 4),
                    Children = { Label("Points d'arrêt"), _bpKind, _bpAddress, addBp, delBp, clearBp },
                }, Avalonia.Controls.Dock.Top),
                _bpList,
            },
        };

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), Margin = new Thickness(12, 0, 0, 0) };
        memPanel.Margin = new Thickness(0, 12);
        Grid.SetRow(memPanel, 1);
        Grid.SetRow(bpPanel, 2);
        right.Children.Add(regPanel);
        right.Children.Add(memPanel);
        right.Children.Add(bpPanel);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("440,*"), Margin = new Thickness(8, 0, 8, 8) };
        grid.Children.Add(dasmPanel);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        // the disassembly takes the whole height: more lines when the window is taller
        _dasm.SizeChanged += async (_, e) =>
        {
            int lines = Math.Max(8, (int)((e.NewSize.Height - DasmLineHeight) / DasmLineHeight) - 1);
            if (lines == DasmLines) return;
            DasmLines = lines;
            await RefreshAsync();
        };
        return new DockPanel { Children = { Dock(toolbar, Avalonia.Controls.Dock.Top), grid } };
    }

    static Control Dock(Control c, Avalonia.Controls.Dock d) { DockPanel.SetDock(c, d); return c; }
    static TextBlock Label(string t) => new() { Text = t, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    // ------------------------------------------------------------------ helpers
    /// <summary>Address in hexadecimal: "&1234", "#1234", "$1234", "0x1234" or "1234".</summary>
    static bool TryParseAddress(string text, out ushort value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string t = text.Trim();
        if (t.StartsWith("&") || t.StartsWith("#") || t.StartsWith("$")) t = t[1..];
        else if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        if (!uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) || v > 0xFFFF) return false;
        value = (ushort)v;
        return true;
    }

    void OnMachineStarted(CpcMachine m)
    {
        // new machine (model change, snapshot...): same breakpoints
        foreach (var bp in _breakpoints) m.AddBreakpoint(bp);
    }

    void OnBreakpointReached() => Dispatcher.UIThread.Post(async () =>
    {
        _main.SyncPause();
        _followPc.IsChecked = true;
        if (!IsVisible) Show();
        Activate();
        await RefreshAsync(centerOnPc: true, reason: "Arrêt sur point d'arrêt");
    });

    async void OnKey(object sender, KeyEventArgs e)
    {
        // the debugger keys must not reach the CPC or the main window
        var action = CommandFor(e.Key);
        if (action == null) return;
        e.Handled = true;
        await action();
    }

    /// <summary>Runs the command of a debugger key (F4, F5, F7, F8, F9).</summary>
    public Task RunCommand(Key key) => CommandFor(key)?.Invoke() ?? Task.CompletedTask;

    Func<Task> CommandFor(Key key) => key switch
        {
            Key.F5 => ToggleRun,
            Key.F7 => StepInto,
            Key.F8 => StepOver,
            Key.F4 => RunToCursor,
            Key.F9 => ToggleBreakpointAtCursor,
            _ => null,
        };

    // ------------------------------------------------------------------ commands
    async Task ToggleRun()
    {
        if (_runner.Paused)
        {
            _main.SetPaused(false);
            _status.Text = "En cours d'exécution";
        }
        else
        {
            _main.SetPaused(true);
            await _runner.InvokeAsync(m => { _runner.PublishNow(); return 0; });
            await RefreshAsync(centerOnPc: true, reason: "Pause");
        }
        UpdateRunButton();
    }

    async Task StepInto()
    {
        if (!_runner.Paused) { await ToggleRun(); return; }
        await _runner.InvokeAsync(m => { m.StepInstruction(); _runner.PublishNow(); return 0; });
        await RefreshAsync(centerOnPc: true, reason: "Pas à pas");
    }

    async Task StepOver()
    {
        if (!_runner.Paused) { await ToggleRun(); return; }
        bool run = await _runner.InvokeAsync(m =>
        {
            if (m.PrepareStepOver()) return true;
            m.StepInstruction();
            _runner.PublishNow();
            return false;
        });
        if (run) { _main.SetPaused(false); _status.Text = "Exécution jusqu'à l'instruction suivante..."; UpdateRunButton(); }
        else await RefreshAsync(centerOnPc: true, reason: "Pas par-dessus");
    }

    async Task RunToCursor()
    {
        if (_dasm.SelectedIndex < 0 || _dasm.SelectedIndex >= _lines.Count) return;
        ushort target = _lines[_dasm.SelectedIndex].Address;
        await _runner.InvokeAsync(m => { m.PrepareRunTo(target); return 0; });
        _main.SetPaused(false);
        _status.Text = $"Exécution jusqu'à &{target:X4}...";
        UpdateRunButton();
    }

    async Task ToggleBreakpointAtCursor()
    {
        if (_dasm.SelectedIndex < 0 || _dasm.SelectedIndex >= _lines.Count) return;
        ushort address = _lines[_dasm.SelectedIndex].Address;
        int index = _dasm.SelectedIndex;
        var existing = _breakpoints.FirstOrDefault(b => b.Kind == BreakpointKind.Execute && b.Address == address);
        if (existing != null) _breakpoints.Remove(existing);
        else _breakpoints.Add(await _runner.InvokeAsync(m => m.CreateBreakpoint(BreakpointKind.Execute, address)));
        await PushBreakpoints();
        _dasm.SelectedIndex = index;
    }

    async Task AddBreakpoint()
    {
        if (!TryParseAddress(_bpAddress.Text, out ushort address)) { _status.Text = "Adresse invalide"; return; }
        var kind = (BreakpointKind)Math.Max(0, _bpKind.SelectedIndex);
        var bp = await _runner.InvokeAsync(m => m.CreateBreakpoint(kind, address));
        if (bp != null && !_breakpoints.Contains(bp)) _breakpoints.Add(bp);
        await PushBreakpoints();
    }

    async Task RemoveSelectedBreakpoint()
    {
        int i = _bpList.SelectedIndex;
        if (i < 0 || i >= _breakpoints.Count) return;
        _breakpoints.RemoveAt(i);
        await PushBreakpoints();
    }

    async Task PushBreakpoints()
    {
        var copy = _breakpoints.ToList();
        await _runner.InvokeAsync(m => { m.ClearBreakpoints(); foreach (var bp in copy) m.AddBreakpoint(bp); return 0; });
        await RefreshAsync();
    }

    async Task GoTo()
    {
        if (!TryParseAddress(_dasmAddress.Text, out ushort a)) { _status.Text = "Adresse invalide"; return; }
        _followPc.IsChecked = false;
        _dasmStart = a;
        await RefreshAsync();
    }

    async Task MemGoTo()
    {
        if (!TryParseAddress(_memAddress.Text, out ushort a)) { _status.Text = "Adresse invalide"; return; }
        _memStart = (ushort)(a & 0xFFF0);
        await RefreshAsync();
    }

    async Task Poke()
    {
        if (!TryParseAddress(_pokeAddress.Text, out ushort a) || !TryParseAddress(_pokeValue.Text, out ushort v) || v > 0xFF)
        { _status.Text = "Adresse ou octet invalide"; return; }
        await _runner.InvokeAsync(m => { m.PokeZ80(a, (byte)v); return 0; });
        await RefreshAsync();
    }

    async Task SetRegister()
    {
        if (!TryParseAddress(_regValue.Text, out ushort v)) { _status.Text = "Valeur invalide"; return; }
        string name = _regName.SelectedItem as string ?? "PC";
        await _runner.InvokeAsync(m => m.SetRegister(name, v));
        await RefreshAsync(centerOnPc: name == "PC");
    }

    async Task ScrollDasm(int lines)
    {
        ushort start = _dasmStart;
        _dasmStart = await _runner.InvokeAsync(m =>
        {
            if (lines > 0)
            {
                ushort a = start;
                for (int i = 0; i < lines; i++) a = (ushort)(a + m.Disassemble(a).Length);
                return a;
            }
            return m.DisassemblyStartBefore(start, -lines);
        });
        await RefreshAsync();
    }

    void UpdateRunButton() => _runButton.Content = _runner.Paused ? "Continuer (F5)" : "Pause (F5)";

    // ------------------------------------------------------------------ refresh
    sealed record Snapshot(Z80State Regs, string Mapping, List<CpcMachine.DasmLine> Lines, ushort DasmStart,
                           string Stack, string Memory, List<DebugBreakpoint> Breakpoints);

    // a refresh asked while another one runs is done right after it (never lost: breakpoint, step...)
    bool _pendingRefresh, _pendingCenter;
    string _pendingReason;

    async Task RefreshAsync(bool centerOnPc = false, string reason = null)
    {
        if (_refreshing)
        {
            _pendingRefresh = true;
            _pendingCenter |= centerOnPc;
            _pendingReason = reason ?? _pendingReason;
            return;
        }
        _refreshing = true;
        try
        {
            await DoRefreshAsync(centerOnPc, reason);
            while (_pendingRefresh)
            {
                bool c = _pendingCenter;
                string r = _pendingReason;
                _pendingRefresh = _pendingCenter = false;
                _pendingReason = null;
                await DoRefreshAsync(c, r);
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    async Task DoRefreshAsync(bool centerOnPc, string reason)
    {
        {
            bool follow = _followPc.IsChecked == true;
            ushort dasmStart = _dasmStart, memStart = _memStart;
            var snap = await _runner.InvokeAsync(m =>
            {
                var r = m.GetZ80State();
                ushort start = dasmStart;
                if (centerOnPc || follow)
                {
                    // keep PC visible, a few lines from the top
                    var cur = m.Disassemble(start, DasmLines);
                    int idx = cur.FindIndex(l => l.Address == r.PC);
                    if (centerOnPc || idx < 0 || idx > DasmLines - 6) start = m.DisassemblyStartBefore(r.PC, 6);
                }
                var sb = new StringBuilder();
                for (int i = 0; i < 8; i++)
                {
                    ushort a = (ushort)(r.SP + i * 2);
                    ushort w = (ushort)(m.PeekZ80(a) | m.PeekZ80((ushort)(a + 1)) << 8);
                    sb.AppendLine($"{a:X4}  {w:X4}{(i == 0 ? "  <- SP" : "")}");
                }
                return new Snapshot(r, m.MappingAt(r.PC), m.Disassemble(start, DasmLines), start, sb.ToString(),
                                    m.HexDump(memStart, 16), m.Breakpoints.ToList());
            });
            if (snap == null) return;
            _dasmStart = snap.DasmStart;
            _lines = snap.Lines;
            var bpSet = snap.Breakpoints.Where(b => b.Kind == BreakpointKind.Execute).Select(b => b.Address).ToHashSet();
            int selected = _dasm.SelectedIndex;
            _dasm.ItemsSource = snap.Lines.Select(l =>
                $"{(bpSet.Contains(l.Address) ? "●" : " ")}{(l.Address == snap.Regs.PC ? "▶" : " ")} {l.Address:X4}  {l.Bytes,-12} {l.Text}").ToList();
            int pcIndex = snap.Lines.FindIndex(l => l.Address == snap.Regs.PC);
            _dasm.SelectedIndex = centerOnPc && pcIndex >= 0 ? pcIndex : Math.Min(selected, snap.Lines.Count - 1);
            ShowRegisters(snap.Regs, snap.Mapping);
            _stack.Text = snap.Stack;
            _memory.Text = snap.Memory;
            _bpList.ItemsSource = _breakpoints.Select(b => b.Description).ToList();
            if (reason != null) _status.Text = $"{reason} : PC = &{snap.Regs.PC:X4} ({snap.Mapping})";
            else if (_runner.Paused && string.IsNullOrEmpty(_status.Text)) _status.Text = "En pause";
            UpdateRunButton();
        }
    }

    // Registers: one cell per register; a double-click selects it in the "Modifier" list below
    static readonly string[,] RegisterLayout =
    {
        { "AF", "AF'", "Flags" },
        { "BC", "BC'", "IX" },
        { "DE", "DE'", "IY" },
        { "HL", "HL'", "SP" },
        { "PC", "I", "R" },
    };

    void BuildRegisterCells()
    {
        for (int row = 0; row < RegisterLayout.GetLength(0); row++)
        {
            _registers.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int col = 0; col < 3; col++)
            {
                string name = RegisterLayout[row, col];
                var cell = new TextBlock
                {
                    FontFamily = Mono, FontSize = 13, Margin = new Thickness(0, 0, 18, 0),
                    Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand),
                };
                cell.DoubleTapped += (_, _) => SelectRegister(name);
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, col);
                _registers.Children.Add(cell);
                _regCells[name] = cell;
            }
        }
    }

    /// <summary>Selects a register in the "Modifier" list (double-click on the register).</summary>
    void SelectRegister(string name)
    {
        var items = (string[])_regName.ItemsSource;
        int i = Array.IndexOf(items, name);
        if (i < 0) return;                     // I, R, flags: not editable here
        _regName.SelectedIndex = i;
        ShowSelectedRegister();
        _regValue.Focus();
        _regValue.SelectAll();
    }

    static ushort RegisterValue(Z80State r, string name) => name switch
    {
        "AF" => r.AF, "BC" => r.BC, "DE" => r.DE, "HL" => r.HL, "IX" => r.IX, "IY" => r.IY,
        "SP" => r.SP, "PC" => r.PC, "AF'" => r.AF2, "BC'" => r.BC2, "DE'" => r.DE2, "HL'" => r.HL2,
        _ => 0,
    };

    /// <summary>Current value of the selected register in the edit box.</summary>
    void ShowSelectedRegister()
    {
        if (_regName.SelectedItem is string name) _regValue.Text = $"&{RegisterValue(_lastRegs, name):X4}";
    }

    void ShowRegisters(Z80State r, string mapping)
    {
        bool changedSelectedValue = _regName.SelectedItem is string sel
            && _regValue.Text == $"&{RegisterValue(_lastRegs, sel):X4}";
        _lastRegs = r;
        byte f = (byte)r.AF;
        const string names = "SZ5H3PNC";
        var fl = new StringBuilder(8);
        for (int i = 0; i < 8; i++) fl.Append((f & (0x80 >> i)) != 0 ? names[i] : '-');
        foreach (var (name, cell) in _regCells)
        {
            cell.Text = name switch
            {
                "Flags" => $"F   {fl}",
                "I" => $"I   {r.I:X2}",
                "R" => $"R   {r.R:X2}",
                _ => $"{name,-3} {RegisterValue(r, name):X4}",
            };
        }
        _regInfo.Text = $"IM  {r.IM}      IFF1 {(r.IFF1 ? 1 : 0)}  IFF2 {(r.IFF2 ? 1 : 0)}{(r.Halt ? "  HALT" : "")}\nPC dans : {mapping}";
        // the edit box follows the register as long as the user has not typed another value
        if (changedSelectedValue || string.IsNullOrEmpty(_regValue.Text)) ShowSelectedRegister();
    }
}
