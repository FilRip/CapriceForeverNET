// Outils > Explorateur graphique: the memory drawn as tiles (one window).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    GraphicsExplorerWindow _graphicsExplorer;

    void OnGraphicsExplorer(object sender, RoutedEventArgs e) => OpenGraphicsExplorer();

    /// <summary>Opens the Explorateur graphique window.</summary>
    public GraphicsExplorerWindow OpenGraphicsExplorer()
    {
        if (_graphicsExplorer != null)
        {
            _graphicsExplorer.Activate();
            return _graphicsExplorer;
        }
        _graphicsExplorer = new GraphicsExplorerWindow(this, _runner);
        WindowPlacement.Attach(_graphicsExplorer, "ExplorateurGraphique", _settings);
        _graphicsExplorer.Closed += (_, _) => _graphicsExplorer = null;
        _graphicsExplorer.Show(this);
        return _graphicsExplorer;
    }
}
