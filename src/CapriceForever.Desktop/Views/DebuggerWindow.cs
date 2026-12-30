// Z80 debugger: disassembly, registers, stack (10 lines from SP, scroll bar), tabs of the breakpoints and of the
// labels, step by step (the memory: MemoryWindow, Outils > Mémoire); the labels and comments of the user and the
// assistant of the disassembly: DebuggerWindow.Annotations.cs.
// Every access to the machine goes through the emulation thread (EmulatorRunner.InvokeAsync).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow : Window
{
    // number of disassembled lines: follows the height of the list (window resized)
    int DasmLines = 36;
    const double DasmLineHeight = 19;
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

    readonly EmulatorRunner _runner;
    readonly MainWindow _main;
    readonly List<DebugBreakpoint> _breakpoints = [];
    Func<string, int?> _conditionNames;                  // the names of the conditions, given to each new machine   // kept here: reapplied to each new machine
    readonly DispatcherTimer _timer;
    const int LiveRefreshMs = 20;         // a frame of the CPC (50 Hz); a refresh still running delays the next one
    const int SlowRefreshMs = 300;

    /// <summary>For the tests: "Affichage en direct" checked or not; the times of the refreshes forgotten.</summary>
    public void LiveRefreshForTest(bool on)
    {
        _liveRefresh.IsChecked = on;
        _timer.Interval = RefreshInterval;
    }

    public void ClearTimingsForTest() => _timings.Clear();

    TimeSpan RefreshInterval => TimeSpan.FromMilliseconds(_liveRefresh.IsChecked == true ? LiveRefreshMs : SlowRefreshMs);
    readonly List<(double Total, double Inside)> _timings = [];   // the refreshes: wait + work on the emulation thread (ms)

    /// <summary>For the tests: the times of the refreshes (ms): average total, average and max on the emulation thread.</summary>
    public string RefreshTimingsForTest => _timings.Count == 0 ? "-"
        : $"{_timings.Count} ; total moyen {_timings.Average(t => t.Total):F1} ms ; émulation moyen {_timings.Average(t => t.Inside):F1} ms, max {_timings.Max(t => t.Inside):F1} ms";

    // empty line at the top; several lines chosen with Shift / Ctrl (Ctrl+C copies them)
    readonly ListBox _dasm = new() { FontFamily = Mono, FontSize = 13, Padding = new Thickness(0, 19, 0, 0), SelectionMode = SelectionMode.Multiple };
    readonly Grid _registers = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), HorizontalAlignment = HorizontalAlignment.Left };
    readonly Dictionary<string, TextBlock> _regCells = [];
    readonly TextBlock _regInfo = new() { FontFamily = Mono, FontSize = 13 };
    Z80State _lastRegs;
    readonly TextBlock _stack = new() { FontFamily = Mono, FontSize = 13, MinWidth = 120 };
    // the stack: StackLines words from SP + 2 * _stackOffset (scroll bar, wheel)
    const int StackLines = 10;
    readonly ScrollBar _stackScroll = new() { Orientation = Orientation.Vertical, Minimum = 0, SmallChange = 1, LargeChange = StackLines - 1, ViewportSize = StackLines, AllowAutoHide = false };
    int _stackOffset;
    TabControl _tabs;                     // breakpoints, labels, references
    bool _stackScrolling;
    // several breakpoints chosen (Shift / Ctrl): Suppr or Supprimer removes them
    readonly ListBox _bpList = new() { FontFamily = Mono, FontSize = 12, MinHeight = 80, SelectionMode = SelectionMode.Multiple };
    readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly Button _runButton = new();
    readonly TextBox _dasmAddress = new() { Width = 80, Watermark = "&0000" };
    // block of 64 KB shown (0: what the Z80 sees; 1: the RAM from 64 KB...; a ROM: what the Z80 sees with that ROM in
    // its place, mapped or not: CpcMachine.LowerRomBlock, UpperRomBlock), only while paused
    readonly ComboBox _blockBox = new() { MinWidth = 120, ItemsSource = new[] { "0 - 64" }, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center };
    int _block;
    int _blocks = 1;
    List<int> _blockCodes = [0];                     // block of each line of _blockBox
    List<(int Block, string Name)> _roms = [];       // the ROMs of the list (name of each one)
    bool _steppingOut, _stopStepOut;      // step out running (by parts), asked to stop
    readonly CheckBox _liveRefresh = new() { Content = Lang.T("Debugger.LiveRefresh"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    readonly CheckBox _followPc = new() { Content = Lang.T("Debugger.FollowPC"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox _regName = new() { ItemsSource = new[] { "PC", "SP", "AF", "BC", "DE", "HL", "IX", "IY", "AF'", "BC'", "DE'", "HL'" }, SelectedIndex = 0, Width = 80 };
    readonly TextBox _regValue = new() { Width = 80, Watermark = "&0000" };
    readonly ComboBox _bpKind = new() { ItemsSource = new[] { Lang.T("Debugger.Execution"), Lang.T("Debugger.Read"), Lang.T("Debugger.Write"), Lang.T("Debugger.PortOut"), Lang.T("Debugger.PortIn") }, SelectedIndex = 0, Width = 120 };
    readonly TextBox _bpAddress = new() { Width = 80, Watermark = "&0000" };

    // inline assembler: input box to the right of the disassembled line (machine paused)
    readonly Canvas _dasmOverlay = new() { ClipToBounds = true };
    readonly TextBox _asmInput = new()
    {
        FontFamily = Mono,
        FontSize = 13,
        MinHeight = 0,
        Padding = new Thickness(4, 0),
        IsVisible = false,
        VerticalContentAlignment = VerticalAlignment.Center,
        Watermark = Lang.T("Debugger.EmptyInputEscLeave"),
    };
    int? _asmAddress;            // address of the line being written, null when not in write mode

    ushort _dasmStart;
    List<CpcMachine.DasmLine> _lines = [];
    bool _refreshing;

    /// <summary>
    /// A view (Outils > Nouveau débogueur Z80): the disassembly, the assembler, the registers, the labels, without the
    /// controls of the Z80 (run, steps, breakpoints, rewind: those of the debugger itself, the only one to answer the
    /// breakpoints); its memory can be another block than that of the debugger, even while the CPC runs.
    /// </summary>
    public bool IsView { get; }

    public DebuggerWindow(MainWindow main, EmulatorRunner runner, int view = 0)
    {
        _main = main;
        _runner = runner;
        IsView = view > 0;
        Title = IsView ? Lang.F("Debugger.ViewTitle", view) : Lang.T("Debugger.Z80Debugger");
        Width = IsView ? 1000 : 1180;
        Height = 760;
        Icon = main.Icon;

        // the breakpoints (reached, put back in a new machine): the debugger itself only
        if (!IsView)
        {
            _runner.BreakpointReached += OnBreakpointReached;
            _runner.MachineStarted += OnMachineStarted;
        }
        Closed += (_, _) =>
        {
            _timer.Stop();
            if (!IsView)
            {
                _runner.BreakpointReached -= OnBreakpointReached;
                _runner.MachineStarted -= OnMachineStarted;
            }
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
        // the symbols of the assistant (symbols/firmware.txt, system_variables.txt): read again, the user may have changed them
        SymbolFiles.Reload();
        if (SymbolFiles.Errors.Count > 0)
        {
            _status.Text = Lang.F("Debugger.SymbolsErrors", SymbolFiles.Errors.Count, SymbolFiles.Errors[0]);
            ToolTip.SetTip(_status, string.Join("\n", SymbolFiles.Errors));
        }
        // the button Pause / Continuer has its text from the start, and follows the state of the machine even
        // when a refresh does not end (machine not started yet, refresh still running)
        UpdateRunButton();
        // while the CPC runs: the window shown again at each frame (live) or 3 times per second
        _liveRefresh.IsChecked = _main.Settings.DebuggerLiveRefresh;
        ToolTip.SetTip(_liveRefresh, Lang.T("Debugger.LiveRefreshTip"));
        _liveRefresh.Click += (_, _) =>
        {
            _main.Settings.DebuggerLiveRefresh = _liveRefresh.IsChecked == true;
            _timer.Interval = RefreshInterval;
        };
        _timer = new DispatcherTimer(RefreshInterval, DispatcherPriority.Background, async (_, _) =>
        {
            UpdateRunButton();
            if (!_runner.Paused)
                await RefreshAsync();
            await CheckSavedNotes();
        });
        _timer.Start();
        Opened += async (_, _) =>
        {
            await RefreshAsync(centerOnPc: true);
            await CheckSavedNotes(now: true);
        };
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    // ------------------------------------------------------------------ layout
    Control BuildLayout()
    {
        Button B(string text, string tip, Func<Task> action)
        {
            Button b = new() { Content = text, Margin = new Thickness(0, 0, 6, 0) };
            ToolTip.SetTip(b, tip);
            b.Click += async (_, _) => await Command(action);
            return b;
        }
        BuildRegisterCells();
        _regName.SelectionChanged += (_, _) => ShowSelectedRegister();
        _runButton.Click += async (_, _) => await ToggleRun();
        ToolTip.SetTip(_runButton, "F5");
        // wraps when the window is narrow (the status goes under the buttons)
        WrapPanel toolbar = new()
        {
            LineSpacing = 4,
            Margin = new Thickness(8),
        };
        // the beam and the rewind: made in a view too (their state is followed), shown in the debugger only
        Control beamControls = BuildBeamControls();
        if (IsView)
        {
            // a view: no controls of the Z80 (those of the debugger itself)
            toolbar.Children.Add(_liveRefresh);
            toolbar.Children.Add(_status);
            _status.Text = Lang.T("Debugger.ViewHint");
        }
        else
        {
            toolbar.Children.Add(_runButton);
            toolbar.Children.Add(B(Lang.T("Debugger.StepIntoF7"), Lang.T("Debugger.RunsOneInstruction"), StepInto));
            toolbar.Children.Add(B(Lang.T("Debugger.StepOverF8"), Lang.T("Debugger.RunsCALLRSTDJNZLDIROnce"), StepOver));
            toolbar.Children.Add(B(Lang.T("Debugger.StepOutShiftF8"), Lang.T("Debugger.RunsUntilReturnProcedure"), StepOut));
            toolbar.Children.Add(B(Lang.T("Debugger.RunSelectedLineF4"), Lang.T("Debugger.RunsUntilSelectedLineDisassembly"), RunToCursor));
            toolbar.Children.Add(B(Lang.T("Debugger.WaitNextVBLF6"), Lang.T("Debugger.RunsUntilStartNextVerticalSyncVSYNC"), RunToVbl));
            toolbar.Children.Add(B(Lang.T("Debugger.BreakpointF9"), Lang.T("Debugger.AddsRemovesBreakpointSelectedLine"), ToggleBreakpointAtCursor));
            toolbar.Children.Add(_liveRefresh);
            toolbar.Children.Add(beamControls);
            toolbar.Children.Add(_status);
        }

        // disassembly
        // double-click: the assembler (paused, or the CPC running when the disassembly does not follow the PC); the
        // breakpoints: the right click, F9
        _dasm.DoubleTapped += (_, _) =>
        {
            if (CanAssemble)
                StartAssembler(_dasm.SelectedIndex);
            else
                _status.Text = Lang.T("Debugger.PauseMachineF5Assemble");
        };
        // right click on a line: breakpoint on it (as F9: added, or removed if there is one)
        _dasm.AddHandler(PointerPressedEvent, async (_, e) =>
        {
            if (IsView || !e.GetCurrentPoint(_dasm).Properties.IsRightButtonPressed)
                return;
            ListBoxItem item = (e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
            int index = item == null ? -1 : _dasm.IndexFromContainer(item);
            if (index < 0)
                return;
            e.Handled = true;
            _dasm.SelectedIndex = index;
            await ToggleBreakpointAtCursor();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _asmInput.KeyDown += async (_, e) => await OnAssemblerKey(e);
        // arrows at the top/bottom of the list and PageUp/PageDown: the disassembly scrolls
        _dasm.AddHandler(KeyDownEvent, async (_, e) => await OnDasmKey(e), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _asmInput.LostFocus += (_, _) =>
        {
            if (!_asmBusy)
                StopAssembler();
        };
        _dasmOverlay.Children.Add(_asmInput);
        _dasmOverlay.Children.Add(_noteInput);
        _noteInput.AddHandler(KeyDownEvent, OnNoteKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _noteInput.LostFocus += async (_, _) => await CommitNote();
        _dasmOverlay.SizeChanged += (_, _) =>
        {
            PlaceAssembler();
            PlaceNote();
        };
        _dasm.PointerWheelChanged += async (_, e) =>
        {
            e.Handled = true;
            _followPc.IsChecked = false;
            await ScrollDasm(e.Delta.Y < 0 ? 3 : -3);
        };
        // "Follow PC" checked again by the user: the disassembly goes back at once where the Z80 is (memory seen by the Z80)
        _followPc.Click += async (_, _) =>
        {
            if (_followPc.IsChecked != true)
                return;
            if (_block != 0)
                SetBlock(0);
            await RefreshAsync(centerOnPc: true);
        };
        Button go = new() { Content = Lang.T("Debugger.Go") };
        go.Click += async (_, _) => await GoTo();
        _dasmAddress.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
                await GoTo();
        };
        ToolTip.SetTip(_dasmAddress, Lang.T("Debugger.AddressOrName"));
        InitAutoComments();
        InitColours();
        DockPanel dasmPanel = new()
        {
            Children =
            {
                // "Activer l'assistant" after "Suivre le PC" (on the next line when the disassembly is narrow)
                Dock(new WrapPanel
                {
                    Margin = new Thickness(0, 0, 0, 4),
                    Children =
                    {
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 18, 0),
                            Children = { Label(Lang.T("Debugger.Disassembly")), _dasmAddress, go, _followPc },
                        },
                        _autoComments,
                    },
                }, Avalonia.Controls.Dock.Top),
                Dock(BuildNotesBar(), Avalonia.Controls.Dock.Top),
                Dock(new TextBlock
                {
                    Text = (IsView ? Lang.T("Debugger.ViewHint") : Lang.T("Debugger.WhenPausedDoubleClickLineEnter")) + "\n" + Lang.T("Debugger.NotesHelp"),
                    FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
                }, Avalonia.Controls.Dock.Bottom),
                // under the disassembly: Exporter .asm on the left, the time since the stop before on the right
                Dock(new DockPanel
                {
                    Children = { Dock(BuildExportButton(), Avalonia.Controls.Dock.Left), Dock(BuildImportButton(), Avalonia.Controls.Dock.Left), _cyclesText },
                }, Avalonia.Controls.Dock.Bottom),
                BuildDasmView(),
            },
        };

        // registers + stack
        Button setReg = new() { Content = Lang.T("Debugger.Modify") };
        setReg.Click += async (_, _) => await SetRegister();
        StackPanel regColumn = new()
        {
            Spacing = 4,
            Children =
            {
                Label(Lang.T("Debugger.RegistersDoubleClickModify")), _registers, _regInfo, _regPointers,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _regName, _regValue, setReg } },
            },
        };
        // the stack, to the right of the registers: 10 words, a scroll bar to go further from SP
        _stackScroll.Height = StackLines * 17;
        _stackScroll.Scroll += async (_, _) =>
        {
            if (_stackScrolling)
                return;
            _stackOffset = (int)Math.Round(_stackScroll.Value);
            await RefreshAsync();
        };
        _stack.PointerWheelChanged += async (_, e) =>
        {
            e.Handled = true;
            _stackOffset = Math.Max(0, _stackOffset + (e.Delta.Y < 0 ? 2 : -2));
            await RefreshAsync();
        };
        StackPanel stackColumn = new()
        {
            Spacing = 4,
            Margin = new Thickness(18, 0, 0, 0),
            Children =
            {
                Label(Lang.T("Debugger.Stack")),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { new Border { Background = Brushes.Transparent, Child = _stack }, _stackScroll, BuildHistoryButton() } },
            },
        };
        StackPanel regPanel = new() { Orientation = Orientation.Horizontal, Children = { regColumn, stackColumn } };

        // breakpoints
        Button addBp = new() { Content = Lang.T("Debugger.Add") };
        addBp.Click += async (_, _) => await AddBreakpoint();
        Button delBp = new() { Content = Lang.T("Debugger.Delete") };
        delBp.Click += async (_, _) => await RemoveSelectedBreakpoint();
        Button clearBp = new() { Content = Lang.T("Debugger.DeleteAll") };
        clearBp.Click += async (_, _) =>
        {
            _breakpoints.Clear();
            await PushBreakpoints();
        };
        // the list of breakpoints takes the remaining height of the window
        DockPanel bpPanel = new()
        {
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                Dock(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 4),
                    Children = { _bpKind, _bpAddress, addBp, delBp, clearBp },
                }, Avalonia.Controls.Dock.Top),
                // condition and pass (DebuggerWindow.Breakpoints.cs)
                Dock(BuildBreakpointConditionRow(), Avalonia.Controls.Dock.Top),
                _bpList,
            },
        };
        _bpList.DoubleTapped += async (_, _) => await ShowBreakpoint(_bpList.SelectedIndex);
        _bpList.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Delete)
            {
                e.Handled = true;
                await RemoveSelectedBreakpoint();
            }
        };
        ToolTip.SetTip(_bpList, Lang.T("Debugger.DoubleClickBreakpointShows") + "\n" + Lang.T("Debugger.BreakpointsDeleteKey"));

        // tabs: the breakpoints, the labels of the user, then the references searched (DebuggerWindow.References.cs)
        TabControl tabs = _tabs = new()
        {
            Margin = new Thickness(0, 10, 0, 0),
            Items =
            {
                new TabItem { Header = Lang.T("Debugger.Breakpoints"), FontSize = 14, Content = bpPanel, IsVisible = !IsView },
                new TabItem { Header = Lang.T("Debugger.Labels"), FontSize = 14, Content = BuildLabelsTab() },
                new TabItem { Header = Lang.T("Debugger.Watches"), FontSize = 14, Content = BuildWatchesTab() },
                new TabItem { Header = Lang.T("Debugger.Traces"), FontSize = 14, Content = BuildTracesTab(), IsVisible = !IsView },
                new TabItem { Header = Lang.T("Debugger.CallStack"), FontSize = 14, Content = BuildCallStackTab() },
                new TabItem { Header = Lang.T("Debugger.Coverage"), FontSize = 14, Content = BuildCoverageTab() },
            },
        };
        if (IsView)
            tabs.SelectedIndex = 1;               // the labels (the breakpoints are those of the debugger)
        Grid right = new() { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(12, 0, 0, 0) };
        Grid.SetRow(tabs, 1);
        right.Children.Add(regPanel);
        right.Children.Add(tabs);
        // the right side keeps its natural width: the disassembly gets everything else (wider window = wider disassembly)
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(8, 0, 8, 8) };
        grid.ColumnDefinitions[0].MinWidth = 420;
        dasmPanel.ClipToBounds = true;
        grid.Children.Add(dasmPanel);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        // the disassembly takes the whole height: more lines when the window is taller
        _dasm.SizeChanged += async (_, e) =>
        {
            int lines = Math.Max(8, (int)((e.NewSize.Height - DasmLineHeight) / DasmLineHeight) - 1);
            if (lines == DasmLines)
                return;
            DasmLines = lines;
            await RefreshAsync();
        };
        // top right: the block of 64 KB of the RAM shown (6128, extensions)
        ToolTip.SetTip(_blockBox, Lang.T("Debugger.64KBBlockShownDisassemblyMemory064")
                                  + Lang.T("Debugger.OthersRAMItself6128ExpansionsCan") + "\n" + Lang.T("Debugger.RomsInList"));
        _blockBox.SelectionChanged += async (_, _) =>
        {
            if (_fillingBlocks)
                return;
            int line = _blockBox.SelectedIndex;
            int b = line >= 0 && line < _blockCodes.Count ? _blockCodes[line] : 0;
            // the debugger: the other blocks only while paused (the Z80 runs in the memory it sees); a view: any time
            if (b != 0 && !_runner.Paused && !IsView)
            {
                SetBlock(0);
                _status.Text = Lang.T("Debugger.PauseMachineF5SeeAnotherPartRAM");
                return;
            }
            if (b == _block)
                return;
            SetBlock(b);
            _followPc.IsChecked = b == 0 && _followPc.IsChecked == true;
            _status.Text = b == 0 ? Lang.T("Debugger.MemorySeenZ802")
                : b < 0 ? Lang.F("Debugger.RomShown", RomName(b), CpcMachine.RomBlockStart(b) == 0 ? "&0000-&3FFF" : "&C000-&FFFF")
                : Lang.F("Debugger.RAMFromKB", b * 64, b * 64 + 64);
            if (b < 0)
            {
                // the start of the ROM
                _dasmStart = CpcMachine.RomBlockStart(b);
                _dasmAddress.Text = $"&{_dasmStart:X4}";
            }
            await RefreshAsync(centerOnPc: b == 0);
        };
        StackPanel blockPanel = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(4, 8, 8, 8),
            VerticalAlignment = VerticalAlignment.Top,
            Children = { new TextBlock { Text = Lang.T("Debugger.Memory"), VerticalAlignment = VerticalAlignment.Center }, _blockBox },
        };
        // "Paramètres de l'assistant" under "Mémoire :"
        Button assistantButton = new() { Content = Lang.T("Debugger.AssistantSettings"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };
        ToolTip.SetTip(assistantButton, Lang.T("Debugger.AssistantSettingsTip"));
        assistantButton.Click += async (_, _) => await EditAssistant();
        StackPanel topRight = new() { VerticalAlignment = VerticalAlignment.Top, Children = { blockPanel, assistantButton } };
        DockPanel top = new() { Children = { Dock(topRight, Avalonia.Controls.Dock.Right), toolbar } };
        return new DockPanel { Children = { Dock(top, Avalonia.Controls.Dock.Top), grid } };
    }

    // ------------------------------------------------------------------ inline assembler
    bool _asmBusy;
    double _charWidth;

    /// <summary>
    /// The assembler can write: the machine paused, or running while the disassembly stays where it is ("Suivre le PC"
    /// unticked, or another block than the memory seen by the Z80): the bytes are written between two frames.
    /// </summary>
    bool CanAssemble => _runner.Paused || _followPc.IsChecked != true || _block != 0;

    void StartAssembler(int index)
    {
        if (index < 0 || index >= _lines.Count)
            return;
        _asmAddress = _lines[index].Address;
        _dasm.SelectedIndex = index;
        _asmInput.Text = "";
        _asmInput.IsVisible = true;
        PlaceAssembler();
        _status.Text = Lang.F("Debugger.AssemblerTypeInstructionThenEnter", _asmAddress);
        Dispatcher.UIThread.Post(() => _asmInput.Focus(), DispatcherPriority.Input);
    }

    void StopAssembler()
    {
        if (_asmAddress == null)
            return;
        _asmAddress = null;
        _asmInput.IsVisible = false;
        if (_asmInput.IsFocused)
            _dasm.Focus();
    }

    /// <summary>Puts the input box on the line being written, to the right of its text.</summary>
    void PlaceAssembler()
    {
        if (_asmAddress is not int address)
            return;
        int index = _lines.FindIndex(l => l.Address == address);
        if (index < 0)
            return;
        _dasm.UpdateLayout();
        if (_dasm.ContainerFromIndex(index) is not Control item)
        {
            Dispatcher.UIThread.Post(PlaceAssembler, DispatcherPriority.Render);
            return;
        }
        Point? origin = item.TranslatePoint(new Point(0, 0), _dasmOverlay);
        if (origin == null)
            return;
        if (_charWidth <= 0)
            _charWidth = new FormattedText("0000000000", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                           new Typeface(Mono), 13, Brushes.Black).Width / 10;
        // after the longest line, so the original line stays readable
        int columns = (_dasm.ItemsSource as IEnumerable<string>)?.Max(t => t.Split('\n')[^1].Length) ?? 40;
        double left = origin.Value.X + 6 + (columns + 2) * _charWidth;
        double width = Math.Max(200, _dasmOverlay.Bounds.Width - left - 4);
        left = Math.Max(0, Math.Min(left, _dasmOverlay.Bounds.Width - width - 4));
        Canvas.SetLeft(_asmInput, left);
        // the instruction is the last line of the item (under its label and comment)
        Canvas.SetTop(_asmInput, origin.Value.Y + Math.Max(0, item.Bounds.Height - DasmLineHeight));
        _asmInput.Width = width;
        _asmInput.Height = DasmLineHeight;
    }

    async Task OnAssemblerKey(KeyEventArgs e)
    {
        if (_asmAddress is not int address)
            return;
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                StopAssembler();
                _status.Text = Lang.T("Debugger.Paused");
                return;
            case Key.Up or Key.Down:
                {
                    e.Handled = true;
                    int index = _lines.FindIndex(l => l.Address == address) + (e.Key == Key.Up ? -1 : 1);
                    if (index < 1 || index >= _lines.Count - 1)
                    {
                        await ScrollDasm(e.Key == Key.Up ? -1 : 1);
                        index = _lines.FindIndex(l => l.Address == address) + (e.Key == Key.Up ? -1 : 1);
                    }
                    if (index >= 0 && index < _lines.Count)
                    {
                        _asmAddress = _lines[index].Address;
                        _dasm.SelectedIndex = index;
                        _status.Text = Lang.F("Debugger.Assembler", _asmAddress);
                        PlaceAssembler();
                    }
                    return;
                }
            case Key.Enter:
                e.Handled = true;
                break;
            default:
                return;
        }

        string text = _asmInput.Text ?? "";
        if (string.IsNullOrWhiteSpace(text))
        {
            // empty line validated: leave the write mode
            StopAssembler();
            _status.Text = Lang.T("Debugger.Paused");
            return;
        }
        if (!CanAssemble)
        {
            StopAssembler();
            _status.Text = Lang.T("Debugger.PauseMachineF5Assemble");
            return;
        }

        _asmBusy = true;
        try
        {
            ushort at = (ushort)address;
            // a ROM mapped at the address (the instructions shown are its own): written into it, asked once first
            int shown = _block;
            int block = await _runner.InvokeAsync(m => m.WriteTargetBlock(shown, at));
            if (CpcMachine.IsRomBlock(block) && !await _main.ConfirmRomWrite(block, RomName(block)))
            {
                _status.Text = Lang.T("Memory.RomNotChanged");
                return;
            }
            (byte[] bytes, string error, ushort next) = await _runner.InvokeAsync(m =>
            {
                try
                {
                    byte[] b = Z80Assembler.Assemble(text, at);
                    for (int i = 0; i < b.Length; i++)
                        m.PokeBlock(block, (ushort)(at + i), b[i]);
                    ushort n = (ushort)(at + b.Length);
                    return (b, (string)null, n);
                }
                catch (Z80AssemblerException ex)
                {
                    return ((byte[])null, ex.Message, (ushort)0);
                }
            });
            if (error != null)
            {
                _status.Text = error;
                _asmInput.SelectAll();
                return;
            }
            _status.Text = Lang.F("Debugger.Byte", at, string.Join(" ", bytes.Select(b => b.ToString("X2"))), bytes.Length, (bytes.Length > 1 ? "s" : ""));

            // next line: the instruction that follows the bytes just written
            _asmAddress = next;
            _asmInput.Text = "";
            _followPc.IsChecked = false;
            await RefreshAsync();
            int index = _lines.FindIndex(l => l.Address == next);
            if (index < 0 || index > _lines.Count - 3)
            {
                // not visible (or no longer an instruction boundary in the list): show it a few lines from the top
                _dasmStart = await _runner.InvokeAsync(m => m.DisassemblyStartBefore(next, 6, block));
                _asmAddress = next;
                await RefreshAsync();
                index = _lines.FindIndex(l => l.Address == next);
            }
            if (index < 0)
            {
                StopAssembler();
                return;
            }
            _asmAddress = next;
            _asmInput.IsVisible = true;
            _dasm.SelectedIndex = index;
            PlaceAssembler();
            _asmInput.Focus();
        }
        finally
        {
            _asmBusy = false;
        }
    }

    /// <summary>For the tests: assembles a line at an address, as if typed in the disassembly.</summary>
    public async Task<string> AssembleForTest(ushort address, string text)
    {
        _followPc.IsChecked = false;
        _dasmStart = address;
        await RefreshAsync();
        StartAssembler(0);
        _asmInput.Text = text;
        await OnAssemblerKey(new KeyEventArgs { Key = Key.Enter, RoutedEvent = KeyDownEvent });
        return _status.Text;
    }

    static Control Dock(Control c, Avalonia.Controls.Dock d)
    {
        DockPanel.SetDock(c, d);
        return c;
    }
    static TextBlock Label(string t) => new() { Text = t, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    // ------------------------------------------------------------------ helpers
    /// <summary>Address in hexadecimal: "&amp;1234", "#1234", "$1234", "0x1234" or "1234".</summary>
    public static bool TryParseAddress(string text, out ushort value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string t = text.Trim();
        if (t.StartsWith("&") || t.StartsWith("#") || t.StartsWith("$"))
            t = t[1..];
        else if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            t = t[2..];
        if (!uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) || v > 0xFFFF)
            return false;
        value = (ushort)v;
        return true;
    }

    void OnMachineStarted(CpcMachine m)
    {
        // new machine (model change, snapshot...): same breakpoints, same names in their conditions
        m.ConditionNames = _conditionNames;
        foreach (DebugBreakpoint bp in _breakpoints)
            m.AddBreakpoint(bp);
    }

    void OnBreakpointReached() => Dispatcher.UIThread.Post(async () =>
    {
        _main.SyncPause();
        _followPc.IsChecked = true;
        if (!IsVisible)
            Show();
        Activate();
        await RefreshAsync(centerOnPc: true, reason: await StopReason());
    });

    async void OnKey(object sender, KeyEventArgs e)
    {
        if (IsView)
            return;                               // the keys of the Z80 (F5, F7...): the debugger itself
        // the debugger keys must not reach the CPC or the main window
        Func<Task> action = CommandFor(e.Key, e.KeyModifiers);
        if (action == null)
            return;
        e.Handled = true;
        await Command(action);
    }

    /// <summary>While a step out runs, only F5 and the step out (to stop it) are accepted.</summary>
    Task Command(Func<Task> action) => _steppingOut && action != ToggleRun && action != StepOut ? Task.CompletedTask : action();

    /// <summary>Runs the command of a debugger key (F4, F5, F6, F7, F8, Shift+F8, F9, Ctrl+F7, Ctrl+F8).</summary>
    public Task RunCommand(Key key, KeyModifiers modifiers = KeyModifiers.None) => CommandFor(key, modifiers) is Func<Task> action ? Command(action) : Task.CompletedTask;

    Func<Task> CommandFor(Key key, KeyModifiers modifiers) => key switch
    {
        Key.F8 when modifiers.HasFlag(KeyModifiers.Shift) => StepOut,
        // "<<" and ">>": one state of the rewind back or forward (DebuggerWindow.Rewind.cs)
        Key.F7 when modifiers.HasFlag(KeyModifiers.Control) => RewindBack,
        Key.F8 when modifiers.HasFlag(KeyModifiers.Control) => RewindForward,
        Key.F5 => ToggleRun,
        Key.F7 => StepInto,
        Key.F8 => StepOver,
        Key.F4 => RunToCursor,
        Key.F9 => ToggleBreakpointAtCursor,
        Key.F6 => RunToVbl,
        _ => null,
    };

    // ------------------------------------------------------------------ commands
    async Task ToggleRun()
    {
        if (_steppingOut)
        {
            _stopStepOut = true;
            return;
        }
        if (_runner.Paused)
        {
            ResetBlock();
            _main.SetPaused(false);
            _status.Text = Lang.T("Debugger.Running");
        }
        else
        {
            _main.SetPaused(true);
            await _runner.InvokeAsync(m =>
            {
                _runner.PublishNow();
                return 0;
            });
            await RefreshAsync(centerOnPc: true, reason: Lang.T("Debugger.Pause"));
        }
        UpdateRunButton();
    }

    async Task StepInto()
    {
        if (!_runner.Paused)
        {
            await ToggleRun();
            return;
        }
        ResetBlock();
        await _runner.InvokeAsync(m =>
        {
            m.StepInstruction();
            _runner.PublishNow();
            return 0;
        });
        await RefreshAsync(centerOnPc: true, reason: Lang.T("Debugger.StepInto"));
    }

    async Task StepOver()
    {
        if (!_runner.Paused)
        {
            await ToggleRun();
            return;
        }
        ResetBlock();
        bool run = await _runner.InvokeAsync(m =>
        {
            if (m.PrepareStepOver())
                return true;
            m.StepInstruction();
            _runner.PublishNow();
            return false;
        });
        if (run)
        {
            _main.SetPaused(false);
            _status.Text = Lang.T("Debugger.RunningNextInstruction");
            UpdateRunButton();
        }
        else
            await RefreshAsync(centerOnPc: true, reason: Lang.T("Debugger.StepOver"));
    }

    /// <summary>
    /// Step out: runs instruction by instruction until the return of the current procedure (by parts, the window stays
    /// usable; F5 or the button again stop it).
    /// </summary>
    async Task StepOut()
    {
        if (_steppingOut)
        {
            _stopStepOut = true;
            return;
        }
        if (!_runner.Paused)
        {
            await ToggleRun();
            return;
        }
        ResetBlock();
        _steppingOut = true;
        _stopStepOut = false;
        _status.Text = Lang.T("Debugger.RunningUntilReturn");
        ushort startSp = await _runner.InvokeAsync(m => m.GetZ80State().SP);
        CpcMachine.StepOutResult result = CpcMachine.StepOutResult.Running;
        try
        {
            while (result == CpcMachine.StepOutResult.Running && !_stopStepOut && IsVisible && _runner.Paused)
                result = await _runner.InvokeAsync(m =>
                {
                    CpcMachine.StepOutResult r = m.StepOutPart(startSp, 20000);
                    _runner.PublishNow();
                    return r;
                });
        }
        finally
        {
            _steppingOut = false;
        }
        _followPc.IsChecked = true;
        await RefreshAsync(centerOnPc: true, reason: result switch
        {
            CpcMachine.StepOutResult.Reached => Lang.T("Debugger.ReturnedFromProcedure"),
            CpcMachine.StepOutResult.Breakpoint => Lang.T("Debugger.StoppedBreakpoint"),
            _ => Lang.T("Debugger.StepOutStopped"),
        });
    }

    async Task RunToCursor()
    {
        if (_dasm.SelectedIndex < 0 || _dasm.SelectedIndex >= _lines.Count)
            return;
        if (_block != 0)
        {
            _status.Text = Lang.T("Debugger.Z80RunsOnlyMemory064");
            return;
        }
        ushort target = _lines[_dasm.SelectedIndex].Address;
        await _runner.InvokeAsync(m =>
        {
            m.PrepareRunTo(target);
            return 0;
        });
        _main.SetPaused(false);
        _status.Text = Lang.F("Debugger.Running2", target);
        UpdateRunButton();
    }

    async Task RunToVbl()
    {
        if (!_runner.Paused && !IsView)
        {
            _main.SetPaused(true);
            UpdateRunButton();
        }
        ResetBlock();
        _status.Text = Lang.T("Debugger.RunningNextVBL");
        CpcMachine.VsyncResult result = await _runner.InvokeAsync(m =>
        {
            CpcMachine.VsyncResult r = m.RunToVsync();
            _runner.PublishNow();
            return r;
        });
        _followPc.IsChecked = true;
        await RefreshAsync(centerOnPc: true, reason: result switch
        {
            CpcMachine.VsyncResult.Reached => Lang.T("Debugger.StartVBL"),
            CpcMachine.VsyncResult.Breakpoint => Lang.T("Debugger.StoppedBreakpointBeforeVBL"),
            _ => Lang.T("Debugger.NoVBL3FramesCRTCWithoutVerticalSync"),
        });
    }

    async Task OnDasmKey(KeyEventArgs e)
    {
        if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            await CopySelectedLines();
            return;
        }
        if (await OnReferencesKey(e))
            return;
        if (e.KeyModifiers != KeyModifiers.None || _lines.Count == 0)
            return;
        if (e.Key == Key.Enter)
        {
            // Enter: the label and the comment of the line
            e.Handled = true;
            StartNote(_dasm.SelectedIndex);
            return;
        }
        int index = _dasm.SelectedIndex;
        int last = _lines.Count - 1;
        switch (e.Key)
        {
            case Key.Up when index <= 0:
                e.Handled = true;
                _followPc.IsChecked = false;
                await ScrollDasm(-1);
                _dasm.SelectedIndex = 0;
                break;
            case Key.Down when index >= last:
                e.Handled = true;
                _followPc.IsChecked = false;
                await ScrollDasm(1);
                _dasm.SelectedIndex = _lines.Count - 1;
                break;
            case Key.PageUp:
            case Key.PageDown:
                e.Handled = true;
                _followPc.IsChecked = false;
                await ScrollDasm(e.Key == Key.PageUp ? -(_lines.Count - 1) : _lines.Count - 1);
                _dasm.SelectedIndex = Math.Clamp(index, 0, _lines.Count - 1);
                break;
            default:
                return;
        }
        _dasm.ScrollIntoView(_dasm.SelectedIndex);
        FocusDasmLine();
    }

    /// <summary>Keyboard focus on the selected line of the disassembly (arrows, PageUp/PageDown go on working).</summary>
    void FocusDasmLine()
    {
        _dasm.UpdateLayout();
        int i = _dasm.SelectedIndex;
        if (i >= 0 && _dasm.ContainerFromIndex(i) is Control item && item.Focus(NavigationMethod.Directional))
            return;
        _dasm.Focus();
    }

    /// <summary>For the tests: name of the control that has the keyboard focus.</summary>
    public string FocusedForTest => FocusManager?.GetFocusedElement() switch
    {
        ListBoxItem li => Lang.T("Debugger.Line") + (li.Content as string)?.Trim(),
        Control c => c.GetType().Name + " " + (c as ContentControl)?.Content,
        _ => Lang.T("Debugger.None"),
    };

    /// <summary>For the tests: a key in the disassembly list.</summary>
    public Task DasmKeyForTest(Key key)
    {
        KeyEventArgs e = new() { Key = key, RoutedEvent = KeyDownEvent };
        return OnDasmKey(e).ContinueWith(_ =>
        {
            if (!e.Handled && key is Key.Up or Key.Down)
                Dispatcher.UIThread.Post(() => _dasm.SelectedIndex += key == Key.Up ? -1 : 1);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public (int Selected, ushort FirstAddress, ushort SelectedAddress) DasmStateForTest =>
        (_dasm.SelectedIndex, _lines.Count > 0 ? _lines[0].Address : (ushort)0,
         _dasm.SelectedIndex >= 0 && _dasm.SelectedIndex < _lines.Count ? _lines[_dasm.SelectedIndex].Address : (ushort)0);

    async Task ToggleBreakpointAtCursor()
    {
        if (_dasm.SelectedIndex < 0 || _dasm.SelectedIndex >= _lines.Count)
            return;
        if (_block > 0)
        {
            _status.Text = Lang.T("Debugger.BreakpointsAreMemorySeenZ80064");
            return;
        }
        ushort address = _lines[_dasm.SelectedIndex].Address;
        int index = _dasm.SelectedIndex;
        int block = _block;
        // in a ROM shown: the breakpoint of that ROM at this address (another ROM can have one at the same address)
        DebugBreakpoint existing = _breakpoints.FirstOrDefault(b => b.Kind == BreakpointKind.Execute && b.Address == address
                                                                    && (!CpcMachine.BlockShowsRomAt(block, address) || ShownBy(b, block)));
        if (existing != null)
            _breakpoints.Remove(existing);
        else
        {
            // the case Trace ticked: the new breakpoint traces (with the message typed)
            DebugBreakpoint bp = await _runner.InvokeAsync(m => m.CreateBreakpoint(BreakpointKind.Execute, address, block));
            if (_bpTrace.IsChecked == true && ReadTraceFields(out bool trace, out string message))
                bp = bp with { Trace = trace, TraceMessage = message };
            _breakpoints.Add(bp);
        }
        await PushBreakpoints();
        _dasm.SelectedIndex = index;
    }

    /// <summary>
    /// Adds a breakpoint on the writes at an address, or removes it if it exists (Action Replay); returns true
    /// when it was added.
    /// </summary>
    public async Task<bool> ToggleWriteBreakpoint(ushort address)
    {
        DebugBreakpoint existing = _breakpoints.FirstOrDefault(b => b.Kind == BreakpointKind.Write && b.Address == address);
        if (existing != null)
            _breakpoints.Remove(existing);
        else
        {
            DebugBreakpoint bp = await _runner.InvokeAsync(m => m.CreateBreakpoint(BreakpointKind.Write, address));
            if (bp != null)
                _breakpoints.Add(bp);
        }
        await PushBreakpoints();
        _status.Text = existing != null ? Lang.F("ActionReplay.WriteBreakpointRemoved", address) : Lang.F("Debugger.WriteBreakpointAdded", address);
        return existing == null;
    }

    async Task AddBreakpoint()
    {
        if (!TryAddressOrName(_bpAddress.Text, out ushort address))
        {
            _status.Text = Lang.T("Debugger.InvalidAddress");
            return;
        }
        BreakpointKind kind = (BreakpointKind)Math.Max(0, _bpKind.SelectedIndex);
        if (!ReadConditionFields(out string condition, out int pass) || !ReadTraceFields(out bool trace, out string message))
            return;
        DebugBreakpoint bp;
        if (kind is BreakpointKind.PortOut or BreakpointKind.PortIn)
        {
            // a port: "&7F" all the ports &7Fxx, "&7F00" that one
            (ushort port, ushort mask) = PortOf(address);
            bp = new DebugBreakpoint(kind, port, false, false, 0, condition, pass, mask, trace, message);
        }
        else
        {
            int block = Math.Min(0, _block);       // a ROM shown: the breakpoint is in that ROM
            bp = await _runner.InvokeAsync(m => m.CreateBreakpoint(kind, address, block));
            if (bp != null)
                bp = bp with { Condition = condition, HitTarget = pass, Trace = trace, TraceMessage = message };
        }
        if (bp != null)
        {
            // the same place: the breakpoint there takes the new condition, pass and trace
            int same = _breakpoints.FindIndex(b => SamePlace(b, bp));
            if (same >= 0)
                _breakpoints[same] = bp;
            else
                _breakpoints.Add(bp);
        }
        await PushBreakpoints();
    }

    /// <summary>
    /// Double click in the list of the breakpoints: the disassembly goes to it (the view only, not the PC); in the
    /// ROM of the breakpoint when it is not the one mapped (machine paused); the memory at its address for a
    /// breakpoint on the reads or the writes.
    /// </summary>
    async Task ShowBreakpoint(int i)
    {
        if (i < 0 || i >= _breakpoints.Count)
            return;
        DebugBreakpoint bp = _breakpoints[i];
        if (bp.IsPort)
        {
            // a port: nothing to show in the disassembly
            _status.Text = bp.Description;
            return;
        }
        ushort address = bp.Address;
        int block = 0;
        if (_runner.Paused)
        {
            if (bp.LowerRom && address < 0x4000)
                block = CpcMachine.LowerRomBlock;
            else if (bp.UpperRom && address >= 0xC000)
                block = CpcMachine.UpperRomBlock(bp.UpperRomIndex);
            int romBlock = block;
            if (block != 0 && await _runner.InvokeAsync(m => m.IsRomOfBlockMapped(romBlock)))
                block = 0;          // the ROM is mapped: the memory seen by the Z80 shows it
        }
        if (block != _block)
            SetBlock(block);
        _followPc.IsChecked = false;
        _dasmStart = await _runner.InvokeAsync(m => m.DisassemblyStartBefore(address, 6, block));
        _dasmAddress.Text = $"&{address:X4}";
        // a breakpoint on the reads or the writes: the window Mémoire (when it is open) at its address
        if (bp.Kind != BreakpointKind.Execute && _main.MemoryWindowOpen is MemoryWindow memory)
            await memory.ShowMemory(address, bp.Description, block);
        await RefreshAsync();
        while (_refreshing)
            await Task.Delay(10);
        // the cursor on the line of the breakpoint
        int line = _lines.FindIndex(l => l.Address == address);
        if (line >= 0)
        {
            _dasm.SelectedIndex = line;
            FocusDasmLine();
        }
        _status.Text = bp.Description;
    }

    /// <summary>The breakpoints chosen in the list (several with Shift / Ctrl) are removed (Supprimer, Suppr).</summary>
    async Task RemoveSelectedBreakpoint()
    {
        List<int> chosen = [.. _bpList.Selection.SelectedIndexes.Where(i => i >= 0 && i < _breakpoints.Count).OrderByDescending(i => i)];
        if (chosen.Count == 0)
            return;
        foreach (int i in chosen)
            _breakpoints.RemoveAt(i);
        _status.Text = Lang.F("Debugger.BreakpointsRemoved", chosen.Count);
        await PushBreakpoints();
    }

    async Task PushBreakpoints()
    {
        List<DebugBreakpoint> copy = [.. _breakpoints];
        Func<string, int?> names = _conditionNames = ConditionNames();
        await _runner.InvokeAsync(m =>
        {
            m.ConditionNames = names;
            m.ForgetConditions();
            m.ClearBreakpoints();
            foreach (DebugBreakpoint bp in copy)
                m.AddBreakpoint(bp);
            return 0;
        });
        await RefreshAsync();
    }

    async Task GoTo()
    {
        if (!TryAddressOrName(_dasmAddress.Text, out ushort a))
        {
            _status.Text = Lang.T("Debugger.InvalidAddress");
            return;
        }
        _followPc.IsChecked = false;
        _dasmStart = a;
        await RefreshAsync();
    }

    async Task SetRegister()
    {
        if (!TryParseAddress(_regValue.Text, out ushort v))
        {
            _status.Text = Lang.T("Debugger.InvalidValue");
            return;
        }
        string name = _regName.SelectedItem as string ?? "PC";
        await _runner.InvokeAsync(m => m.SetRegister(name, v));
        await RefreshAsync(centerOnPc: name == "PC");
    }

    async Task ScrollDasm(int lines)
    {
        ushort start = _dasmStart;
        int block = _block;
        bool automatic = AutoComments;
        AssistantOptions assistant = Assistant;
        Func<ushort, DataDirective?> data = _notes.DataDirectives(block);
        _dasmStart = await _runner.InvokeAsync(m =>
        {
            if (lines > 0)
            {
                // the lines as shown (data, restarts of the firmware): those of DisassemblyAssistant.Disassemble
                DasmOptions options = new() { Automatic = automatic, Data = data, Pc = m.GetZ80State().PC, Assistant = assistant, Executed = ExecutedOf(m, block, assistant) };
                List<CpcMachine.DasmLine> shown = DisassemblyAssistant.Disassemble(x => m.DisassembleLine(x, block), x => m.PeekBlock(block, x), start, lines, options);
                CpcMachine.DasmLine last = shown[^1];
                return (ushort)(last.Address + last.Length);
            }
            return m.DisassemblyStartBefore(start, -lines, block);
        });
        await RefreshAsync();
    }

    bool _fillingBlocks;

    /// <summary>Shows a block of 64 KB (0: the memory seen by the Z80) or a ROM.</summary>
    void SetBlock(int block)
    {
        _block = block;
        _fillingBlocks = true;
        _blockBox.SelectedIndex = Math.Max(0, _blockCodes.IndexOf(block));
        _fillingBlocks = false;
    }

    string RomName(int block)
    {
        foreach ((int b, string name) in _roms)
            if (b == block)
                return name;
        return block == CpcMachine.LowerRomBlock ? Lang.T("Hardware.LowerROM") : $"ROM {CpcMachine.UpperRomOfBlock(block)}";
    }

    /// <summary>
    /// The list follows the RAM of the machine (464: 1 block, 6128: 2, extensions: more), then its ROMs (lower ROM,
    /// upper ROMs present).
    /// </summary>
    void UpdateBlocks(int blocks, List<(int Block, string Name)> roms)
    {
        if (blocks == _blocks && roms.SequenceEqual(_roms) && _blockBox.ItemCount == _blockCodes.Count)
            return;
        _blocks = blocks;
        _roms = roms;
        _blockCodes = [.. Enumerable.Range(0, blocks), .. roms.Select(r => r.Block)];
        _fillingBlocks = true;
        _blockBox.ItemsSource = Enumerable.Range(0, blocks).Select(i => $"{i * 64} - {i * 64 + 64}").Concat(roms.Select(r => r.Name)).ToArray();
        _fillingBlocks = false;
        SetBlock(_blockCodes.Contains(_block) ? _block : 0);
    }

    /// <summary>An execution breakpoint is marked in the ROM shown by the block (or in the memory seen by the Z80).</summary>
    static bool ShownBy(DebugBreakpoint bp, int block)
    {
        if (!CpcMachine.BlockShowsRomAt(block, bp.Address))
            return true;
        if (CpcMachine.CartridgePageOfBlock(block) is int page && page >= 0)
            return page == 0 ? bp.LowerRom : bp.UpperRom;
        return block == CpcMachine.LowerRomBlock ? bp.LowerRom : bp.UpperRom && bp.UpperRomIndex == CpcMachine.UpperRomOfBlock(block);
    }

    /// <summary>
    /// The disassembly of a page of the cartridge (the button of the explorer of the cartridge) from an address: the
    /// machine is paused (the other blocks are shown only in pause). False when the page is not in the list.
    /// </summary>
    public Task<bool> ShowCartridgePage(int page, ushort address) => ShowBlock(CpcMachine.CartridgeBlock(page), address);

    /// <summary>
    /// The disassembly of a block from an address (the buttons of the windows Mémoire and explorer of the cartridge):
    /// the memory seen by the Z80, a block of the RAM, a ROM, a page of the cartridge; the machine is paused for the
    /// other blocks than the memory seen by the Z80. False when the block is not in the list.
    /// </summary>
    public async Task<bool> ShowBlock(int block, ushort address)
    {
        if (block == 0)
        {
            if (_block != 0)
                SetBlock(0);
            _followPc.IsChecked = false;
            _dasmStart = address;
            _dasmAddress.Text = $"&{address:X4}";
            _status.Text = Lang.T("Debugger.MemorySeenZ802");
            await RefreshAsync();
            return true;
        }
        if (!_runner.Paused && !IsView)
        {
            _main.SetPaused(true);
            await _runner.InvokeAsync(m =>
            {
                _runner.PublishNow();
                return 0;
            });
            UpdateRunButton();
        }
        if (!_blockCodes.Contains(block))
            await RefreshAsync();               // the list follows the machine
        if (!_blockCodes.Contains(block))
            return false;
        SetBlock(block);
        _followPc.IsChecked = false;
        _dasmStart = address;
        _dasmAddress.Text = $"&{address:X4}";
        _status.Text = block < 0
            ? Lang.F("Debugger.RomShown", RomName(block), CpcMachine.RomBlockStart(block) == 0 ? "&0000-&3FFF" : "&C000-&FFFF")
            : Lang.F("Debugger.RAMFromKB", block * 64, block * 64 + 64);
        await RefreshAsync();
        return true;
    }

    /// <summary>The Z80 runs: back to the memory it sees (it cannot run code in the other blocks).</summary>
    void ResetBlock()
    {
        if (_block != 0)
            SetBlock(0);
    }

    /// <summary>For the tests.</summary>
    public async Task SetBlockForTest(int block)
    {
        _blockBox.SelectedIndex = Math.Max(0, _blockCodes.IndexOf(block));
        await RefreshAsync();
        while (_refreshing)
            await Task.Delay(10);
    }
    public (int Block, int Blocks, string[] Items, bool Enabled) BlockStateForTest => (_block, _blocks, (string[])_blockBox.ItemsSource, _blockBox.IsEnabled);
    public List<CpcMachine.DasmLine> LinesForTest => _lines;
    /// <summary>For the tests: what the disassembly shows (the memory seen by the Z80, a ROM, a block of the RAM).</summary>
    public string MemoryLabelForTest => _block == 0 ? Lang.T("Debugger.MemorySeenZ80")
        : _block < 0 ? Lang.F("Debugger.MemoryRom", RomName(_block))
        : Lang.F("Debugger.MemoryRAMKB", _block * 64, _block * 64 + 64);
    public string StatusForTest => _status.Text;
    public Task ShowBreakpointForTest(int i) => ShowBreakpoint(i);
    public int SelectedLineForTest => _dasm.SelectedIndex;
    public CheckBox FollowPcForTest => _followPc;
    public IReadOnlyList<string> DasmTextForTest => _dasm.ItemsSource as IReadOnlyList<string> ?? [];
    public HashSet<ushort> ModifiedLinesForTest => _modifiedLines;
    public async Task ShowAddressForTest(ushort address)
    {
        _followPc.IsChecked = false;
        _dasmStart = address;
        await RefreshAsync();
    }

    /// <summary>For the tests: F9 on the line of this address (the disassembly starts there).</summary>
    public async Task ToggleBreakpointAtForTest(ushort address)
    {
        _followPc.IsChecked = false;
        _dasmStart = address;
        await RefreshAsync();
        while (_refreshing)
            await Task.Delay(10);
        _dasm.SelectedIndex = 0;
        await ToggleBreakpointAtCursor();
    }

    void UpdateRunButton()
    {
        _runButton.Content = _runner.Paused ? Lang.T("Debugger.ContinueF5") : Lang.T("Debugger.PauseF5");
        _blockBox.IsEnabled = _runner.Paused || IsView;
        _ = UpdateRewindButtons();
    }

    // ------------------------------------------------------------------ refresh
    sealed record Snapshot(Z80State Regs, string Mapping, List<CpcMachine.DasmLine> Lines, ushort DasmStart,
                           string Stack, List<DebugBreakpoint> Breakpoints, int Blocks,
                           List<(int Block, string Name)> Roms, bool PcInView, List<AnnotatedLine> Annotated,
                           DebugSymbols Symbols, List<int> Hits, ulong Cycles, List<char> Heat, HashSet<ushort> Modified);

    // a refresh asked while another one runs is done right after it (never lost: breakpoint, step...)
    bool _pendingRefresh, _pendingCenter;
    string _pendingReason;
    TaskCompletionSource _pendingDone;     // completed when the pending refresh has been done

    async Task RefreshAsync(bool centerOnPc = false, string reason = null)
    {
        if (_refreshing)
        {
            _pendingRefresh = true;
            _pendingCenter |= centerOnPc;
            _pendingReason = reason ?? _pendingReason;
            _pendingDone ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await _pendingDone.Task;      // the caller sees the refreshed data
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
                TaskCompletionSource done = _pendingDone;
                _pendingRefresh = _pendingCenter = false;
                _pendingReason = null;
                _pendingDone = null;
                try
                {
                    await DoRefreshAsync(c, r);
                }
                finally
                {
                    done?.TrySetResult();
                }
            }
        }
        finally
        {
            _refreshing = false;
            _pendingDone?.TrySetResult();
            _pendingDone = null;
        }
        // a step, a breakpoint: the state of the machine changed ("<<" after it goes to the start of its frame)
        await UpdateRewindButtons();
    }

    async Task DoRefreshAsync(bool centerOnPc, string reason)
    {
        {
            if (!_runner.Paused && !IsView)
                ResetBlock();          // the Z80 runs: the memory it sees (a view keeps its block)
            int block = _block;
            bool follow = _followPc.IsChecked == true && block == 0;
            centerOnPc &= block == 0;
            ushort dasmStart = _dasmStart;
            Dictionary<ushort, string> labels = _notes.Labels(block);
            Dictionary<ushort, string> comments = _notes.FirstCommentLines(block);
            bool french = Lang.Code == "fr";
            bool automatic = AutoComments;
            bool heat = _main.Settings.DebuggerShowHeat;
            (double Warm, double Hot, double Hottest) heatLevels = HeatLevels;
            AssistantOptions assistant = Assistant;
            Func<ushort, DataDirective?> data = _notes.DataDirectives(block);
            int stackOffset = _stackOffset;
            long asked = System.Diagnostics.Stopwatch.GetTimestamp();
            long inside = 0;
            Snapshot snap = await _runner.InvokeAsync(m =>
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    return SnapshotOf(m);
                }
                finally
                {
                    inside = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                }
            });
            _timings.Add((System.Diagnostics.Stopwatch.GetElapsedTime(asked).TotalMilliseconds, inside * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            Snapshot SnapshotOf(CpcMachine m)
            {
                Z80State r = m.GetZ80State();
                ushort start = dasmStart;
                if (centerOnPc || follow)
                {
                    // keep PC visible, a few lines from the top
                    List<CpcMachine.DasmLine> cur = m.Disassemble(start, DasmLines);
                    int idx = cur.FindIndex(l => l.Address == r.PC);
                    if (centerOnPc || idx < 0 || idx > DasmLines - 6)
                        start = m.DisassemblyStartBefore(r.PC, 6);
                }
                // the stack: 10 words from SP + 2 * offset (a word that is a label of the user: its name)
                StringBuilder sb = new();
                int maxOffset = Math.Max(0, (0x10000 - r.SP) / 2 - StackLines);
                int offset = Math.Min(stackOffset, maxOffset);
                for (int i = 0; i < StackLines; i++)
                {
                    int k = offset + i;
                    ushort a = (ushort)(r.SP + k * 2);
                    ushort w = (ushort)(m.PeekZ80(a) | m.PeekZ80((ushort)(a + 1)) << 8);
                    string name = labels.TryGetValue(w, out string l) ? "  " + l : "";
                    sb.Append($"{a:X4}  {w:X4}{(k == 0 ? "  <- SP" : "")}{name}");
                    if (i < StackLines - 1)
                        sb.Append('\n');
                }
                // a ROM shown: the PC is marked when it runs that ROM (or outside the area of the ROM)
                bool pcInView = block == 0 || (block < 0 && (!CpcMachine.BlockShowsRomAt(block, r.PC) || m.IsRomOfBlockMapped(block)));
                // the assistant: names of the addresses, comments (firmware in the RAM, screen of the CRTC)
                DebugSymbols symbols = DebugSymbols.Of(m, labels, comments, french, assistant);
                Func<ushort, byte> peek = a => m.PeekBlock(block, a);
                // the data marked by the user; with the automatic comments: texts, repeated bytes and restarts of the
                // firmware found by the assistant (never over the PC)
                DasmOptions options = new() { Automatic = automatic, Data = data, Pc = pcInView ? r.PC : null, Assistant = assistant, Executed = ExecutedOf(m, block, assistant) };
                List<CpcMachine.DasmLine> lines = DisassemblyAssistant.Disassemble(a => m.DisassembleLine(a, block), peek, start, DasmLines, options);
                List<AnnotatedLine> annotated = DisassemblyAssistant.Annotate(lines, peek, symbols, pcInView ? r : null, automatic);
                return new Snapshot(r, m.MappingAt(r.PC), lines, start, sb.ToString(),
                                    [.. m.Breakpoints], m.RamBlocks, m.DebugRoms(), pcInView,
                                    annotated, symbols, [.. m.Breakpoints.Select(m.HitCount)], m.CyclesFromReset,
                                    heat ? [.. lines.Select(l => HeatOf(m.CoverageAt(block, l.Address), m.CoverageCycles, heatLevels))] : null,
                                    m.HasModifications
                                        ? [.. lines.Where(l => Enumerable.Range(0, Math.Max(1, l.Length)).Any(k => m.IsModifiedAt(block, (ushort)(l.Address + k)))).Select(l => l.Address)]
                                        : []);
            }
            if (snap == null)
                return;
            UpdateBlocks(snap.Blocks, snap.Roms);
            if (block != _block)
            {
                _pendingRefresh = true;
                return;
            }    // block changed meanwhile: again
            _dasmStart = snap.DasmStart;
            _symbols = snap.Symbols;
            // breakpoints and PC: in the memory of the Z80, or in a ROM shown (its breakpoints)
            HashSet<ushort> bpSet = block > 0 ? []
                : snap.Breakpoints.Where(b => b.Kind == BreakpointKind.Execute && (block == 0 || ShownBy(b, block))).Select(b => b.Address).ToHashSet();
            // new lines = new containers: the focused line disappears, the focus must stay in the list
            bool hadFocus = _dasm.IsKeyboardFocusWithin;
            // the items: label, comment of the user and instruction; as many as fit in the height of the list
            List<string> items = [];
            List<CpcMachine.DasmLine> shown = [];
            int height = 0;
            int pcLine = !snap.PcInView ? -1 : snap.Lines.FindIndex(l => l.Address == snap.Regs.PC);
            for (int i = 0; i < snap.Lines.Count; i++)
            {
                CpcMachine.DasmLine l = snap.Lines[i];
                string text = LineText(l, snap.Annotated[i], snap.Symbols, block, bpSet.Contains(l.Address), i == pcLine, automatic,
                                       snap.Heat != null && i < snap.Heat.Count ? snap.Heat[i] : ' ');
                int rows = text.Count(c => c == '\n') + 1;
                if (shown.Count > 0 && height + rows > DasmLines && i > pcLine)
                    break;
                height += rows;
                items.Add(text);
                shown.Add(l);
            }
            // the lines chosen stay where they are (by address): scrolling does not move them (DebuggerWindow.Selection.cs)
            _restoring = true;
            _lines = shown;
            _modifiedLines = snap.Modified;          // the lines whose bytes were modified (DebuggerWindow.Annotations.cs)
            _dasm.ItemsSource = items;
            _restoring = false;
            int pcIndex = pcLine < shown.Count ? pcLine : -1;
            if (centerOnPc && pcIndex >= 0)
                SelectOnly(shown[pcIndex].Address);
            RestoreSelection();
            UpdateDasmScroll();
            if (hadFocus && !_asmInput.IsFocused && !_noteInput.IsFocused)
                FocusDasmLine();
            if (_asmAddress is int editing)
            {
                int i = _lines.FindIndex(l => l.Address == editing);
                if (i < 0 || !CanAssemble)
                    StopAssembler();
                else
                {
                    _dasm.SelectedIndex = i;
                    PlaceAssembler();
                }
            }
            if (_noteAddress is int note)
            {
                if (_lines.FindIndex(l => l.Address == note) < 0 || _noteBlock != block)
                    StopNote();
                else
                    PlaceNote();
            }
            ShowRegisters(snap.Regs, snap.Mapping);
            ShowCycles(snap.Cycles);
            ShowRegisterPointers(snap.Regs);
            _stack.Text = snap.Stack;
            // the scroll bar of the stack: from SP to &FFFF
            int stackMax = Math.Max(0, (0x10000 - snap.Regs.SP) / 2 - StackLines);
            _stackOffset = Math.Min(_stackOffset, stackMax);
            _stackScrolling = true;
            _stackScroll.Maximum = stackMax;
            _stackScroll.Value = _stackOffset;
            _stackScroll.IsEnabled = stackMax > 0;
            _stackScrolling = false;
            // the list of the breakpoints, made again only when it changes (the lines chosen stay chosen)
            List<string> bps = [.. _breakpoints.Select(b =>
            {
                int k = snap.Breakpoints.IndexOf(b);
                return BreakpointText(b, k >= 0 && k < snap.Hits.Count ? snap.Hits[k] : 0);
            })];
            if (_bpList.ItemsSource is not List<string> shownBps || !shownBps.SequenceEqual(bps))
            {
                // the passes change (a trace while the CPC runs): the same breakpoints stay chosen
                List<int> chosen = _bpList.ItemsSource is List<string> old && old.Count == bps.Count
                    ? [.. _bpList.Selection.SelectedIndexes.Where(i => i >= 0 && i < bps.Count)]
                    : [];
                _bpList.ItemsSource = bps;
                if (chosen.Count > 0)
                    RestoreBreakpointSelection(chosen);
            }
            if (reason != null)
                _status.Text = $"{reason} : PC = &{snap.Regs.PC:X4} ({snap.Mapping})";
            else if (_runner.Paused && string.IsNullOrEmpty(_status.Text))
                _status.Text = Lang.T("Debugger.Paused");
            UpdateRunButton();
            await UpdateBeam();
            await RefreshWatches();
            await RefreshTraces();
            await RefreshCallStack();
            await RefreshCoverage();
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
                TextBlock cell = new()
                {
                    FontFamily = Mono,
                    FontSize = 13,
                    Margin = new Thickness(0, 0, 18, 0),
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(StandardCursorType.Hand),
                };
                cell.DoubleTapped += (_, _) => SelectRegister(name);
                cell.PointerPressed += async (_, e) =>
                {
                    // right click: the window Mémoire (opened if needed) at the address held by the register
                    if (!e.GetCurrentPoint(cell).Properties.IsRightButtonPressed)
                        return;
                    if (name is "Flags" or "R")
                        return;
                    ushort value = name == "I" ? (ushort)(_lastRegs.I << 8) : RegisterValue(_lastRegs, name);
                    e.Handled = true;
                    await _main.OpenMemory().ShowMemory(value, name);
                    _status.Text = Lang.F("Debugger.MemoryAddress", name, value);
                };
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
        string[] items = (string[])_regName.ItemsSource;
        int i = Array.IndexOf(items, name);
        if (i < 0)
            return;                     // I, R, flags: not editable here
        _regName.SelectedIndex = i;
        ShowSelectedRegister();
        _regValue.Focus();
        _regValue.SelectAll();
    }

    static ushort RegisterValue(Z80State r, string name) => name switch
    {
        "AF" => r.AF,
        "BC" => r.BC,
        "DE" => r.DE,
        "HL" => r.HL,
        "IX" => r.IX,
        "IY" => r.IY,
        "SP" => r.SP,
        "PC" => r.PC,
        "AF'" => r.AF2,
        "BC'" => r.BC2,
        "DE'" => r.DE2,
        "HL'" => r.HL2,
        _ => 0,
    };

    /// <summary>Current value of the selected register in the edit box.</summary>
    void ShowSelectedRegister()
    {
        if (_regName.SelectedItem is string name)
            _regValue.Text = $"&{RegisterValue(_lastRegs, name):X4}";
    }

    void ShowRegisters(Z80State r, string mapping)
    {
        bool changedSelectedValue = _regName.SelectedItem is string sel
            && _regValue.Text == $"&{RegisterValue(_lastRegs, sel):X4}";
        _lastRegs = r;
        byte f = (byte)r.AF;
        const string names = "SZ5H3PNC";
        StringBuilder fl = new(8);
        for (int i = 0; i < 8; i++)
            fl.Append((f & (0x80 >> i)) != 0 ? names[i] : '-');
        foreach ((string name, TextBlock cell) in _regCells)
        {
            cell.Text = name switch
            {
                "Flags" => $"F   {fl}",
                "I" => $"I   {r.I:X2}",
                "R" => $"R   {r.R:X2}",
                _ => $"{name,-3} {RegisterValue(r, name):X4}",
            };
        }
        _regInfo.Text = Lang.F("Debugger.IMIFF1IFF2NPC", r.IM, (r.IFF1 ? 1 : 0), (r.IFF2 ? 1 : 0), (r.Halt ? "  HALT" : ""), mapping);
        // the edit box follows the register as long as the user has not typed another value
        if (changedSelectedValue || string.IsNullOrEmpty(_regValue.Text))
            ShowSelectedRegister();
    }
}
