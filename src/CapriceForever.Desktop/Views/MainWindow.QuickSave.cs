// Quick save / quick load: snapshots without file dialog, stored in
// <snapshots folder>/<game name>/Emplacement <n>.sna (F3 = save, Shift+F3 = load).
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    /// <summary>Last snapshot loaded from a file (gives the game name when no media is inserted).</summary>
    string _lastSnapshotPath;
    string _flashMessage;
    DateTime _flashUntil;

#if MOBILE
    /// <summary>Default folder: "Snap" in the folder of the application (Android, iOS: that of the executable is read-only).</summary>
    public static string DefaultSnapshotsDirectory => Path.Combine(AppSettings.Folder, "Snap");
#else
    /// <summary>Default folder: "Snap" next to the executable.</summary>
    public static string DefaultSnapshotsDirectory => Path.Combine(AppContext.BaseDirectory, "Snap");
#endif

    string SnapshotsDirectory =>
        string.IsNullOrWhiteSpace(_settings.SnapshotsDirectory) ? DefaultSnapshotsDirectory : _settings.SnapshotsDirectory;

    /// <summary>Creates the snapshots folder if needed; returns an error message or null.</summary>
    string EnsureSnapshotsDirectory()
    {
        try
        {
            Directory.CreateDirectory(SnapshotsDirectory);
            return null;
        }
        catch (Exception ex)
        {
            return Lang.F("Main.CannotCreateSnapshotsFolderNNNN", SnapshotsDirectory, ex.Message) +
                   Lang.T("Main.ChooseAnotherOneFilePreferences");
        }
    }

    void InitQuickSave()
    {
        // the folder is created at startup if it does not exist (silently: reported on the first save)
        EnsureSnapshotsDirectory();
        BuildSlotsMenu();
    }

    // ------------------------------------------------------------------ game name
    static readonly Regex FaceSuffix = new(
        @"[\s_\-]*[\(\[]?\s*(face|side|disk|disc|disque|cassette|tape)\s*[a-z0-9]{1,2}\s*[\)\]]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Name of the current game: disk A, then disk B, tape, cartridge, last loaded snapshot.</summary>
    string CurrentGameName()
    {
        string source = _diskPaths[0] ?? _diskPaths[1] ?? _tapePath;
        if (source == null && _profile?.IsPlus == true)
        {
            string cart = _runner.CartridgePath;
            if (cart != null && !Cartridge.IsSystem(cart))
                source = cart;
        }
        source ??= _lastSnapshotPath;
        string name;
        if (source == null)
            name = Lang.T("Main.NoGame");
        else if (MediaArchive.TrySplit(source, out string archive, out _))
            name = Path.GetFileNameWithoutExtension(archive);      // a game archive gives its name to all its files
        else
            name = FaceSuffix.Replace(Path.GetFileNameWithoutExtension(source), "");
        return SafeFolderName(name);
    }

    static string SafeFolderName(string name)
    {
        System.Collections.Generic.HashSet<char> invalid = [.. Path.GetInvalidFileNameChars(), .. new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }];
        StringBuilder sb = new();
        foreach (char c in name)
            sb.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
        string s = sb.ToString().Trim().TrimEnd('.').Trim();
        return s.Length == 0 ? Lang.T("Main.NoGame") : s;
    }

    string QuickSavePath(int slot) => Path.Combine(SnapshotsDirectory, CurrentGameName(), $"Emplacement {slot}.sna");

    void Flash(string text)
    {
        _flashMessage = text;
        _flashUntil = DateTime.Now.AddSeconds(3);
        UpdateStatus();
    }

    // ------------------------------------------------------------------ save / load
    async Task QuickSave()
    {
        string error = EnsureSnapshotsDirectory();
        if (error != null)
        {
            ShowMessage(Lang.T("Main.QuickSave"), error);
            return;
        }
        int slot = _settings.QuickSaveSlot;
        string path = QuickSavePath(slot);
        error = await _runner.InvokeAsync(m =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, m.SaveSnapshot());
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(Lang.T("Main.QuickSave"), error);
            return;
        }
        Flash(Lang.F("Main.QuickSave2", slot, CurrentGameName()));
    }

    async Task QuickLoad()
    {
        if (NetRefuses())
            return;
        int slot = _settings.QuickSaveSlot;
        string path = QuickSavePath(slot);
        if (!File.Exists(path))
        {
            Flash(Lang.F("Main.NoQuickSave", slot, CurrentGameName()));
            return;
        }
        byte[] data;
        SnapshotInfo info;
        try
        {
            data = await File.ReadAllBytesAsync(path);
            info = SnapshotInfo.Read(data);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.QuickLoad"), ex.Message);
            return;
        }

        if (info.CpcModel == CurrentSnapshotModel())
        {
            // same machine: loaded into the running CPC, the disks and the tape stay inserted
            ReleaseAllKeys();
            string error = await _runner.InvokeAsync(m =>
            {
                try
                {
                    m.LoadSnapshot(data);
                    NetResyncNow(m);
                    return null;
                }
                catch (Exception ex)
                {
                    return ex.Message;
                }
            });
            if (error != null)
            {
                ShowMessage(Lang.T("Main.QuickLoad"), error);
                return;
            }
        }
        else
        {
            // other machine: restart as for an ordinary snapshot
            string game = CurrentGameName();
            await LoadSnapshot(path, recent: false);
            _lastSnapshotPath = Path.Combine(Path.GetDirectoryName(path), game + ".sna");
        }
        Flash(Lang.F("Main.QuickLoad2", slot, CurrentGameName()));
        Screen.Focus();
    }

    /// <summary>CPC model code of the snapshot header for the current machine.</summary>
    int CurrentSnapshotModel()
    {
        if (_profile == null)
            return -1;
        return _profile.Device switch
        {
            Core.Native.CPC_MODEL_464_UK or Core.Native.CPC_MODEL_464_FR or Core.Native.CPC_MODEL_464_SP => 0,
            Core.Native.CPC_MODEL_664_UK or Core.Native.CPC_MODEL_664_FR => 1,
            Core.Native.PLUS_MODEL_6128_UK or Core.Native.PLUS_MODEL_6128_FR or Core.Native.PLUS_MODEL_6128_SP => 4,
            Core.Native.PLUS_MODEL_464_UK or Core.Native.PLUS_MODEL_464_FR or Core.Native.PLUS_MODEL_464_SP => 5,
            _ => 2,
        };
    }

    // ------------------------------------------------------------------ menu
    void BuildSlotsMenu()
    {
        SlotsMenu.Items.Clear();
        for (int i = 1; i <= 9; i++)
        {
            int slot = i;
            MenuItem item = new()
            {
                Header = Lang.F("Main.Slot", slot),
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "slot",
                IsChecked = slot == _settings.QuickSaveSlot,
            };
            item.Click += (_, _) =>
            {
                _settings.QuickSaveSlot = slot;
                BuildSlotsMenu();
                Flash(Lang.F("Main.QuickSaveSlot", slot));
            };
            SlotsMenu.Items.Add(item);
        }
    }

    async void OnQuickSave(object s, RoutedEventArgs e) => await QuickSave();
    async void OnQuickLoad(object s, RoutedEventArgs e) => await QuickLoad();

    async void OnOpenSnapshotsFolder(object s, RoutedEventArgs e)
    {
        string error = EnsureSnapshotsDirectory();
        if (error != null)
        {
            ShowMessage("Snapshots", error);
            return;
        }
        string game = Path.Combine(SnapshotsDirectory, CurrentGameName());
        string dir = Directory.Exists(game) ? game : SnapshotsDirectory;
        await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(dir));
    }

    /// <summary>The folder of the profiles shown in the Préférences: the one chosen, or the default one.</summary>
    string ProfilesDirectoryShown => !string.IsNullOrWhiteSpace(_settings.ProfilesDirectory) ? _settings.ProfilesDirectory : DefaultProfilesDirectory;

    async void OnPreferences(object s, RoutedEventArgs e)
    {
        PreferencesWindow dlg = new(_settings.RomsDirectory, ProfilesDirectoryShown, DefaultProfilesDirectory, _settings.SnapshotsDirectory, DefaultSnapshotsDirectory,
            _settings.AutoTurboDisk, _settings.AutoTurboTape, AppTheme.Current,
            (_settings.DebuggerHeatWarm, _settings.DebuggerHeatHot, _settings.DebuggerHeatHottest))
        {
            Icon = Icon
        };
        WindowPlacement.Attach(dlg, "Preferences", _settings);
        await dlg.ShowDialog(this);
        if (!dlg.Accepted)
            return;
        _runner.AutoTurboDisk = _settings.AutoTurboDisk = dlg.AutoTurboDisk;
        _runner.AutoTurboTape = _settings.AutoTurboTape = dlg.AutoTurboTape;
        // the heat of the code coverage (Débogueur Z80)
        (_settings.DebuggerHeatWarm, _settings.DebuggerHeatHot, _settings.DebuggerHeatHottest) = dlg.HeatLevels;
        if (_debugger != null)
            await _debugger.HeatLevelsChanged();
        foreach (DebuggerWindow view in _debuggerViews)
            await view.HeatLevelsChanged();
        // the theme of the interface (already applied while it was chosen)
        dlg.ChosenTheme.Apply();
        dlg.ChosenTheme.ToSettings(_settings);
        _settings.SnapshotsDirectory = dlg.SnapshotsDirectory;
        string error = EnsureSnapshotsDirectory();
        if (error != null)
            ShowMessage("Snapshots", error);
        // the folder of the profiles: the menu Machine made again with its .ini (null: next to the ROMs folder)
        if (dlg.ProfilesDirectory != _settings.ProfilesDirectory)
        {
            _settings.ProfilesDirectory = dlg.ProfilesDirectory;
            BuildProfilesMenu();
        }
        if (dlg.RomsDirectory != _settings.RomsDirectory)
        {
            _settings.RomsDirectory = dlg.RomsDirectory;
            if (_profile == null)
                StartEmulation();
            else
                ChangeModel(_profile);
        }
        _settings.Save();
    }
}
