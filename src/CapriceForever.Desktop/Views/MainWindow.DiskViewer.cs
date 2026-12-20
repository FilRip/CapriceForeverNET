// Outils > Disquette: the window showing the sectors of the disks (one only).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    DiskWindow _diskWindow;

    void OnDiskViewer(object sender, RoutedEventArgs e) => OpenDiskViewer();

    /// <summary>Opens the Disquette window.</summary>
    public DiskWindow OpenDiskViewer()
    {
        if (_diskWindow != null)
        {
            _diskWindow.Activate();
            return _diskWindow;
        }
        _diskWindow = new DiskWindow(this, _runner);
        WindowPlacement.Attach(_diskWindow, "Disquette", _settings);
        _diskWindow.Closed += (_, _) => _diskWindow = null;
        _diskWindow.Show(this);
        return _diskWindow;
    }
}
