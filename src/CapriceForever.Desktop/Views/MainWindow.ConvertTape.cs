// Cassette > Convertir: CDT / TZX, WAV and CSW, in every direction (one window).
using Avalonia.Interactivity;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    ConvertTapeWindow _convertTape;

    void OnConvertTape(object sender, RoutedEventArgs e) => OpenConvertTape();

    /// <summary>Opens Cassette > Convertir (the tape inserted as the source).</summary>
    public ConvertTapeWindow OpenConvertTape()
    {
        if (_convertTape != null)
        {
            _convertTape.Activate();
            return _convertTape;
        }
        _convertTape = new ConvertTapeWindow(this, _runner, _tapePath);
        WindowPlacement.Attach(_convertTape, "ConvertirCassette", _settings);
        _convertTape.Closed += (_, _) => _convertTape = null;
        _convertTape.Show(this);
        return _convertTape;
    }
}
