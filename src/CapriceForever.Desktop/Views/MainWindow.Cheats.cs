// "Cheats Mode" menu: joystick shaken automatically (Decathlon, Combat School), as in Caprice Forever.
using Avalonia.Controls;
using Avalonia.Interactivity;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    CheatMode _cheatMode;
    int _cheatPeriod;

    void InitCheats()
    {
        // a new machine keeps the mode
        _runner.MachineStarted += m => m.SetCheatMode(_cheatMode);
    }

    string CheatStatus()
    {
        // the speed can change from the joystick (emulation thread): read again for the next display
        _ = RefreshCheatPeriod();
        string name = _cheatMode == CheatMode.Decathlon ? "Decathlon" : "Combat School";
        return _cheatPeriod > 0 ? Lang.F("Main.1MoveFrames", name, _cheatPeriod) : name;
    }

    async System.Threading.Tasks.Task RefreshCheatPeriod() => _cheatPeriod = await _runner.InvokeAsync(m => m.CheatPeriod);

    void OnCheatMode(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && System.Enum.TryParse(tag, out CheatMode mode))
            SetCheatMode(_cheatMode == mode ? CheatMode.None : mode);
    }

    /// <summary>Decathlon or Combat School (only one at a time); None stops it and releases the joystick.</summary>
    public void SetCheatMode(CheatMode mode)
    {
        _cheatMode = mode;
        _runner.Post(m => m.SetCheatMode(mode));
        DecathlonItem.IsChecked = mode == CheatMode.Decathlon;
        CombatSchoolItem.IsChecked = mode == CheatMode.CombatSchool;
        CheatFasterItem.IsEnabled = CheatSlowerItem.IsEnabled = mode != CheatMode.None;
        _cheatPeriod = 0;
        UpdateStatus();
    }

    PokeWindow _poke;

    void OnPoke(object sender, RoutedEventArgs e) => OpenPoke();

    /// <summary>Opens the Poke window (one only; it stays open to write again).</summary>
    public PokeWindow OpenPoke()
    {
        if (_poke != null)
        {
            _poke.Activate();
            return _poke;
        }
        _poke = new PokeWindow(this, _runner);
        WindowPlacement.Attach(_poke, "Poke", _settings);
        _poke.Closed += (_, _) => _poke = null;
        _poke.Show(this);
        return _poke;
    }

    void OnCheatFaster(object sender, RoutedEventArgs e) => AdjustCheat(+1);
    void OnCheatSlower(object sender, RoutedEventArgs e) => AdjustCheat(-1);

    async void AdjustCheat(int faster)
    {
        _cheatPeriod = await _runner.InvokeAsync(m =>
        {
            m.AdjustCheatSpeed(faster);
            return m.CheatPeriod;
        });
        UpdateStatus();
    }

    ActionReplayWindow _actionReplay;

    void OnActionReplay(object sender, RoutedEventArgs e) => OpenActionReplay();

    /// <summary>Opens Cheats Mode > Action Replay (or brings it to the front).</summary>
    public ActionReplayWindow OpenActionReplay()
    {
        if (_actionReplay != null)
        {
            _actionReplay.Activate();
            return _actionReplay;
        }
        _actionReplay = new ActionReplayWindow(this, _runner);
        WindowPlacement.Attach(_actionReplay, "ActionReplay", _settings);
        _actionReplay.Closed += (_, _) => _actionReplay = null;
        _actionReplay.Show(this);
        return _actionReplay;
    }
}
