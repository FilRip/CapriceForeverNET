// Outils > Éditeur d'entrées/sorties: what an IN or an OUT does on the CPC (one window).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    IoEditorWindow _ioEditor;

    void OnIoEditor(object sender, RoutedEventArgs e) => OpenIoEditor();

    /// <summary>Opens the Éditeur d'entrées/sorties (or brings it to the front).</summary>
    public IoEditorWindow OpenIoEditor()
    {
        if (_ioEditor != null)
        {
            _ioEditor.Activate();
            return _ioEditor;
        }
        _ioEditor = new IoEditorWindow(this, _runner);
        WindowPlacement.Attach(_ioEditor, "EntreesSorties", _settings);
        _ioEditor.Closed += (_, _) => _ioEditor = null;
        _ioEditor.Show(this);
        return _ioEditor;
    }
}
