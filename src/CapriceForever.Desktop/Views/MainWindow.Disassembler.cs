// Outils > Désassembler un binaire (one window).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    DisassemblerWindow _disassemblerWindow;

    void OnDisassembler(object sender, RoutedEventArgs e) => OpenDisassembler();

    /// <summary>Opens the Désassembler un binaire window.</summary>
    public DisassemblerWindow OpenDisassembler()
    {
        if (_disassemblerWindow != null)
        {
            _disassemblerWindow.Activate();
            return _disassemblerWindow;
        }
        _disassemblerWindow = new DisassemblerWindow(this, _runner);
        WindowPlacement.Attach(_disassemblerWindow, "Desassembleur", _settings);
        _disassemblerWindow.Closed += (_, _) => _disassemblerWindow = null;
        _disassemblerWindow.Show(this);
        return _disassemblerWindow;
    }
}
