// Outils > Modifications: the list of the bytes modified (ModificationsWindow).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    ModificationsWindow _modificationsWindow;

    void OnModifications(object sender, RoutedEventArgs e) => OpenModifications();

    /// <summary>Opens the window Modifications (or brings it to the front).</summary>
    public ModificationsWindow OpenModifications()
    {
        if (_modificationsWindow == null)
        {
            _modificationsWindow = new ModificationsWindow(this, _runner);
            WindowPlacement.Attach(_modificationsWindow, "Modifications", _settings);
            _modificationsWindow.Closed += (_, _) => _modificationsWindow = null;
            _modificationsWindow.Show();
        }
        else
            _modificationsWindow.Activate();
        return _modificationsWindow;
    }
}
