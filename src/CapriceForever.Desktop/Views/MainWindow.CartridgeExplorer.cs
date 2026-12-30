// Cartouche > Explorer: the explorer of the cartridge (CartridgeWindow); without a CPC+, a cartridge is chosen and
// inserted first. A cartridge changed there (or by the debugger) has a "*" after its name in the status bar; its file
// is written by Enregistrer, or when the machine is going to read it again or another one (ejected, another cartridge,
// another machine, a snapshot, the emulator closed: asked then, as for the disks). A built-in cartridge, or one read
// from an archive (.zip, .rar), is saved under another name.
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    CartridgeWindow _cartridgeWindow;
    bool _cartridgeModified;                          // the "*" of the cartridge in the status bar

    async void OnCartridgeExplorer(object sender, RoutedEventArgs e) => await OpenCartridgeExplorerOrChoose();

    /// <summary>The explorer of the cartridge; without a CPC+ (no cartridge), the choice of a cartridge first.</summary>
    async Task OpenCartridgeExplorerOrChoose()
    {
        if (_profile?.IsPlus != true)
        {
            string p = await PickFile(Lang.T("Main.InsertCartridge"), WithZip(CartridgeFiles));
            if (p == null)
                return;
            await InsertCartridge(p);
            if (_profile?.IsPlus != true)
                return;
        }
        OpenCartridgeExplorer();
    }

    /// <summary>Opens the explorer of the cartridge (or brings it to the front).</summary>
    public CartridgeWindow OpenCartridgeExplorer()
    {
        if (_cartridgeWindow == null)
        {
            _cartridgeWindow = new CartridgeWindow(this, _runner);
            WindowPlacement.Attach(_cartridgeWindow, "ExplorateurCartouche", _settings);
            _cartridgeWindow.Closed += (_, _) => _cartridgeWindow = null;
            _cartridgeWindow.Show();
        }
        else
            _cartridgeWindow.Activate();
        return _cartridgeWindow;
    }

    /// <summary>The file of the cartridge can be written where it was read (not built in, not in an archive).</summary>
    static bool CanWriteCartridge(string path) =>
        path != null && !Cartridge.IsBuiltIn(path) && !MediaArchive.IsInArchive(path) && File.Exists(path)
        && (File.GetAttributes(path) & FileAttributes.ReadOnly) == 0;

    /// <summary>
    /// Writes the file of the cartridge with its changes: where it was read, or under another name (Enregistrer sous,
    /// a built-in cartridge, one of an archive). Returns false if nothing was written.
    /// </summary>
    public async Task<bool> SaveCartridge(bool saveAs)
    {
        (string path, string format, bool has) = await _runner.InvokeAsync(m => (m.CartridgePath, m.CartridgeImage?.Format, m.HasCartridge));
        if (!has)
            return false;
        string target = path;
        if (saveAs || !CanWriteCartridge(path))
        {
            string ext = format switch
            {
                "XPR" => "xpr",
                "CRO" => "cro",
                "BIN" => "bin",
                _ => "cpr",
            };
            string name = Cartridge.IsBuiltIn(path) ? path.Replace(' ', '_') : Path.GetFileNameWithoutExtension(MediaArchive.DisplayName(path ?? "cartridge"));
            string folder = path != null && !Cartridge.IsBuiltIn(path) && !MediaArchive.IsInArchive(path) ? Path.GetDirectoryName(path) : null;
            target = await PickSaveFile(Lang.T("Cartridge.SaveTitle"), $"{name}.{ext}",
                new FilePickerFileType($"{format} (*.{ext})") { Patterns = [$"*.{ext}"] }, folder);
            if (target == null)
                return false;
        }
        string file = target;
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                File.WriteAllBytes(file, m.CartridgeFileBytes());
                m.SaveCartridgeFile();          // the changes are in the file: no longer pending
                if (file != m.CartridgePath)
                    m.SetCartridgePath(file);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(Lang.T("Main.Cartridge"), error);
            return false;
        }
        if (target != path && _profile != null)
        {
            // the machine now starts on that file
            _profile.CartridgeFilename = target;
            AddRecent(RecentList.Cartridges, target);
        }
        Flash(Lang.F("Cartridge.Saved", Path.GetFileName(target)));
        RefreshMediaStatus();
        return true;
    }

    /// <summary>Asks to save the cartridge if it was changed (the machine is going to read it again). False if the user cancels.</summary>
    async Task<bool> ConfirmSaveCartridge()
    {
        (bool modified, string path) = await _runner.InvokeAsync(m => (m.CartridgeModified, m.CartridgePath));
        if (!modified)
            return true;
        string name = path == null ? "?" : Cartridge.BuiltInLabel(path) ?? MediaArchive.DisplayName(path);
        int answer = await Ask(Lang.T("Cartridge.Modified"), Lang.F("Cartridge.ModifiedSave", name),
            Lang.T("Main.Save"), Lang.T("Main.DonTSave"), Lang.T("Main.Cancel"));
        if (answer == 2 || answer < 0)
            return false;
        return answer == 1 || await SaveCartridge(saveAs: false);
    }

    /// <summary>The disks, the cartridge and the ROMs changed: saved or not (false: the user cancels).</summary>
    async Task<bool> ConfirmSaveMedia() =>
        await ConfirmSaveDisk(DiskDrive.A) && await ConfirmSaveDisk(DiskDrive.B) && await ConfirmSaveCartridge() && await ConfirmSaveRoms();

    // ------------------------------------------------------------------ tests
    public Task<bool> LoadSnapshotDataForTest(byte[] data, string path) => LoadSnapshotData(data, path);
    public bool CartridgeModifiedForTest => _cartridgeModified;
}
