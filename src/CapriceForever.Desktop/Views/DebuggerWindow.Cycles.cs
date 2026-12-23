// Z80 debugger: the time between two stops, in cycles of the Z80 (T-states of the CPC, the waits of the Gate Array
// included: a NOP is 4 cycles, 1 µs). At each stop (breakpoint, pause, step, step over a CALL, run to the line) the
// cycles since the stop before are written under the disassembly, on the right: between two breakpoints, the time of a CALL run by
// "Pas par-dessus", of an instruction run by "Pas à pas".
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    readonly TextBlock _cyclesText = new()
    {
        FontFamily = Mono, FontSize = 12, Opacity = 0.9, Margin = new Avalonia.Thickness(8, 4, 0, 0),
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis,
    };
    ulong? _lastStopCycles;

    /// <summary>The machine paused: the cycles since the stop before (nothing while it runs, after a reset or going back).</summary>
    void ShowCycles(ulong cycles)
    {
        ToolTip.SetTip(_cyclesText, Lang.T("Debugger.CyclesTip"));
        if (!_runner.Paused)
            return;
        if (_lastStopCycles is ulong last && cycles == last)
            return;                 // the same stop: the text stays
        _cyclesText.Text = _lastStopCycles is ulong before && cycles > before ? CyclesText(cycles - before) : "";
        _lastStopCycles = cycles;
    }

    /// <summary>"Depuis l'arrêt précédent : 1 234 cycles (308,5 µs)".</summary>
    static string CyclesText(ulong cycles)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        double micro = cycles / 4.0;
        return Lang.F("Debugger.CyclesSince", cycles.ToString("N0", culture), micro.ToString(micro % 1 == 0 ? "N0" : "N2", culture));
    }

    /// <summary>For the tests: the text of the cycles.</summary>
    public string CyclesForTest => _cyclesText.Text;
}
