// Outils > Mémoire: the memory of the CPC in its own window (MemoryWindow), also opened by a right click on a register
// of the Z80 debugger and by "Voir en mémoire" of the other windows.
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    MemoryWindow _memoryWindow;

    void OnMemory(object sender, RoutedEventArgs e) => OpenMemory();

    /// <summary>The window Mémoire when it is open (null: closed).</summary>
    public MemoryWindow MemoryWindowOpen => _memoryWindow;

    /// <summary>Opens the window Mémoire (or brings it to the front).</summary>
    public MemoryWindow OpenMemory()
    {
        if (_memoryWindow == null)
        {
            _memoryWindow = new MemoryWindow(this, _runner);
            WindowPlacement.Attach(_memoryWindow, "Memoire", _settings);
            _memoryWindow.Closed += (_, _) => _memoryWindow = null;
            _memoryWindow.Show();
        }
        else
            _memoryWindow.Activate();
        return _memoryWindow;
    }
}
