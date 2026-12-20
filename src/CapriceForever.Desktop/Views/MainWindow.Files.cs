// Outils > Fichiers: the AMSDOS files of the disks (one window).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    FilesWindow _filesWindow;

    void OnFiles(object sender, RoutedEventArgs e) => OpenFiles();

    /// <summary>Opens the Fichiers window.</summary>
    public FilesWindow OpenFiles()
    {
        if (_filesWindow != null)
        {
            _filesWindow.Activate();
            return _filesWindow;
        }
        _filesWindow = new FilesWindow(this, _runner);
        WindowPlacement.Attach(_filesWindow, "Fichiers", _settings);
        _filesWindow.Closed += (_, _) => _filesWindow = null;
        _filesWindow.Show(this);
        return _filesWindow;
    }
}
