// Rewind (CpcMachine.Rewind.cs, EmulatorRunner.RewindTick): the key to go back (held) pauses the machine and goes
// back in time, slowly then faster; the key to go forward (held) comes back towards the present; the pause key starts
// the machine again from there (what was after is forgotten). Keys and seconds kept: Paramètres de la machine.
// Not during a network game, a session (SNR) or a video, sound or tape being recorded.
using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    DispatcherTimer _rewindTimer;

    void InitRewind()
    {
        _rewindTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) =>
        {
            UpdateStatus();
            if (_runner.RewindDirection == 0)
                _rewindTimer.Stop();
        });
        // the buttons of the status bar: held (mouse, finger)
        HoldButton(RewindBackButton, -1);
        HoldButton(RewindForwardButton, 1);
        // the same over the visual keyboard (phones, tablets)
        HoldButton(KbRewindBackButton, -1);
        HoldButton(KbRewindForwardButton, 1);
        UpdateRewindKeys();
    }

    void HoldButton(Button b, int direction)
    {
        b.AddHandler(PointerPressedEvent, (_, e) =>
        {
            StartRewind(direction);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        b.AddHandler(PointerReleasedEvent, (_, _) => StopRewind(), RoutingStrategies.Tunnel);
        b.PointerCaptureLost += (_, _) => StopRewind();
    }

    static PhysicalKey KeyOf(string name) =>
        !string.IsNullOrEmpty(name) && Enum.TryParse(name, out PhysicalKey k) ? k : PhysicalKey.None;

    PhysicalKey RewindBackKey => KeyOf(_profile?.RewindKey ?? MachineProfile.DefaultRewindKey);
    PhysicalKey RewindForwardKey => KeyOf(_profile?.ForwardKey ?? MachineProfile.DefaultForwardKey);
    PhysicalKey PauseKey => KeyOf(_profile?.PauseKey ?? MachineProfile.DefaultPauseKey);

    /// <summary>The keys shown in the menu and the tips (after a change of the machine settings).</summary>
    void UpdateRewindKeys()
    {
        PhysicalKey pause = PauseKey;
        Key key = pause.ToQwertyKey();
        PauseItem.InputGesture = pause != PhysicalKey.None && key != Key.None ? new KeyGesture(key) : null;
        foreach (Button b in new[] { RewindBackButton, KbRewindBackButton })
            ToolTip.SetTip(b, Lang.F("Main.RewindBackTip", KeyName(RewindBackKey)));
        foreach (Button b in new[] { RewindForwardButton, KbRewindForwardButton })
            ToolTip.SetTip(b, Lang.F("Main.RewindForwardTip", KeyName(RewindForwardKey)));
    }

    /// <summary>
    /// Height over and under the visual keys: the bar of the rewind and the button A ↔ B under it, the button of the
    /// keyboard of the phone under the keys (Android, iOS), with their margins.
    /// </summary>
    double KeyboardRewindBarHeight => 42 + 32 + (PhoneKeyboardButton.IsVisible ? 36 : 0);

    static string KeyName(PhysicalKey k) => k == PhysicalKey.None ? Lang.T("Settings.NoKey") : KeyboardMapper.Name(k);

    bool RewindKeyDown(KeyEventArgs e)
    {
        PhysicalKey k = e.PhysicalKey;
        if (k == PhysicalKey.None)
            return false;
        if (k == PauseKey)
        {
            OnPause(null, null);
            e.Handled = true;
            return true;
        }
        if (k == RewindBackKey)
        {
            StartRewind(-1);
            e.Handled = true;
            return true;
        }
        if (k == RewindForwardKey)
        {
            StartRewind(1);
            e.Handled = true;
            return true;
        }
        return false;
    }

    bool RewindKeyUp(KeyEventArgs e)
    {
        PhysicalKey k = e.PhysicalKey;
        if (k == PhysicalKey.None)
            return false;
        if (k == PauseKey)
        {
            e.Handled = true;
            return true;
        }
        if (k == RewindBackKey || k == RewindForwardKey)
        {
            StopRewind();
            e.Handled = true;
            return true;
        }
        return false;
    }

    /// <summary>Why the machine cannot go back now (null: it can).</summary>
    string RewindBlockReason()
    {
        if (InNetGame)
            return Lang.T("Main.RewindNotNet");
        if (_snrState != SnrState.None)
            return Lang.T("Main.RewindNotSnr");
        if (_runner.Video != null)
            return Lang.T("Main.RewindNotVideo");
        if (_runner.Recorder != null)
            return Lang.T("Main.RewindNotSound");
        if (_runner.TapeRecording)
            return Lang.T("Main.RewindNotTape");
        return null;
    }

    /// <summary>Why the debugger cannot go back or forward ("<<", ">>") now (null: it can).</summary>
    internal string DebuggerRewindBlockReason() =>
        RewindBlockReason() ?? ((_profile?.RewindSeconds ?? 0) == 0 ? Lang.T("Main.RewindOff") : null);

    /// <summary>The debugger moved in the rewind: the status bar shows the position.</summary>
    internal void RewindMovedByDebugger() => UpdateStatus();

    /// <summary>Back (-1) or forward (1), as long as the key (or the button) is held.</summary>
    public void StartRewind(int direction)
    {
        if (_runner.RewindDirection == direction)
            return;      // repetition of the key held
        if (RewindBlockReason() is string reason)
        {
            Flash(reason);
            return;
        }
        if ((_profile?.RewindSeconds ?? 0) == 0)
        {
            Flash(Lang.T("Main.RewindOff"));
            return;
        }
        if (direction < 0)
        {
            // going back pauses the machine (the pause key starts it again from there)
            if (!_runner.Paused)
                SetPaused(true);
        }
        else if (!_runner.Paused)
            return;                      // forward again: only after going back
        _runner.RewindDirection = direction;
        _rewindTimer.Start();
        UpdateStatus();
    }

    public void StopRewind()
    {
        if (_runner.RewindDirection == 0)
            return;
        _runner.RewindDirection = 0;
        UpdateStatus();
        Screen.Focus();
    }

    /// <summary>Status bar while paused: the position in the time kept.</summary>
    string RewindStatus()
    {
        int forward = _runner.RewindFramesForward;
        double speed = _runner.RewindSpeed;
        int dir = _runner.RewindDirection;
        if (dir == 0)
            speed = 0;                               // key released: stopped there
        if (forward == 0 && speed == 0)
            return Lang.T("Debugger.Pause");
        string arrows = dir > 0 ? "▶▶" : "◀◀";
        string text = Lang.F("Main.RewindPosition", forward / 50.0);
        return speed > 0 ? $"{arrows} {text}  ×{speed:0.#}" : $"{Lang.T("Debugger.Pause")}  {text}";
    }
}
