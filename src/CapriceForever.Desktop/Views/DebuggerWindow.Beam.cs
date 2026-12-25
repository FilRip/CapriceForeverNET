// Z80 debugger: "Position balayage vidéo". While the machine is paused, the place where the video engine is drawn
// over the image of the CPC: a line in height and a line in width across the whole image, crossing at the pixel
// drawn next, blinking in white and black every 500 ms; its line and its pixel are written next to the box.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const int BeamBlinkMs = 500;

    readonly CheckBox _beamCheck = new() { Content = Lang.T("Debugger.BeamPosition"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    readonly TextBlock _beamText = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, Margin = new Thickness(4, 0, 6, 0) };
    DispatcherTimer _beamTimer;
    bool _beamWhite;
    bool _beamBusy;

    /// <summary>The box and the text of the beam (in the line of the commands); the blinking.</summary>
    Control BuildBeamControls()
    {
        _beamCheck.IsChecked = _main.Settings.DebuggerShowBeam;
        ToolTip.SetTip(_beamCheck, Lang.T("Debugger.BeamPositionTip"));
        _beamCheck.Click += async (_, _) =>
        {
            _main.Settings.DebuggerShowBeam = _beamCheck.IsChecked == true;
            await UpdateBeam();
        };
        _beamTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(BeamBlinkMs), DispatcherPriority.Background, async (_, _) =>
        {
            _beamWhite = !_beamWhite;
            await UpdateBeam();
        });
        _beamTimer.Start();
        Closed += (_, _) =>
        {
            _beamTimer.Stop();
            _main.Screen.ShowBeam(null, false);
        };
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _beamCheck, BuildRewindButtons(), _beamText } };
    }

    /// <summary>The beam over the image when the box is checked and the machine paused; nothing otherwise.</summary>
    async System.Threading.Tasks.Task UpdateBeam()
    {
        if (_beamCheck.IsChecked != true || !_runner.Paused)
        {
            _main.Screen.ShowBeam(null, false);
            _beamText.Text = "";
            return;
        }
        if (_beamBusy)
            return;
        _beamBusy = true;
        try
        {
            (int x, int y) = await _runner.InvokeAsync(m => m.BeamPosition());
            if (_beamCheck.IsChecked != true || !_runner.Paused)
                return;
            bool shown = y >= 0 && y < Core.Host.CpcMachine.VisibleHeight;
            _beamText.Text = Lang.F(shown ? "Debugger.BeamAt" : "Debugger.BeamHidden", y, x);
            _main.Screen.ShowBeam((x, y), _beamWhite);
        }
        finally
        {
            _beamBusy = false;
        }
    }

    /// <summary>For the tests: the beam drawn over the image (null: none).</summary>
    public (int X, int Y)? BeamShownForTest => _main.Screen.Beam;

    /// <summary>For the tests: the box checked or not, then the beam shown; its text.</summary>
    public async System.Threading.Tasks.Task<string> BeamForTest(bool on, bool white)
    {
        _beamTimer.Stop();             // the colour asked stays for the capture
        _beamCheck.IsChecked = on;
        _beamWhite = white;
        await UpdateBeam();
        return _beamText.Text;
    }
}
