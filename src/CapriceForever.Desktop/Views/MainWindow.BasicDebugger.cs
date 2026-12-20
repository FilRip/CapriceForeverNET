// Outils > Débogueur BASIC: variables, arrays, free memory, line being run and program of Locomotive BASIC.
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    BasicDebuggerWindow _basicDebugger;

    void OnBasicDebugger(object sender, RoutedEventArgs e) => OpenBasicDebugger();

    public BasicDebuggerWindow OpenBasicDebugger()
    {
        if (_basicDebugger == null)
        {
            _basicDebugger = new BasicDebuggerWindow(this, _runner);
            WindowPlacement.Attach(_basicDebugger, "DebogueurBasic", _settings);
            _basicDebugger.Closed += (_, _) => _basicDebugger = null;
            _basicDebugger.Show();
        }
        else
            _basicDebugger.Activate();
        return _basicDebugger;
    }
}
