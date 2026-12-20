// Recent files (not in the original Caprice Forever): Disquettes > Lecteur A / Lecteur B > Fichiers récents,
// Cassette > Fichiers récents, Cartouche > Fichiers récents and Fichier > Snapshots récents.
// Each menu has its own list (the 10 last files, the last one first), kept in the settings of the user.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    enum RecentList
    {
        DiskA,
        DiskB,
        Tapes,
        Cartridges,
        Snapshots
    }

    const int RecentCount = 10;

    List<string> RecentOf(RecentList list) => list switch
    {
        RecentList.DiskA => _settings.RecentDiskA ??= [],
        RecentList.DiskB => _settings.RecentDiskB ??= [],
        RecentList.Tapes => _settings.RecentTapes ??= [],
        RecentList.Cartridges => _settings.RecentCartridges ??= [],
        _ => _settings.RecentSnapshots ??= [],
    };

    MenuItem RecentMenuOf(RecentList list) => list switch
    {
        RecentList.DiskA => RecentDiskAMenu,
        RecentList.DiskB => RecentDiskBMenu,
        RecentList.Tapes => RecentTapesMenu,
        RecentList.Cartridges => RecentCartridgesMenu,
        _ => RecentSnapshotsMenu,
    };

    /// <summary>Puts a file at the top of a list (once only) and keeps the settings.</summary>
    void AddRecent(RecentList list, string path)
    {
        if (string.IsNullOrEmpty(path))
            return;
        List<string> files = RecentOf(list);
        files.RemoveAll(f => SamePath(f, path));
        files.Insert(0, path);
        if (files.Count > RecentCount)
            files.RemoveRange(RecentCount, files.Count - RecentCount);
        _settings.Save();
        BuildRecentMenu(list);
    }

    static bool SamePath(string a, string b) =>
        string.Equals(a, b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    void BuildRecentMenus()
    {
        foreach (RecentList list in Enum.GetValues<RecentList>())
            BuildRecentMenu(list);
    }

    void BuildRecentMenu(RecentList list)
    {
        MenuItem menu = RecentMenuOf(list);
        List<string> files = RecentOf(list);
        menu.Items.Clear();
        if (files.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = Lang.T("Menu.RecentEmpty"), IsEnabled = false });
            return;
        }
        for (int i = 0; i < files.Count; i++)
        {
            string path = files[i];
            // 1 to 9 then 0 as the key of the menu; "_" of the name doubled so that it is shown
            string number = i < 9 ? (i + 1).ToString() : "0";
            MenuItem item = new() { Header = "_" + number + "  " + MediaArchive.DisplayName(path).Replace("_", "__") };
            ToolTip.SetTip(item, path);
            item.Click += async (_, _) => await OpenRecent(list, path);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        MenuItem clear = new() { Header = Lang.T("Menu.ClearRecent") };
        clear.Click += (_, _) =>
        {
            files.Clear();
            _settings.Save();
            BuildRecentMenu(list);
        };
        menu.Items.Add(clear);
    }

    async Task OpenRecent(RecentList list, string path)
    {
        // the file (or its archive) no longer exists: taken out of the list
        string file = MediaArchive.TrySplit(path, out string archive, out _) ? archive : path;
        if (!File.Exists(file))
        {
            RecentOf(list).RemoveAll(f => SamePath(f, path));
            _settings.Save();
            BuildRecentMenu(list);
            ShowMessage(Lang.T("Main.RecentMissing"), Lang.F("Main.RecentMissingText", path));
            return;
        }
        switch (list)
        {
            case RecentList.DiskA:
                await InsertDisk(DiskDrive.A, path, run: false);
                break;
            case RecentList.DiskB:
                await InsertDisk(DiskDrive.B, path, run: false);
                break;
            case RecentList.Tapes:
                await InsertTape(path, run: false);
                break;
            case RecentList.Cartridges:
                await InsertCartridge(path);
                break;
            default:
                await LoadSnapshot(path);
                break;
        }
        Screen.Focus();
    }

    public void OpenRecentForTest(int list, int index) => _ = OpenRecent((RecentList)list, RecentOf((RecentList)list)[index]);
    public string DiskPathForTest(int drive) => _diskPaths[drive];
    public IReadOnlyList<string> RecentForTest(int list) => RecentOf((RecentList)list);
    public IEnumerable<string> RecentMenuForTest(int list)
    {
        foreach (object x in RecentMenuOf((RecentList)list).Items)
            yield return x is MenuItem mi ? mi.Header + (mi.IsEnabled ? "" : " [inactif]") : "----";
    }
}
