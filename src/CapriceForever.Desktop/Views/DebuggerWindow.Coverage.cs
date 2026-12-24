// Z80 debugger: the code coverage (CapriceForever.Core.Host.CpcMachine.Coverage.cs). While the debugger is open, each
// instruction that runs is marked with its cycles. The disassembly shows the heat of each line that ran in the
// column before the address (░ ran, ▒ ▓ █ from shares of the time set in Fichier > Préférences: 0.01 %, 0.1 %, 1 %
// by default), and with the option of the
// assistant "Couverture de code" the bytes that ran are code (never data, the disassembly goes in step with them).
// The tab "Couverture": the routines that took the most time (heat map), Réinitialiser.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const int MaxHeatRoutines = 300;

    internal static readonly IBrush HeatRan = new SolidColorBrush(Color.FromRgb(0x4F, 0x9D, 0xDE));
    internal static readonly IBrush HeatWarm = new SolidColorBrush(Color.FromRgb(0x5F, 0xC8, 0x5F));
    internal static readonly IBrush HeatHot = new SolidColorBrush(Color.FromRgb(0xF0, 0xA0, 0x30));
    internal static readonly IBrush HeatHottest = new SolidColorBrush(Color.FromRgb(0xFF, 0x40, 0x40));

    readonly ListBox _heatList = new() { FontFamily = Mono, FontSize = 12, MinHeight = 80 };
    readonly TextBlock _coverageSummary = new() { FontSize = 12, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap };
    readonly CheckBox _showHeat = new() { Content = Lang.T("Debugger.CoverageShowHeat") };
    readonly List<ushort> _heatAddresses = [];
    DateTime _heatShown;

    /// <summary>The bytes that ran are code (option of the assistant): the test of the disassembly; null: not used.</summary>
    static Func<ushort, bool> ExecutedOf(CpcMachine m, int block, AssistantOptions assistant) =>
        assistant?.Coverage == true ? a => m.ExecutedAt(block, a) : null;

    /// <summary>The shares of the time (%) of ▒ ▓ █ (Fichier > Préférences).</summary>
    (double Warm, double Hot, double Hottest) HeatLevels => (_main.Settings.DebuggerHeatWarm, _main.Settings.DebuggerHeatHot, _main.Settings.DebuggerHeatHottest);

    /// <summary>The heat of a line: ' ' never ran, ░ ran, ▒ ▓ █ from the shares of the time (%) of <paramref name="levels"/>.</summary>
    static char HeatOf((int Count, long Cycles, bool Entry) c, long total, (double Warm, double Hot, double Hottest) levels)
    {
        if (c.Count == 0)
            return ' ';
        double percent = total > 0 ? 100.0 * c.Cycles / total : 0;
        return percent >= levels.Hottest ? '█' : percent >= levels.Hot ? '▓' : percent >= levels.Warm ? '▒' : '░';
    }

    /// <summary>The shares of the time changed (Préférences): the disassembly and the help shown again.</summary>
    public async Task HeatLevelsChanged()
    {
        ShowHeatHelp();
        await RefreshAsync();
    }

    TextBlock _coverageHelp;

    void ShowHeatHelp()
    {
        (double warm, double hot, double hottest) = HeatLevels;
        ToolTip.SetTip(_showHeat, Lang.F("Debugger.CoverageShowHeatTip", warm, hot, hottest));
        if (_coverageHelp != null)
            _coverageHelp.Text = Lang.F("Debugger.CoverageHelp", warm, hot, hottest);
    }

    static bool IsHeat(char c) => c is '░' or '▒' or '▓' or '█';

    static IBrush HeatBrush(char c) => c switch
    {
        '░' => HeatRan,
        '▒' => HeatWarm,
        '▓' => HeatHot,
        '█' => HeatHottest,
        _ => null,
    };

    /// <summary>The tab: the summary, the buttons, the routines by time.</summary>
    Control BuildCoverageTab()
    {
        _showHeat.IsChecked = _main.Settings.DebuggerShowHeat;
        _showHeat.Click += async (_, _) =>
        {
            _main.Settings.DebuggerShowHeat = _showHeat.IsChecked == true;
            await RefreshAsync();
        };
        Button reset = new() { Content = Lang.T("Debugger.CoverageReset") };
        ToolTip.SetTip(reset, Lang.T("Debugger.CoverageResetTip"));
        reset.Click += async (_, _) =>
        {
            await _runner.InvokeAsync(m =>
            {
                m.ResetCoverage();
                return 0;
            });
            await RefreshAsync();
            await RefreshCoverage(force: true);
        };
        Button refresh = new() { Content = Lang.T("Debugger.CoverageRefresh") };
        refresh.Click += async (_, _) => await RefreshCoverage(force: true);
        // the tab shown: the routines of now
        _heatList.AttachedToVisualTree += async (_, _) => await RefreshCoverage(force: true);
        _heatList.DoubleTapped += async (_, _) => await GoToRoutine(_heatList.SelectedIndex);
        _heatList.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await GoToRoutine(_heatList.SelectedIndex);
            }
        };
        _showHeat.VerticalAlignment = VerticalAlignment.Center;
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 4), Children = { reset, refresh, _showHeat } };
        TextBlock help = _coverageHelp = new() { FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        ShowHeatHelp();
        DockPanel panel = new() { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(help, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_coverageSummary, Avalonia.Controls.Dock.Top);
        panel.Children.Add(help);
        panel.Children.Add(buttons);
        panel.Children.Add(_coverageSummary);
        panel.Children.Add(_heatList);
        return panel;
    }

    bool CoverageTabShown => _tabs?.SelectedItem is TabItem { Content: DockPanel p } && p.Children.Contains(_heatList);

    /// <summary>The routines by time, when the tab is shown (at most once a second while the CPC runs).</summary>
    async Task RefreshCoverage(bool force = false)
    {
        if (!force && (!CoverageTabShown || (!_runner.Paused && DateTime.UtcNow - _heatShown < TimeSpan.FromSeconds(1))))
            return;
        _heatShown = DateTime.UtcNow;
        int block = _block;
        DebugSymbols symbols = _symbols;
        (List<RoutineHeat> routines, long total, int instructions) = await _runner.InvokeAsync(m =>
            (m.CoverageRoutines(block, symbols == null ? null : a => symbols.NameAt(a) != null), m.CoverageCycles, m.CoverageInstructions(block)));
        if (routines == null)
            return;
        _coverageSummary.Text = Lang.F("Debugger.CoverageSummary", instructions, routines.Count, total, total / 4000000.0);
        List<string> lines = [];
        _heatAddresses.Clear();
        for (int i = 0; i < routines.Count && i < MaxHeatRoutines; i++)
        {
            RoutineHeat r = routines[i];
            double share = total > 0 ? 100.0 * r.Cycles / total : 0;
            string name = symbols?.NameAt(r.Address) ?? "";
            lines.Add($"{Bar(share)} {share,6:0.00} %  {r.Cycles,13:N0}  &{r.Address:X4}  {name,-16} {Lang.F("Debugger.CoverageInstructions", r.Instructions, r.Executions)}");
            _heatAddresses.Add(r.Address);
        }
        int selected = _heatList.SelectedIndex;
        _heatList.ItemsSource = lines;
        if (selected >= 0 && selected < lines.Count)
            _heatList.SelectedIndex = selected;
    }

    /// <summary>A bar of 10 characters for a share of the time.</summary>
    static string Bar(double percent)
    {
        int full = (int)Math.Round(Math.Min(100, percent) / 10);
        return new string('█', full) + new string('·', 10 - full);
    }

    async Task GoToRoutine(int index)
    {
        if (index < 0 || index >= _heatAddresses.Count)
            return;
        ushort address = _heatAddresses[index];
        await GoTo(_block, address, Lang.F("Debugger.CoverageShown", address));
    }

    public async Task<List<string>> CoverageForTest()
    {
        await RefreshCoverage(force: true);
        List<string> lines = [_coverageSummary.Text];
        if (_heatList.ItemsSource is List<string> items)
            lines.AddRange(items);
        return lines;
    }

    public async Task<ushort> GoToRoutineForTest(int index)
    {
        await GoToRoutine(index);
        return DasmStateForTest.SelectedAddress;
    }

    public Task ResetCoverageForTest() => _runner.InvokeAsync(m =>
    {
        m.ResetCoverage();
        return 0;
    });
}
