// Cassette > Voir le contenu: the blocks of the CDT / TZX tape (one window).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    CdtViewerWindow _cdtViewer;

    void OnCdtViewer(object sender, RoutedEventArgs e) => OpenCdtViewer();

    /// <summary>Opens Cassette > Voir le contenu (or brings it to the front).</summary>
    public CdtViewerWindow OpenCdtViewer()
    {
        if (_cdtViewer != null)
        {
            _cdtViewer.Activate();
            return _cdtViewer;
        }
        _cdtViewer = new CdtViewerWindow(this, _runner);
        WindowPlacement.Attach(_cdtViewer, "ContenuCassette", _settings);
        _cdtViewer.Closed += (_, _) => _cdtViewer = null;
        _cdtViewer.Show(this);
        return _cdtViewer;
    }
}
