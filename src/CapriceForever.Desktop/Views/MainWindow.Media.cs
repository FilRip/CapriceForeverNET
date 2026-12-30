// Disks, tapes and snapshots (menus, drag and drop, automatic start).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    readonly string[] _diskPaths = new string[2];
    string _tapePath;

    static FilePickerFileType DiskFiles => new(Lang.T("Main.DiskImagesDsk")) { Patterns = new[] { "*.dsk", "*.DSK" } };
    static FilePickerFileType DiskOpenFiles => new(Lang.T("Main.DiskImagesDskIpfRaw"))
    {
        Patterns = new[] { "*.dsk", "*.ipf", "*.raw", "*.DSK", "*.IPF", "*.RAW" }
    };
    static FilePickerFileType TapeFiles => new(Lang.T("Main.TapesCdtTzxCswWav")) { Patterns = new[] { "*.cdt", "*.tzx", "*.csw", "*.wav", "*.CDT", "*.TZX", "*.CSW", "*.WAV" } };
    static readonly FilePickerFileType SnapshotFiles = new("Snapshots (*.sna)") { Patterns = new[] { "*.sna", "*.SNA" } };
    static FilePickerFileType CartridgeFiles => new(Lang.T("Main.CPCGX4000CartridgesCpr")) { Patterns = new[] { "*.cpr", "*.xpr", "*.cro", "*.CPR", "*.XPR", "*.CRO" } };
    static FilePickerFileType AllCpcFiles => new(Lang.T("Main.CPCFilesDskSnaCdtTzxCswWavCprZip"))
    {
        Patterns = new[] { "*.dsk", "*.ipf", "*.raw", "*.sna", "*.cdt", "*.tzx", "*.csw", "*.wav", "*.cpr", "*.xpr", "*.cro", "*.zip", "*.rar",
                         "*.DSK", "*.IPF", "*.RAW", "*.SNA", "*.CDT", "*.TZX", "*.CSW", "*.WAV", "*.CPR", "*.XPR", "*.CRO", "*.ZIP", "*.RAR" }
    };

    /// <summary>Same filter plus the .zip and .rar archives (open dialogs).</summary>
    static FilePickerFileType WithZip(FilePickerFileType t) =>
        new(t.Name.Replace(")", ", *.zip, *.rar)"))
        {
            Patterns = t.Patterns.Concat(new[] { "*.zip", "*.ZIP", "*.rar", "*.RAR" }).ToArray()
        };

    enum MediaKind
    {
        Unknown,
        Disk,
        Tape,
        Snapshot,
        Cartridge
    }

    static MediaKind KindOf(string path) => Path.GetExtension(MediaArchive.DisplayName(path) ?? "").ToLowerInvariant() switch
    {
        ".dsk" or ".ipf" or ".raw" => MediaKind.Disk,
        ".cdt" or ".tzx" or ".csw" or ".wav" => MediaKind.Tape,
        ".sna" => MediaKind.Snapshot,
        ".cpr" or ".xpr" or ".cro" => MediaKind.Cartridge,
        _ => MediaKind.Unknown,
    };

    void InitMedia()
    {
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        });
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            string file = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.LocalPath();
            if (file != null)
                await OpenAndRun(file);
        });
    }

    async Task<string> PickFile(string title, params FilePickerFileType[] types)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = types,
        });
        return files.FirstOrDefault()?.LocalPath();
    }

    async Task<string> PickSaveFile(string title, string suggested, FilePickerFileType type, string folder = null)
    {
        IStorageFolder start = folder != null && Directory.Exists(folder) ? await StorageProvider.TryGetFolderFromPathAsync(folder) : null;
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedStartLocation = start,
            SuggestedFileName = suggested,
            DefaultExtension = type.Patterns[0].TrimStart('*', '.'),
            FileTypeChoices = new[] { type },
        });
        return file?.LocalPath();
    }

    static string KindLabel(MediaKind k) => k switch
    {
        MediaKind.Disk => Lang.T("Main.Disk"),
        MediaKind.Tape => Lang.T("Main.Tape"),
        MediaKind.Snapshot => "snapshot",
        MediaKind.Cartridge => Lang.T("Main.Cartridge3"),
        _ => "",
    };

    /// <summary>
    /// For a .zip archive: returns "archive|file" of the compatible file, after asking which one when
    /// there are several. Returns the path itself for an ordinary file, null if cancelled.
    /// </summary>
    async Task<string> ResolveArchive(string path, params MediaKind[] kinds)
    {
        if (!MediaArchive.IsArchive(path))
            return path;
        IReadOnlyList<(string Name, long Size)> entries;
        try
        {
            entries = MediaArchive.List(path);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Archive"), Lang.F("Main.CannotReadN", Path.GetFileName(path), ex.Message));
            return null;
        }
        List<(string Name, long Size)> found = entries.Where(e => kinds.Contains(KindOf(e.Name))).ToList();
        if (found.Count == 0)
        {
            string wanted = string.Join(", ", kinds.Select(KindLabel));
            ShowMessage(Lang.T("Main.Archive"), Lang.F("Main.ArchiveContainsNoCompatibleFile", Path.GetFileName(path), wanted));
            return null;
        }
        if (found.Count == 1)
            return MediaArchive.Combine(path, found[0].Name);
        string chosen = await ChooseFile(Path.GetFileName(path), found);
        return chosen == null ? null : MediaArchive.Combine(path, chosen);
    }

    /// <summary>Dialog listing the compatible files of an archive.</summary>
    Task<string> ChooseFile(string archiveName, List<(string Name, long Size)> files)
    {
        TaskCompletionSource<string> tcs = new();
        bool multiKind = files.Select(f => KindOf(f.Name)).Distinct().Count() > 1;
        List<string> items = files.Select(f =>
        {
            string size = f.Size >= 1024 * 1024 ? $"{f.Size / (1024.0 * 1024):0.0} Mo" : $"{Math.Max(1, f.Size / 1024)} Ko";
            return $"{f.Name}   ({(multiKind ? KindLabel(KindOf(f.Name)) + ", " : "")}{size})";
        }).ToList();
        ListBox list = new() { ItemsSource = items, SelectedIndex = 0, MinHeight = 120, MaxHeight = 360 };
        Button ok = new() { Content = Lang.T("Main.Insert"), IsDefault = true, MinWidth = 90 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        Window dlg = new()
        {
            Icon = Icon,
            Title = Lang.T("Main.Archive2") + archiveName,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = Lang.F("Main.ArchiveContainsCompatibleFilesWhich", files.Count), TextWrapping = TextWrapping.Wrap },
                    list,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
                },
            },
        };
        string result = null;
        void Accept()
        {
            if (list.SelectedIndex < 0)
                return;
            result = files[list.SelectedIndex].Name;
            dlg.Close();
        }
        ok.Click += (_, _) => Accept();
        list.DoubleTapped += (_, _) => Accept();
        cancel.Click += (_, _) => dlg.Close();
        dlg.Closed += (_, _) => tcs.TrySetResult(result);
        dlg.Opened += (_, _) => list.Focus();
        dlg.ShowDialog(this);
        return tcs.Task;
    }

    /// <summary>Opens any CPC file and starts it (also used for drag and drop).</summary>
    public async Task OpenAndRun(string path)
    {
        path = await ResolveArchive(path, MediaKind.Disk, MediaKind.Tape, MediaKind.Snapshot, MediaKind.Cartridge);
        if (path == null)
        {
            Screen.Focus();
            return;
        }
        switch (KindOf(path))
        {
            case MediaKind.Disk:
                await InsertDisk(DiskDrive.A, path, run: true);
                break;
            case MediaKind.Tape:
                await InsertTape(path, run: true);
                break;
            case MediaKind.Snapshot:
                await LoadSnapshot(path);
                break;
            case MediaKind.Cartridge:
                await InsertCartridge(path);
                break;
            default:
                ShowMessage(Lang.T("Main.UnknownFile"), Lang.T("Main.SupportedFormatsDisksDskTapesCdtTzx"));
                break;
        }
        Screen.Focus();
    }

    // ------------------------------------------------------------------ disks
    /// <summary>Inserts a disk (and starts it); returns the path inserted ("archive.zip|entry" for an archive), or null.</summary>
    async Task<string> InsertDisk(DiskDrive drive, string path, bool run)
    {
        if (NetRefuses())
            return null;
        path = await ResolveArchive(path, MediaKind.Disk);
        if (path == null)
            return null;
        if (!await ConfirmSaveDisk(drive))
            return null;
        byte[] data;
        bool readOnly;
        try
        {
            data = await Task.Run(() => MediaArchive.Read(path));
            readOnly = MediaArchive.IsReadOnly(path);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CannotRead"), ex.Message);
            return null;
        }
        // IPF for another computer (TEmulator asks before loading it)
        if (Core.Disk.FluxDiskImage.IsIpf(data) && !Core.Disk.FluxDiskImage.IpfIsAmstrad(data))
        {
            int answer = await Ask(Lang.T("Main.IPFImage"), Lang.F("Main.NotIPFImageAmstradCPCNLoadAnyway", MediaArchive.DisplayName(path)), Lang.T("BasicDebugger.Load"), Lang.T("Main.Cancel"));
            if (answer != 0)
                return null;
        }
        string name = MediaArchive.DisplayName(path);
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                m.InsertDisk(drive, data, name, readOnly);
                if (run && drive == DiskDrive.A)
                    m.RunDisk();
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(Lang.T("Main.Disk2"), error);
            return null;
        }
        _diskPaths[(int)drive] = path;
        AddRecent(drive == DiskDrive.A ? RecentList.DiskA : RecentList.DiskB, path);
        (drive == DiskDrive.A ? WriteProtectAItem : WriteProtectBItem).IsChecked = readOnly;
        UpdateStatus();
        return path;
    }

    async Task<bool> SaveDisk(DiskDrive drive, string path)
    {
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                byte[] img = m.GetDiskImage(drive);
                if (img == null)
                    return Lang.T("Main.NoDiskThisDrive");
                File.WriteAllBytes(path, img);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(Lang.T("Main.SavingDisk"), error);
            return false;
        }
        _diskPaths[(int)drive] = path;
        return true;
    }

    /// <summary>Asks to save the disk if the CPC modified it. Returns false if the user cancels.</summary>
    async Task<bool> ConfirmSaveDisk(DiskDrive drive)
    {
        string path = _diskPaths[(int)drive];
        if (path == null)
            return true;
        bool modified = await _runner.InvokeAsync(m => m.IsDiskInserted(drive) && m.IsDiskModified(drive));
        if (!modified)
            return true;
        int answer = await Ask(Lang.T("Main.DiskModified"),
            Lang.F("Main.DiskDriveHasBeenModifiedNSaveChanges", drive, MediaArchive.DisplayName(path)),
            Lang.T("Main.Save"), Lang.T("Main.DonTSave"), Lang.T("Main.Cancel"));
        if (answer == 2 || answer < 0)
            return false;
        if (answer == 0)
            return await SaveDiskMenu(drive, MediaArchive.IsInArchive(path) || CpcMachine.IsConvertedDiskImage(MediaArchive.DisplayName(path)));
        return true;
    }

    async Task EjectDisk(DiskDrive drive)
    {
        if (NetRefuses() || !await ConfirmSaveDisk(drive))
            return;
        _runner.Post(m => m.EjectDisk(drive));
        _diskPaths[(int)drive] = null;
        _diskModified[(int)drive] = false;
        UpdateStatus();
    }

    async void OnInsertDiskA(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.Drive"), WithZip(DiskOpenFiles));
        if (p != null)
            await InsertDisk(DiskDrive.A, p, false);
    }
    async void OnInsertDiskAndRun(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.Drive"), WithZip(DiskOpenFiles));
        if (p != null)
            await InsertDisk(DiskDrive.A, p, true);
    }
    async void OnInsertDiskB(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.DriveB"), WithZip(DiskOpenFiles));
        if (p != null)
            await InsertDisk(DiskDrive.B, p, false);
    }
    async void OnInsertCatalogRunA(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.Drive"), WithZip(DiskOpenFiles));
        if (p != null)
            await InsertCatalogRun(DiskDrive.A, p);
    }
    async void OnInsertCatalogRunB(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.DriveB"), WithZip(DiskOpenFiles));
        if (p != null)
            await InsertCatalogRun(DiskDrive.B, p);
    }
    /// <summary>Disques > Insérer des disquettes: several disks chosen at once, the first in drive A, the second in B.</summary>
    async void OnInsertDisks(object s, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("Main.InsertDisks"),
            AllowMultiple = true,
            FileTypeFilter = new[] { WithZip(DiskOpenFiles) },
        });
        await InsertDisks([.. files.Select(f => f.LocalPath()).Where(p => p != null)]);
    }

    /// <summary>
    /// The disks in the drives, in the order of their names (Face A, Face B...): the first in A, the second in B; the
    /// others are not inserted (a message gives them).
    /// </summary>
    public async Task InsertDisks(IReadOnlyList<string> paths)
    {
        List<string> sorted = [.. paths.OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)];
        if (sorted.Count == 0)
            return;
        await InsertDisk(DiskDrive.A, sorted[0], false);
        if (sorted.Count > 1)
            await InsertDisk(DiskDrive.B, sorted[1], false);
        if (sorted.Count > 2)
            ShowMessage(Lang.T("Main.InsertDisks"), Lang.F("Main.OnlyTwoDisksInserted", Path.GetFileName(sorted[0]), Path.GetFileName(sorted[1]))
                + "\n" + string.Join("\n", sorted.Skip(2).Select(p => "  " + Path.GetFileName(p))));
    }

    async void OnInsertFolderA(object s, RoutedEventArgs e) => await InsertFolder(DiskDrive.A);
    async void OnInsertFolderB(object s, RoutedEventArgs e) => await InsertFolder(DiskDrive.B);

    /// <summary>
    /// Disques > Lecteur > Insérer un répertoire: the files of a folder on a new DATA disk in the drive, as with a
    /// folder on the command line, but nothing is started.
    /// </summary>
    async Task InsertFolder(DiskDrive drive)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Lang.T(drive == DiskDrive.A ? "Main.Drive" : "Main.DriveB"),
            AllowMultiple = false,
        });
        IStorageFolder folder = folders.FirstOrDefault();
        if (folder == null)
            return;
        List<(string FileName, byte[] Data)> items;
