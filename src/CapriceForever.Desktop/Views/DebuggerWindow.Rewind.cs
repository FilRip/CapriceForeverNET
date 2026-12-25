// Z80 debugger: "<<" and ">>" next to "Position balayage vidéo". While the machine is paused, one state kept by the
// rewind (CpcMachine.Rewind.cs: one per frame) back or forward again; stopped in the middle of a frame (breakpoint,
// steps), "<<" goes first to the start of that frame. Disabled while the CPC runs, when there is no state on that
// side, or when the rewind cannot be used (off in the machine settings, network game, recording...). Keys:
// Ctrl+F7 ("<<"), Ctrl+F8 (">>").
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    readonly Button _rewindBackButton = new() { Content = "<<", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), IsEnabled = false };
    readonly Button _rewindForwardButton = new() { Content = ">>", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), IsEnabled = false };
    bool _rewindStepping;
    bool _rewindUpdating, _rewindUpdateAgain;
    TaskCompletionSource _rewindUpdated;      // completed when the update asked again is done

    /// <summary>The two buttons (right of the box of the beam).</summary>
    Control BuildRewindButtons()
    {
        foreach (Button b in new[] { _rewindBackButton, _rewindForwardButton })
            ToolTip.SetShowOnDisabled(b, true);
        ToolTip.SetTip(_rewindBackButton, Lang.T("Debugger.RewindBackTip"));
        ToolTip.SetTip(_rewindForwardButton, Lang.T("Debugger.RewindForwardTip"));
        _rewindBackButton.Click += async (_, _) => await Command(RewindBack);
        _rewindForwardButton.Click += async (_, _) => await Command(RewindForward);
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _rewindBackButton, _rewindForwardButton } };
    }

    Task RewindBack() => RewindStep(-1);

    Task RewindForward() => RewindStep(1);

    async Task RewindStep(int direction)
    {
        if (!_runner.Paused || _rewindStepping || _main.DebuggerRewindBlockReason() != null)
            return;
        _rewindStepping = true;
        try
        {
            ResetBlock();
            bool moved = await _runner.InvokeAsync(m => _runner.RewindStep(direction));
            _main.RewindMovedByDebugger();
            if (!moved)
            {
                _status.Text = Lang.T("Debugger.RewindNone");
                await UpdateRewindButtons();
                return;
            }
            // the position: frames before the last state kept
            int frames = _runner.RewindFramesForward;
            await RefreshAsync(centerOnPc: true, reason: Lang.F(direction < 0 ? "Debugger.RewindStepBack" : "Debugger.RewindStepForward", frames, frames / 50.0));
            await UpdateBeam();
        }
        finally
        {
            _rewindStepping = false;
        }
    }

    /// <summary>The buttons enabled when paused and a state is kept on their side; the tip says why not.</summary>
    async Task UpdateRewindButtons()
    {
        string reason = _main.DebuggerRewindBlockReason();
        if (!_runner.Paused || reason != null)
        {
            _rewindBackButton.IsEnabled = _rewindForwardButton.IsEnabled = false;
            ToolTip.SetTip(_rewindBackButton, reason ?? Lang.T("Debugger.RewindBackTip"));
            ToolTip.SetTip(_rewindForwardButton, reason ?? Lang.T("Debugger.RewindForwardTip"));
            return;
        }
        ToolTip.SetTip(_rewindBackButton, Lang.T("Debugger.RewindBackTip"));
        ToolTip.SetTip(_rewindForwardButton, Lang.T("Debugger.RewindForwardTip"));
        // asked while another one runs (its answer may be from before a step): done again after it
        if (_rewindUpdating)
        {
            _rewindUpdateAgain = true;
            _rewindUpdated ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await _rewindUpdated.Task;
            return;
        }
        _rewindUpdating = true;
        try
        {
            do
            {
                _rewindUpdateAgain = false;
                (bool back, bool forward) = await _runner.InvokeAsync(m => (m.RewindCanStep(-1), m.RewindCanStep(1)));
                bool paused = _runner.Paused && _main.DebuggerRewindBlockReason() == null;
                _rewindBackButton.IsEnabled = paused && back;
                _rewindForwardButton.IsEnabled = paused && forward;
            }
            while (_rewindUpdateAgain);
        }
        finally
        {
            _rewindUpdating = false;
            _rewindUpdated?.TrySetResult();
            _rewindUpdated = null;
        }
    }

    /// <summary>For the tests: one state back (-1) or forward (1); the buttons enabled after it.</summary>
    public async Task<(bool Back, bool Forward)> RewindStepForTest(int direction)
    {
        await RewindStep(direction);
        await UpdateRewindButtons();
        return (_rewindBackButton.IsEnabled, _rewindForwardButton.IsEnabled);
    }

    /// <summary>For the tests: the buttons enabled now.</summary>
    public async Task<(bool Back, bool Forward)> RewindButtonsForTest()
    {
        await UpdateRewindButtons();
        return (_rewindBackButton.IsEnabled, _rewindForwardButton.IsEnabled);
    }
}
