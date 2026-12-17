// Cassette > Convertir en disquette: the files of a tape copied onto a new disk (DATA or SYSTEM).
using System.Threading.Tasks;
using Avalonia.Interactivity;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    TapeToDiskWindow _tapeToDisk;

    void OnTapeToDisk(object sender, RoutedEventArgs e) => OpenTapeToDisk();

    /// <summary>Opens Cassette > Convertir en disquette (the tape inserted as the source).</summary>
    public TapeToDiskWindow OpenTapeToDisk()
    {
        if (_tapeToDisk != null) { _tapeToDisk.Activate(); return _tapeToDisk; }
        _tapeToDisk = new TapeToDiskWindow(this, _runner, _tapePath);
        WindowPlacement.Attach(_tapeToDisk, "CassetteEnDisquette", _settings);
        _tapeToDisk.Closed += (_, _) => _tapeToDisk = null;
        _tapeToDisk.Show(this);
        return _tapeToDisk;
    }

    /// <summary>The disk made from a tape put in drive A (then run if asked).</summary>
    internal async Task InsertConvertedDisk(string path, bool run)
    {
        if (_profile != null && !_profile.FloppyDrive)
        {
            ShowMessage("Convertir en disquette", "La disquette est créée, mais la machine n'a pas de lecteur de disquette (CPC 464 sans DDI-1).");
            return;
        }
        await InsertDisk(DiskDrive.A, path, run);
    }

    internal Task<int> AskForTool(string title, string text, params string[] buttons) => Ask(title, text, buttons);
}