#if MOBILE
        // Android, iOS: a folder chosen outside the application has no path that can be read, only its items
        items = [];
        try
        {
            List<IStorageFile> files = [];
            await foreach (IStorageItem item in folder.GetItemsAsync())
                if (item is IStorageFile file)
                    files.Add(file);
            foreach (IStorageFile file in files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                await using Stream stream = await file.OpenReadAsync();
                using MemoryStream memory = new();
                await stream.CopyToAsync(memory);
                items.Add((file.Name, memory.ToArray()));
            }
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CannotRead"), ex.Message);
            return;
        }
#else
        string path = folder.TryGetLocalPath();
        if (path == null)
            return;
        items = await ReadFolder(path);
        if (items == null)
            return;
#endif
        await FolderDisk(folder.Name, items, drive, false);
    }

    /// <summary>For the tests: Insérer un répertoire without the dialog box.</summary>
    public Task InsertCartridgeForTest(string path) => InsertCartridge(path);
    public Task EjectCartridgeForTest() => EjectCartridge();
    public bool EjectCartridgeEnabledForTest
    {
        get
        {
            OnCartridgeMenuOpened(null, null);
            return EjectCartridgeItem.IsEnabled;
        }
    }

    public async Task InsertFolderForTest(int drive, string folder)
    {
        List<(string FileName, byte[] Data)> items = await ReadFolder(folder);
        if (items != null)
            await FolderDisk(Path.GetFileName(folder), items, (DiskDrive)drive, false);
    }

    async void OnSaveDiskA(object s, RoutedEventArgs e) => await SaveDiskMenu(DiskDrive.A, false);
    async void OnSaveDiskB(object s, RoutedEventArgs e) => await SaveDiskMenu(DiskDrive.B, false);
    async void OnSaveDiskAAs(object s, RoutedEventArgs e) => await SaveDiskMenu(DiskDrive.A, true);
    async void OnSaveDiskBAs(object s, RoutedEventArgs e) => await SaveDiskMenu(DiskDrive.B, true);
    async void OnEjectDiskA(object s, RoutedEventArgs e) => await EjectDisk(DiskDrive.A);
    async void OnEjectDiskB(object s, RoutedEventArgs e) => await EjectDisk(DiskDrive.B);
    void OnRunDiskA(object s, RoutedEventArgs e)
    {
        if (NetRefuses())
            return;
        _runner.Post(m => m.RunDisk());
        Screen.Focus();
    }

    /// <summary>Saves the disk (a disk read from an archive is saved as a new .dsk file).</summary>
    async Task<bool> SaveDiskMenu(DiskDrive drive, bool saveAs)
    {
        string path = _diskPaths[(int)drive];
        if (path == null && !saveAs)
        {
            ShowMessage(Lang.T("Main.Disk2"), Lang.T("Main.NoDiskThisDrive"));
            return false;
        }
        // an archive, an IPF or a RAW image is never overwritten: the disk is saved as a new .dsk
        if (saveAs || path == null || MediaArchive.IsInArchive(path) || CpcMachine.IsConvertedDiskImage(MediaArchive.DisplayName(path)))
        {
            string suggested = path == null ? "disque.dsk" : Path.ChangeExtension(MediaArchive.DisplayName(path), ".dsk");
            path = await PickSaveFile(Lang.F("Main.SaveDiskDrive", drive), suggested, DiskFiles,
                path != null ? MediaArchive.Folder(path) : null);
            if (path == null)
                return false;
        }
        bool ok = await SaveDisk(drive, path);
        UpdateStatus();
        return ok;
    }

    void OnWriteProtectA(object s, RoutedEventArgs e) => ToggleWriteProtect(DiskDrive.A, WriteProtectAItem);
    void OnWriteProtectB(object s, RoutedEventArgs e) => ToggleWriteProtect(DiskDrive.B, WriteProtectBItem);

    /// <summary>The write protection boxes show the state of the drives (snapshot, session, restart...).</summary>
    async void RefreshWriteProtectItems()
    {
        (bool a, bool b, bool ia, bool ib) = await _runner.InvokeAsync(m => (m.IsDiskWriteProtected(DiskDrive.A), m.IsDiskWriteProtected(DiskDrive.B),
                                                         m.IsDiskInserted(DiskDrive.A), m.IsDiskInserted(DiskDrive.B)));
        WriteProtectAItem.IsChecked = ia && a;
        WriteProtectBItem.IsChecked = ib && b;
    }

    /// <summary>
    /// The protection of the drive is reversed, then the box shows it. The state is taken from the emulator, not
    /// from the box: a checkbox menu item already reverses its own mark when clicked (Avalonia 11), reversing it
    /// again here left the mark unchanged and the protection never set.
    /// </summary>
    async void ToggleWriteProtect(DiskDrive drive, MenuItem item)
    {
        if (NetRefuses())
        {
            item.IsChecked = !item.IsChecked;
            return;
        }
        bool value = await _runner.InvokeAsync(m =>
        {
            bool v = !m.IsDiskWriteProtected(drive);
            m.SetDiskWriteProtected(drive, v);
            return v;
        });
        item.IsChecked = value;
        Screen.Focus();
    }

    // ------------------------------------------------------------------ tapes
    async Task InsertTape(string path, bool run)
    {
        if (NetRefuses())
            return;
        path = await ResolveArchive(path, MediaKind.Tape);
        if (path == null)
            return;
        byte[] data;
        try
        {
            data = await Task.Run(() => MediaArchive.Read(path));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CannotRead"), ex.Message);
            return;
        }
        string name = MediaArchive.DisplayName(path);
        bool hasDisc = _profile != null && _profile.FloppyDrive && (_profile.IsPlus || _profile.UpperROMs[7] != MachineProfile.EmptyRom);
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                m.InsertTape(data, name);
                if (run)
                {
                    m.Reset();
                    m.PlayTape();
                    // RUN" then a key for "Press PLAY then any key" (|TAPE first on machines with a disc drive)
                    m.AutoType(m.AutoTypeStartBasic + (hasDisc ? "|tape\n" : "") + "run\"\n\n", 100);
                }
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(Lang.T("Main.Tape2"), error);
            return;
        }
        _tapePath = path;
        AddRecent(RecentList.Tapes, path);
        UpdateStatus();
    }

    async void OnInsertTape(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.Tape2"), WithZip(TapeFiles));
        if (p != null)
            await InsertTape(p, false);
    }
    async void OnInsertTapeAndRun(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.Tape2"), WithZip(TapeFiles));
        if (p != null)
            await InsertTape(p, true);
    }
    // while a new tape is recorded, Play, Stop and Rewind end the recording (the tape is then read from its start)
    async void OnTapePlay(object s, RoutedEventArgs e)
    {
        if (NetRefuses())
            return;
        await FinishTapeRecording(reinsert: true);
        _runner.Post(m =>
        {
            if (m.IsTapeInserted)
                m.PlayTape();
        });
        Screen.Focus();
    }
    async void OnTapeStop(object s, RoutedEventArgs e)
    {
        if (NetRefuses())
            return;
        if (_tapeRecording)
            await FinishTapeRecording(reinsert: true);
        else
            _runner.Post(m => m.StopTape());
        Screen.Focus();
    }
    async void OnTapeRewind(object s, RoutedEventArgs e)
    {
        if (NetRefuses())
            return;
        await FinishTapeRecording(reinsert: true);
        _runner.Post(m =>
        {
            if (m.IsTapeInserted)
                m.RewindTape();
        });
        Screen.Focus();
    }
    async void OnTapeEject(object s, RoutedEventArgs e)
    {
        if (NetRefuses())
            return;
        await FinishTapeRecording(reinsert: false);
        _runner.Post(m => m.EjectTape());
        _tapePath = null;
        UpdateStatus();
    }

    // ------------------------------------------------------------------ snapshots
    async Task LoadSnapshot(string path, bool recent = true)
    {
        if (NetRefuses())
            return;
        path = await ResolveArchive(path, MediaKind.Snapshot);
        if (path == null)
            return;
        byte[] data;
        try
        {
            data = await Task.Run(() => MediaArchive.Read(path));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Snapshot"), ex.Message);
            return;
        }
        if (await LoadSnapshotData(data, path) && recent)
            AddRecent(RecentList.Snapshots, path);
    }

    /// <summary>
    /// Puts the machine of a snapshot and loads it; <paramref name="after"/> runs on the emulation thread just after
    /// (SNR session: disks, start of the playing). Returns false if nothing was done.
    /// </summary>
    async Task<bool> LoadSnapshotData(byte[] data, string path, Action<CpcMachine> after = null, Action beforeRestart = null)
    {
        SnapshotInfo info;
        try
        {
            info = SnapshotInfo.Read(data);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Snapshot"), ex.Message);
            return false;
        }
        if (info.CpcModel == 3 || info.CpcModel > 5)
        {
            ShowMessage(Lang.T("Main.Snapshot"), info.CpcModel == 6
                ? Lang.T("Main.ThisSnapshotWasTakenGX4000Load")
                : Lang.F("Main.UnknownCPCModelSnapshot", info.CpcModel));
            return false;
        }
        // Same machine as the snapshot, in the language of the current machine
        // (a CPC+ snapshot keeps the current cartridge, unless it has its own: CART / CFCR chunks)
        MachineProfile profile = (_profile ?? MachineProfile.BuiltIn[3]).Clone();
        if (info.CpcModel >= 4)
        {
            MachineProfile plus = PlusProfileFor(profile);
            bool want464 = info.CpcModel == 5;
            bool is464 = plus.Device <= Core.Native.PLUS_MODEL_464_SP;
            if (want464 != is464)
            {
                plus.Device += want464 ? -3 : 3;
                plus.FloppyDrive = plus.Memory64k = !want464;
            }
            if (plus.Device != profile.Device)
                plus.Name = MachineProfile.DeviceLabels[plus.Device];
            profile = plus;
        }
        int lang = profile.Device switch
        {
            Core.Native.CPC_MODEL_464_FR or Core.Native.CPC_MODEL_664_FR or Core.Native.CPC_MODEL_6128_FR
                or Core.Native.PLUS_MODEL_464_FR or Core.Native.PLUS_MODEL_6128_FR => 1,
            Core.Native.CPC_MODEL_464_SP or Core.Native.CPC_MODEL_6128_SP
                or Core.Native.PLUS_MODEL_464_SP or Core.Native.PLUS_MODEL_6128_SP => 2,
            _ => 0,
        };
        if (info.CpcModel < 4 && profile.IsPlus)
        {
            // CPC+ -> classic CPC: standard ROMs
            profile.LowerROM = MachineProfile.DefaultOS;
            profile.UpperROMs = MachineProfile.DefaultUpperROMs(true);
            profile.CartridgeFilename = "None";
            profile.CRTCType = 0;
            profile.FloppyDrive = true;
        }
        if (info.CpcModel < 4)
            profile.Device = info.CpcModel switch
            {
                0 => lang == 1 ? Core.Native.CPC_MODEL_464_FR : lang == 2 ? Core.Native.CPC_MODEL_464_SP : Core.Native.CPC_MODEL_464_UK,
                1 => lang == 1 ? Core.Native.CPC_MODEL_664_FR : Core.Native.CPC_MODEL_664_UK,
                _ => lang == 1 ? Core.Native.CPC_MODEL_6128_FR : lang == 2 ? Core.Native.CPC_MODEL_6128_SP : Core.Native.CPC_MODEL_6128_UK,
            };
        if (profile.Device != (_profile?.Device ?? -1))
        {
            profile.Name = MachineProfile.DeviceLabels[profile.Device];
            profile.FilePath = null;
        }
        profile.CRTCType = info.Version >= 3 ? info.CrtcType : profile.CRTCType;
        profile.Memory64k = info.RamSizeKB > 64;
        if (!await ConfirmSaveMedia())
            return false;
        // a CPC+ snapshot with its cartridge (SnapshotCartridge.cs): the machine starts with it; its file becomes that
        // of the profile when it is still there
        CartridgeImage snapshotCartridge = null;
        string snapshotCartridgeName = null;
        if (profile.IsPlus)
        {
            try
            {
                snapshotCartridge = SnapshotCartridge.Read(data, out snapshotCartridgeName, out _, out _);
            }
            catch (Exception)
            {
                snapshotCartridge = null;           // damaged: the cartridge of the profile
            }
            if (snapshotCartridgeName != null && (Cartridge.IsBuiltIn(snapshotCartridgeName) || MediaArchive.Exists(snapshotCartridgeName)))
            {
                profile.CartridgeFilename = snapshotCartridgeName;
                profile.FilePath = null;
                // changed when the snapshot was taken: compared with its file (the bytes that differ are shown)
                if (snapshotCartridge?.Modified == true)
                {
                    try
                    {
                        snapshotCartridge.CompareWith(Cartridge.IsBuiltIn(snapshotCartridgeName)
                            ? Cartridge.ReadBuiltIn(snapshotCartridgeName) : MediaArchive.Read(snapshotCartridgeName));
                    }
                    catch (Exception)
                    {
                        // unreadable: modified, the bytes not known
                    }
                }
            }
        }
        CpcSettings settings;
        try
        {
            settings = profile.CreateSettings(_settings.RomsDirectory, []);
            if (snapshotCartridge != null)
                SnapshotCartridge.Apply(settings, snapshotCartridge, snapshotCartridgeName ?? Path.GetFileNameWithoutExtension(path) + ".cpr");
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Snapshot"), ex.Message);
            return false;
        }
        _profile = profile;
        ForgetRomWritesAllowed();                 // the ROMs of the snapshot's machine: asked again
        UpdateRewindKeys();
        _settings.Profile = profile;
        ReleaseAllKeys();
        _diskPaths[0] = _diskPaths[1] = null;
        _tapePath = null;
        _lastSnapshotPath = path;
        beforeRestart?.Invoke();
        _runner.Restart(settings, NetResyncAfter(m =>
        {
            m.RunFrame();
            m.RunFrame();
            m.LoadSnapshot(data);
            after?.Invoke(m);
        }));
        UpdateStatus();
        return true;
    }

    async void OnLoadSnapshot(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.LoadSnapshot"), WithZip(SnapshotFiles));
        if (p != null)
            await LoadSnapshot(p);
    }

    async void OnSaveSnapshot(object s, RoutedEventArgs e)
    {
        string path = await PickSaveFile(Lang.T("Main.SaveSnapshot"), "snapshot.sna", SnapshotFiles);
        if (path == null)
            return;
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                File.WriteAllBytes(path, m.SaveSnapshot());
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
            ShowMessage(Lang.T("Main.Snapshot"), error);
    }

    async void OnOpenAndRun(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.OpenRun"), AllCpcFiles, DiskFiles, TapeFiles, SnapshotFiles);
        if (p != null)
            await OpenAndRun(p);
    }

    // ------------------------------------------------------------------ cartridges (CPC+)
    /// <summary>CPC+ machine of the same language as <paramref name="current"/> (a 6128 gives a 6128 Plus).</summary>
    static MachineProfile PlusProfileFor(MachineProfile current)
    {
        if (current != null && current.IsPlus)
            return current.Clone();
        int dev = current?.Device ?? Core.Native.CPC_MODEL_6128_UK;
        bool is464 = current?.Is464 == true;
        bool fr = dev is Core.Native.CPC_MODEL_464_FR or Core.Native.CPC_MODEL_664_FR or Core.Native.CPC_MODEL_6128_FR;
        bool sp = dev is Core.Native.CPC_MODEL_464_SP or Core.Native.CPC_MODEL_6128_SP;
        int plus = is464
            ? (fr ? Core.Native.PLUS_MODEL_464_FR : sp ? Core.Native.PLUS_MODEL_464_SP : Core.Native.PLUS_MODEL_464_UK)
            : (fr ? Core.Native.PLUS_MODEL_6128_FR : sp ? Core.Native.PLUS_MODEL_6128_SP : Core.Native.PLUS_MODEL_6128_UK);
        MachineProfile p = MachineProfile.BuiltIn.First(b => b.IsPlus).Clone();
        p.Device = plus;
        p.Name = MachineProfile.DeviceLabels[plus];
        p.FloppyDrive = p.Memory64k = !is464;
        if (Cartridge.IsBuiltIn(p.CartridgeFilename))
            p.CartridgeFilename = Cartridge.BuiltInFor(plus);
        return p;
    }

    /// <summary>Inserts a cartridge: the machine becomes a CPC+ if needed and restarts on the cartridge.</summary>
    async Task InsertCartridge(string path)
    {
        if (NetRefuses())
            return;
        path = await ResolveArchive(path, MediaKind.Cartridge);
        if (path == null)
            return;
        try
        {
            Cartridge.Read(await Task.Run(() => MediaArchive.Read(path)));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Cartridge"), ex.Message);
            return;
        }
        AddRecent(RecentList.Cartridges, path);
        MachineProfile p = PlusProfileFor(_profile);
        p.CartridgeFilename = path;
        p.FilePath = null;
        if (!p.Name.EndsWith("*"))
            p.Name += " *";
        await ApplyProfile(p);
    }

    async void OnInsertCartridge(object s, RoutedEventArgs e)
    {
        string p = await PickFile(Lang.T("Main.InsertCartridge"), WithZip(CartridgeFiles));
        if (p != null)
            await InsertCartridge(p);
    }

    /// <summary>A cartridge that is not a system one is in the CPC+ (Cartouche > Éjecter possible).</summary>
    bool HasGameCartridge => _profile?.IsPlus == true && !Cartridge.IsSystem(_runner.CartridgePath ?? _profile.CartridgeFilename);

    void OnCartridgeMenuOpened(object sender, RoutedEventArgs e) => EjectCartridgeItem.IsEnabled = HasGameCartridge;

    /// <summary>
    /// Cartouche > Éjecter: the cartridge inserted (by the menu, a drop or |CTR of the M4 Board) is taken out, the CPC+
    /// restarts on its system cartridge (that of its language).
    /// </summary>
    async void OnEjectCartridge(object sender, RoutedEventArgs e) => await EjectCartridge();

    async Task EjectCartridge()
    {
        if (!HasGameCartridge)
        {
            ShowMessage(Lang.T("Main.Cartridge"), Lang.T("Main.NoCartridgeToEject"));
            return;
        }
        if (NetRefuses())
            return;
        MachineProfile p = _profile.Clone();
        p.CartridgeFilename = Cartridge.BuiltInFor(p.Device);
        await ApplyProfile(p);
    }

    /// <summary>Cartouche > Cartouche système du CPC+: a built-in one (Tag "Default CPC+ FR"...) or CPC_PLUS.CPR.</summary>
    async void OnSystemCartridge(object s, RoutedEventArgs e)
    {
        string name = (s as MenuItem)?.Tag as string ?? Cartridge.BuiltInFor(_profile?.Device ?? 0);
        if (!Cartridge.IsBuiltIn(name) && Cartridge.Find(name, _settings.RomsDirectory) == null)
        {
            ShowMessage(Lang.T("Main.Cartridge"), Lang.F("Main.CannotFoundROMsFolder", name));
            return;
        }
        MachineProfile p = PlusProfileFor(_profile);
        p.CartridgeFilename = name;
        if (Cartridge.IsBuiltIn(name) && Cartridge.BuiltInFor(p.Device) != name)
        {
            // the system of another language: a CPC+ of that language (keyboard)
            bool is464 = p.Device <= Core.Native.PLUS_MODEL_464_SP;
            int lang = name == Cartridge.BuiltInFR ? 1 : name == Cartridge.BuiltInSP ? 2 : 0;
            p.Device = (is464 ? Core.Native.PLUS_MODEL_464_UK : Core.Native.PLUS_MODEL_6128_UK) + lang;
            p.Name = MachineProfile.DeviceLabels[p.Device];
            p.FilePath = null;
        }
        await ApplyProfile(p);
    }

    // ------------------------------------------------------------------ status
    // parts of the media text of the status bar (characters) and the full path of their file (tooltip)
    List<(int Start, int Length, string Path)> _mediaParts = [];
    readonly bool[] _diskModified = new bool[2];          // the "*" of the disks in the status bar
    volatile bool _diskModifiedQuery;

    void RefreshMediaStatus()
    {
        if (_flashMessage != null && DateTime.Now < _flashUntil)
        {
            SetMediaText(_flashMessage, []);
            return;
        }
        List<(string Text, string Path)> parts = [];
        if (_profile?.IsPlus == true)
        {
            string cart = _runner.CartridgePath;
            string label = cart == null ? "?" : Cartridge.BuiltInLabel(cart) ?? Path.GetFileNameWithoutExtension(MediaArchive.DisplayName(cart));
            parts.Add((Lang.T("Main.Cartridge2") + label + (_cartridgeModified ? " *" : ""), Cartridge.IsBuiltIn(cart) ? null : cart));
        }
        if (_diskPaths[0] != null)
            parts.Add(("A: " + MediaArchive.DisplayName(_diskPaths[0]) + (_diskModified[0] ? " *" : ""), _diskPaths[0]));
        if (_diskPaths[1] != null)
            parts.Add(("B: " + MediaArchive.DisplayName(_diskPaths[1]) + (_diskModified[1] ? " *" : ""), _diskPaths[1]));
        RefreshDiskModified();
        if (_tapePath == null)
        {
            SetMediaText(parts);
            return;
        }
        string tapeName = MediaArchive.DisplayName(_tapePath);
        string tapePath = _tapePath;
        _ = _runner.InvokeAsync(m => (m.IsTapePlaying, m.IsTapeMotorOn, m.TapePositionMs, m.TapeDurationMs, m.IsTapeRecording)).ContinueWith(t =>
        {
            if (t.IsFaulted)
                return;
            (bool playing, bool motor, uint pos, uint total, bool recording) = t.Result;
            string tape = recording
                ? Lang.F("Main.TapeREC", tapeName, (motor ? " ▶" : ""), pos / 60000, pos / 1000 % 60)
                : Lang.F("Main.Tape3", tapeName, (playing ? (motor ? "▶" : "▷") : "■"), pos / 60000, pos / 1000 % 60, total / 60000, total / 1000 % 60);
            Dispatcher.UIThread.Post(() => SetMediaText(new List<(string, string)>(parts) { (tape, tapePath) }));
        });
    }

    /// <summary>
    /// The disks modified by the CPC (a "*" after their name), read on the emulation thread: the status is shown again
    /// when it changed.
    /// </summary>
    void RefreshDiskModified()
    {
        if (_diskModifiedQuery)
            return;
        _diskModifiedQuery = true;
        _ = _runner.InvokeAsync(m => (m.IsDiskInserted(DiskDrive.A) && m.IsDiskModified(DiskDrive.A), m.IsDiskInserted(DiskDrive.B) && m.IsDiskModified(DiskDrive.B), m.CartridgeModified)).ContinueWith(t =>
        {
            _diskModifiedQuery = false;
            if (t.IsFaulted)
                return;
            (bool a, bool b, bool cart) = t.Result;
            Dispatcher.UIThread.Post(() =>
            {
                if (a == _diskModified[0] && b == _diskModified[1] && cart == _cartridgeModified)
                    return;
                _diskModified[0] = a;
                _diskModified[1] = b;
                _cartridgeModified = cart;
                RefreshMediaStatus();
            });
        });
    }

    void SetMediaText(List<(string Text, string Path)> parts)
    {
        List<(int, int, string)> map = [];
        System.Text.StringBuilder sb = new();
        foreach ((string text, string path) in parts)
        {
            if (sb.Length > 0)
                sb.Append("   ");
            map.Add((sb.Length, text.Length, path));
            sb.Append(text);
        }
        SetMediaText(sb.ToString(), map);
    }

    void SetMediaText(string text, List<(int, int, string)> map)
    {
        StatusMedia.Text = text;
        _mediaParts = map;
    }

    /// <summary>Full path of a file shown in the status bar ("archive.zip > file" for an archive).</summary>
    static string FullMediaPath(string path)
    {
        if (path == null)
            return null;
        int bar = path.IndexOf('|');
        return bar < 0 ? path : path[..bar] + " > " + path[(bar + 1)..];
    }

    /// <summary>The part of the status (disk, tape, cartridge) under the pointer, -1 if none.</summary>
    int MediaPartAt(Point p)
    {
        TextLayout layout = StatusMedia.TextLayout;
        if (layout == null)
            return -1;
        TextHitTestResult hit = layout.HitTestPoint(p);
        if (!hit.IsInside)
            return -1;
        int index = hit.TextPosition;
        return _mediaParts.FindIndex(part => index >= part.Start && index < part.Start + part.Length);
    }

    /// <summary>Drive of a part of the status ("A: ..." or "B: ..."), null for the tape or the cartridge.</summary>
    DiskDrive? MediaPartDrive(int part)
    {
        if (part < 0 || part >= _mediaParts.Count)
            return null;
        (int start, int length, _) = _mediaParts[part];
        string text = StatusMedia.Text ?? "";
        if (length < 3 || start + 3 > text.Length)
            return null;
        return text.Substring(start, 3) switch
        {
            "A: " => DiskDrive.A,
            "B: " => DiskDrive.B,
            _ => null,
        };
    }

    /// <summary>Right click on the name of a disk: ejected (as Disquettes > Lecteur A/B > Éjecter: saved if modified).</summary>
    async void OnStatusMediaPointerPressed(object sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(StatusMedia).Properties.IsRightButtonPressed)
            return;
        if (MediaPartDrive(MediaPartAt(e.GetPosition(StatusMedia))) is not DiskDrive drive)
            return;
        e.Handled = true;
        await EjectDisk(drive);
    }

    /// <summary>The pointer over the name of a disk, the tape or the cartridge: its full path as a tooltip.</summary>
    void OnStatusMediaPointerMoved(object sender, Avalonia.Input.PointerEventArgs e)
    {
        string tip = null;
        int part = MediaPartAt(e.GetPosition(StatusMedia));
        if (part >= 0)
        {
            tip = FullMediaPath(_mediaParts[part].Path);
            if (MediaPartDrive(part) is DiskDrive drive)
                tip += "\n" + (_diskModified[(int)drive] ? Lang.T("Main.DiskModifiedStar") + "\n" : "") + Lang.T("Main.RightClickEjects");
            else if (part == 0 && _profile?.IsPlus == true && _cartridgeModified)
                tip = (tip == null ? "" : tip + "\n") + Lang.T("Cartridge.ModifiedStar");
        }
        // the tooltip service shows it after the usual delay, and follows the part under the pointer
        if (!Equals(ToolTip.GetTip(StatusMedia), tip))
            ToolTip.SetTip(StatusMedia, tip);
    }

    /// <summary>Dialog with buttons; returns the index of the clicked button (-1 if closed).</summary>
    Task<int> Ask(string title, string text, params string[] buttons)
    {
        TaskCompletionSource<int> tcs = new();
        StackPanel panel = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Avalonia.Thickness(0, 16, 0, 0) };
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                MaxWidth = 560,
                Children = { new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, panel }
            }
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            Button b = new() { Content = buttons[i] };
            b.Click += (_, _) =>
            {
                tcs.TrySetResult(index);
                dlg.Close();
            };
            panel.Children.Add(b);
        }
        dlg.Closed += (_, _) => tcs.TrySetResult(-1);
        dlg.ShowDialog(this);
        return tcs.Task;
    }
}
