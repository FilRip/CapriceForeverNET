// Outils > Fichiers: the AMSDOS files of the disk in drive A or B.
// On the left: the drive, the format (DATA / SYSTEM) and the track of the catalogue, the files with their size,
// the free space, the AMSDOS header of the file selected, and the buttons Importer, Exporter, Copier, Supprimer.
// On the right: the map of the sectors (tracks in columns, sectors in lines), the sectors of the file selected in
// yellow. Refreshed twice a second: the writes of the CPC are seen at once.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class FilesWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
    static readonly IBrush Warning = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40));

    /// <summary>What the window shows, read on the emulation thread.</summary>
    sealed record View(bool Inserted, string DiskName, AmsdosFormat? Format, int DirectoryTrack, int Tracks, byte FirstId,
        List<(AmsdosFile File, AmsdosHeader Header)> Files, int FreeKB, int FreeEntries, SectorUse[] Map, int[] Owner,
        bool WriteProtected, string Signature, int SectorsPerTrack = 9, int Sides = 1, int DirEntries = 64);

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly ToggleButton _driveA = new() { Content = Lang.T("Disk.Drive"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center, IsChecked = true };
    readonly ToggleButton _driveB = new() { Content = Lang.T("Disk.DriveB"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
    readonly ComboBox _format = new() { ItemsSource = new[] { "AMSDOS DATA (&C1-&C9)", "AMSDOS SYSTEM (&41-&49)", "ROMDOS D10 / ParaDOS (&11-&1A)" }, SelectedIndex = 0, MinWidth = 210 };
    readonly NumericUpDown _dirTrack = new() { Minimum = 0, Maximum = 159, Value = 0, Increment = 1, FormatString = "0", Width = 110 };
    readonly ListBox _list = new() { FontFamily = Mono, FontSize = 13, MinHeight = 200 };
    readonly TextBlock _free = new() { FontFamily = Mono, Margin = new Thickness(0, 6, 0, 0) };
    readonly TextBlock _info = new() { FontFamily = Mono, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MinHeight = 64 };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    readonly CheckBox _keepHeader = new() { Content = Lang.T("Files.ExportWithAMSDOSHeader"), IsChecked = true };
    readonly SectorMapView _map = new();
    readonly DispatcherTimer _timer;

    DiskDrive _drive = DiskDrive.A;
    AmsdosFormat? _chosenFormat;         // null: detected
    int? _chosenTrack;                   // null: that of the format
    View _view;
    bool _busy, _filling;
    string _selectedKey;

    public FilesWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = "Fichiers";
        Icon = main.Icon;
        Width = 1400;
        Height = 620;
        MinWidth = 760;
        MinHeight = 460;

        _driveA.Click += (_, _) => SelectDrive(DiskDrive.A);
        _driveB.Click += (_, _) => SelectDrive(DiskDrive.B);
        _format.SelectionChanged += (_, _) =>
        {
            if (_filling)
                return;
            _chosenFormat = (AmsdosFormat)Math.Max(0, _format.SelectedIndex);
            _chosenTrack = null;                   // the track of the catalogue of this format
            _ = RefreshAsync(force: true);
        };
        _dirTrack.ValueChanged += (_, _) =>
        {
            if (_filling || _dirTrack.Value is not decimal v)
                return;
            _chosenTrack = (int)v;
            _ = RefreshAsync(force: true);
        };
        _list.SelectionChanged += (_, _) =>
        {
            if (!_filling)
                ShowSelection();
        };
        _list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 3)) },
        });
        _map.FileClicked += i =>
        {
            if (_view != null && i < _view.Files.Count)
                _list.SelectedIndex = i;
        };
        // a sector clicked: the window Disquette (opened if needed) shows it
        _map.SectorClicked += async (track, side, id) =>
        {
            DiskDrive drive = _drive;
            await _main.OpenDiskViewer().GoToSector(drive, track, side, id);
        };

        Button import = new() { Content = Lang.T("Files.Import") };
        Button export = new() { Content = Lang.T("Files.Export") };
        Button copy = new() { Content = Lang.T("Files.Copy") };
        Button delete = new() { Content = Lang.T("Debugger.Delete") };
        import.Click += async (_, _) => await Import();
        ToolTip.SetTip(import, Lang.T("Files.DropToImport"));
        export.Click += async (_, _) => await Export();
        copy.Click += async (_, _) => await Copy();
        delete.Click += async (_, _) => await Delete();
        foreach (Button b in new[] { import, export, copy, delete })
        {
            b.MinWidth = 90;
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
        }

        DockPanel left = new() { Width = 420, Margin = new Thickness(0, 0, 16, 0) };
        StackPanel top = new()
        {
            Spacing = 8,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _driveA, _driveB } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
                {
                    new TextBlock { Text = Lang.T("TapeToDisk.Format"), VerticalAlignment = VerticalAlignment.Center, Width = 140 }, _format,
                } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
                {
                    new TextBlock { Text = Lang.T("Files.CatalogueTrack"), VerticalAlignment = VerticalAlignment.Center, Width = 140 }, _dirTrack,
                } },
                new TextBlock { Text = Lang.T("Files.Files"), Margin = new Thickness(0, 6, 0, 0) },
            },
        };
        StackPanel bottom = new()
        {
            Children =
            {
                _free, _info,
                new WrapPanel { Margin = new Thickness(0, 8, 0, 0), Children = { import, export, copy, delete } },
                _keepHeader, _status,
            },
        };
        foreach (Button b in new[] { import, export, copy, delete })
            b.Margin = new Thickness(0, 0, 8, 8);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        left.Children.Add(top);
        left.Children.Add(bottom);
        left.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), BorderThickness = new Thickness(1), Child = _list });

        WrapPanel legend = new() { Margin = new Thickness(0, 10, 0, 0) };
        foreach ((IBrush brush, string text) in SectorMapView.Legend)
            legend.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Margin = new Thickness(0, 0, 16, 4),
                Children = { new Border { Width = 14, Height = 14, Background = brush, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = text, FontSize = 12 } },
            });
        StackPanel right = new()
        {
            Children =
            {
                new ScrollViewer { Content = _map, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled },
                legend,
                new TextBlock
                {
                    Text = Lang.T("Files.TracksColumnsSectorsRowsOrderAMSDOS") + " " + Lang.T("Files.DropToImport"),
                    FontSize = 11, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
                },
            },
        };
        DockPanel root = new() { Margin = new Thickness(12) };
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left);
        root.Children.Add(right);
        Content = root;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, async (_, _) => await RefreshAsync());
        Opened += async (_, _) =>
        {
            await RefreshAsync(force: true);
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();

        // files dropped on the window: imported one after the other, as with Importer...
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        });
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            List<string> paths = [.. (e.DataTransfer.TryGetFiles() ?? []).OfType<IStorageFile>().Select(f => f.LocalPath()).Where(p => p != null)];
            foreach (string path in paths)
                if (!await ImportPath(path))
                    break;
        });
    }

    public void SelectDrive(DiskDrive drive)
    {
        _driveA.IsChecked = drive == DiskDrive.A;
        _driveB.IsChecked = drive == DiskDrive.B;
        if (drive == _drive)
            return;
        _drive = drive;
        _chosenFormat = null;
        _chosenTrack = null;
        _selectedKey = null;
        _ = RefreshAsync(force: true);
    }

    // ------------------------------------------------------------------ reading
    static View Read(CpcMachine m, DiskDrive drive, AmsdosFormat? format, int? track)
    {
        if (!m.IsDiskInserted(drive))
            return new View(false, null, null, 0, 0, 0, [], 0, 0, null, null, false, "vide");
        AmsdosFormat f = format ?? m.DetectAmsdosFormat(drive) ?? AmsdosFormat.Data;
        int t = track ?? AmsdosFileSystem.DefaultDirectoryTrack(f);
        AmsdosFileSystem fs = m.OpenFileSystem(drive, f, t);
        if (fs == null)
            return new View(true, m.GetDiskName(drive), f, t, 0, 0, [], 0, 0, null, null, m.IsDiskWriteProtected(drive),
                $"{m.GetDiskName(drive)}|{f}|{t}|illisible");
        List<(AmsdosFile x, AmsdosHeader)> files = fs.Files.Select(x => (x, fs.ReadHeader(x))).ToList();
        string sig = $"{m.GetDiskName(drive)}|{f}|{t}|{fs.FreeKB}|{m.IsDiskWriteProtected(drive)}|" +
                     string.Join(";", files.Select(x => $"{x.x.Key}/{x.x.Records}/{x.x.ReadOnly}/{x.x.Hidden}/{string.Join(",", x.x.Blocks)}"));
        return new View(true, m.GetDiskName(drive), f, t, fs.Tracks, fs.FirstSectorId, files, fs.FreeKB, fs.FreeEntries,
            fs.Map, fs.Owner, fs.WriteProtected, sig, fs.SectorsPerTrack, fs.Sides, fs.DirEntries);
    }

    public async Task RefreshAsync(bool force = false)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            DiskDrive drive = _drive;
            AmsdosFormat? format = _chosenFormat;
            int? track = _chosenTrack;
            View view = await _runner.InvokeAsync(m => Read(m, drive, format, track));
            if (view == null || drive != _drive)
                return;
            if (!force && _view != null && view.Signature == _view.Signature)
                return;
            Show(view);
        }
        catch (Exception)
        {
            // machine being replaced: next refresh
        }
        finally
        {
            _busy = false;
        }
    }

    void Show(View view)
    {
        _view = view;
        _filling = true;
        if (view.Format is AmsdosFormat f)
            _format.SelectedIndex = (int)f;
        _dirTrack.Value = view.DirectoryTrack;
        _list.ItemsSource = view.Files.Select(x =>
            $"{x.File.User:D2}: {x.File.FullName,-12} {x.File.SizeKB,3}K" + (x.File.ReadOnly ? "  L" : "") + (x.File.Hidden ? "  C" : "")).ToList();
        int index = _selectedKey == null ? -1 : view.Files.FindIndex(x => x.File.Key == _selectedKey);
        _list.SelectedIndex = index;
        _filling = false;
        _map.SetMap(view.Map, view.Owner, view.Tracks, view.FirstId, view.SectorsPerTrack, view.Sides);
        if (!view.Inserted)
        {
            _free.Text = Lang.F("Files.DriveEmptyNoDisk", _drive);
            _free.Foreground = Warning;
        }
        else if (view.Map == null)
        {
            _free.Text = Lang.T("Files.NoReadableAMSDOSCatalogueWithThis");
            _free.Foreground = Warning;
        }
        else
        {
            _free.Text = Lang.F("Files.FreeKFreeEntries", view.FreeKB, view.FreeEntries, view.DirEntries) + (view.WriteProtected ? Lang.T("Files.Protected") : "");
            _free.Foreground = Brushes.White;
        }
        ShowSelection();
    }

    void ShowSelection()
    {
        int i = _list.SelectedIndex;
        if (_view == null || i < 0 || i >= _view.Files.Count)
        {
            _selectedKey = null;
            _map.Selected = -1;
            _info.Text = "";
            return;
        }
        (AmsdosFile file, AmsdosHeader header) = _view.Files[i];
        _selectedKey = file.Key;
        _map.Selected = i;
        string attributes = (file.ReadOnly ? Lang.T("Files.ReadOnly") : "") + (file.Hidden ? Lang.T("Files.Hidden") : "");
        _info.Text = Lang.F("Files.UserBytesDiskBlocksN", file.FullName, file.User, file.Records * 128, file.Blocks.Count) +
            (header != null
                ? Lang.F("Files.AMSDOSHeaderLoadLengthExecution", header.TypeName, header.Load, header.Length, header.Length, header.Entry)
                : Lang.T("Files.WithoutAMSDOSHeaderASCIIFile")) +
            (attributes.Length > 0 ? "\n" + attributes.Trim() : "");
    }

    (AmsdosFile File, AmsdosHeader Header)? Current =>
        _view != null && _list.SelectedIndex >= 0 && _list.SelectedIndex < _view.Files.Count ? _view.Files[_list.SelectedIndex] : null;

    void Status(string text, bool error = false)
    {
        _status.Text = text;
        _status.Foreground = error ? Warning : Brushes.White;
    }

    // ------------------------------------------------------------------ actions
    async Task Export()
    {
        if (Current is not { } current)
        {
            Status(Lang.T("Files.ChooseFile"), true);
            return;
        }
        DiskDrive drive = _drive;
        AmsdosFormat? format = _view.Format;
        int track = _view.DirectoryTrack;
        bool keep = _keepHeader.IsChecked == true;
        string key = current.File.Key;
        byte[] data = await _runner.InvokeAsync(m =>
        {
            AmsdosFileSystem fs = m.OpenFileSystem(drive, format, track);
            AmsdosFile f = fs?.Files.FirstOrDefault(x => x.Key == key);
            return f == null ? null : fs.ReadFile(f, keep);
        });
        if (data == null)
        {
            Status(Lang.T("Files.FileNotFoundHasDiskChanged"), true);
            return;
        }
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.F("Files.Export2", current.File.FullName),
            SuggestedFileName = current.File.FullName,
            ShowOverwritePrompt = true,
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        try
        {
            await File.WriteAllBytesAsync(path, data);
            Status(Lang.F("Files.ExportedBytes", current.File.FullName, data.Length, path));
        }
        catch (Exception ex)
        {
            Status(ex.Message, true);
        }
    }

    async Task Delete()
    {
        if (Current is not { } current)
        {
            Status(Lang.T("Files.ChooseFile"), true);
            return;
        }
        string msg = Lang.F("Files.DeleteFromDiskDrive", current.File.FullName, _drive) + (current.File.ReadOnly ? Lang.T("Files.NNThisFileReadOnly") : "");
        if (await Ask(Lang.T("Files.DeleteFile"), msg, Lang.T("Debugger.Delete"), Lang.T("Main.Cancel")) != 0)
            return;
        DiskDrive drive = _drive;
        AmsdosFormat? format = _view.Format;
        int track = _view.DirectoryTrack;
        string key = current.File.Key;
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                AmsdosFileSystem fs = m.OpenFileSystem(drive, format, track);
                AmsdosFile f = fs?.Files.FirstOrDefault(x => x.Key == key);
                if (f == null)
                    return Lang.T("TapeToDisk.FileNotFound");
                fs.Delete(f);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            Status(error, true);
            return;
        }
        Status(Lang.F("Files.Deleted", current.File.FullName));
        _selectedKey = null;
        await RefreshAsync(force: true);
    }

    async Task Import()
    {
        if (_view == null || !_view.Inserted || _view.Map == null)
        {
            Status(Lang.T("Files.NoAMSDOSDiskThisDrive"), true);
            return;
        }
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Lang.T("Files.ImportFileDisk"), AllowMultiple = false });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path != null)
            await ImportPath(path);
    }

    /// <summary>
    /// Imports a file of the PC on the disk of the drive shown (Importer..., or a file dropped on the window), after
    /// asking its AMSDOS name. False when nothing was done (no disk, file not read, cancelled).
    /// </summary>
    async Task<bool> ImportPath(string path)
    {
        if (_view == null || !_view.Inserted || _view.Map == null)
        {
            Status(Lang.T("Files.NoAMSDOSDiskThisDrive"), true);
            return false;
        }
        byte[] data;
        try
        {
            data = await File.ReadAllBytesAsync(path);
        }
        catch (Exception ex)
        {
            Status(ex.Message, true);
            return false;
        }
        AmsdosHeader header = AmsdosHeader.Read(data);
        (string name, string ext) = SuggestName(Path.GetFileName(path));
        NameAnswer? answer = await AskName(Lang.T("Files.Import2") + Path.GetFileName(path), name, ext, 0, drive: null, header: header, newFile: true);
        if (answer == null)
            return false;
        NameAnswer a = answer.Value;
        byte[] content = data;
        if (header != null)
        {
            content = (byte[])data.Clone();
            AmsdosHeader.Rename(content, a.Name, a.Ext, a.User);
        }
        else if (a.AddHeader)
            content = [.. AmsdosHeader.CreateBinary(a.Name, a.Ext, data.Length, a.Load, a.Entry, a.User), .. data];
        await WriteFile(_drive, a.Name, a.Ext, a.User, content, Lang.F("Files.Imported", Path.GetFileName(path)));
        return true;
    }

    async Task Copy()
    {
        if (Current is not { } current)
        {
            Status(Lang.T("Files.ChooseFile"), true);
            return;
        }
        DiskDrive drive = _drive;
        AmsdosFormat? format = _view.Format;
        int track = _view.DirectoryTrack;
        string key = current.File.Key;
        byte[] data = await _runner.InvokeAsync(m =>
        {
            AmsdosFileSystem fs = m.OpenFileSystem(drive, format, track);
            AmsdosFile f = fs?.Files.FirstOrDefault(x => x.Key == key);
            return f == null ? null : fs.ReadFile(f, true);
        });
        if (data == null)
        {
            Status(Lang.T("Files.FileNotFoundHasDiskChanged"), true);
            return;
        }
        bool otherInserted = await _runner.InvokeAsync(m => m.IsDiskInserted(drive == DiskDrive.A ? DiskDrive.B : DiskDrive.A));
        DiskDrive target = otherInserted ? (drive == DiskDrive.A ? DiskDrive.B : DiskDrive.A) : drive;
        NameAnswer? answer = await AskName(Lang.F("Files.Copy2", current.File.FullName), current.File.Name, current.File.Extension, current.File.User, target, null, newFile: false);
        if (answer == null)
            return;
        NameAnswer a = answer.Value;
        if (a.Drive == drive && a.Name == current.File.Name && a.Ext == current.File.Extension && a.User == current.File.User)
        {
            Status(Lang.T("Files.SameDiskGiveAnotherNameCopy"), true);
            return;
        }
        AmsdosHeader header = AmsdosHeader.Read(data);
        if (header != null)
            AmsdosHeader.Rename(data, a.Name, a.Ext, a.User);
        await WriteFile(a.Drive ?? drive, a.Name, a.Ext, a.User, data, Lang.F("Files.Copied", current.File.FullName));
    }

    /// <summary>Writes a file on a drive (with its detected format), after asking before replacing one.</summary>
    async Task WriteFile(DiskDrive drive, string name, string ext, int user, byte[] content, string done)
    {
        (AmsdosFormat? format, int? track) = drive == _drive && _view?.Format != null ? (_view.Format, (int?)_view.DirectoryTrack) : ((AmsdosFormat?)null, (int?)null);
        bool exists = await _runner.InvokeAsync(m => m.OpenFileSystem(drive, format ?? m.DetectAmsdosFormat(drive), track)?.Find(user, name, ext) != null);
        string full = ext.Length > 0 ? $"{name}.{ext}" : name;
        if (exists && await Ask(Lang.T("Files.ExistingFile"), Lang.F("Files.AlreadyExistsDiskDriveReplace", full, drive), Lang.T("TapeToDisk.Replace"), Lang.T("Main.Cancel")) != 0)
            return;
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                AmsdosFileSystem fs = m.OpenFileSystem(drive, format ?? m.DetectAmsdosFormat(drive), track);
                if (fs == null)
                    return Lang.F("Files.NoReadableAMSDOSDiskDrive", drive);
                fs.Write(user, name, ext, content);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            Status(error, true);
            return;
        }
        Status(Lang.F("Files.DiskDriveBytes", done, full, drive, content.Length));
        if (drive == _drive)
        {
            _selectedKey = $"{user}:{full}";
            await RefreshAsync(force: true);
        }
    }

    /// <summary>An AMSDOS name from the name of a PC file: letters kept, 8 + 3 characters, in capitals.</summary>
    static (string Name, string Ext) SuggestName(string fileName)
    {
        static string Clean(string s, int max) => new(s.ToUpperInvariant().Where(c => c > ' ' && c <= '~' && "<>.,;:=?*[]\"|/\\".IndexOf(c) < 0).Take(max).ToArray());
        string ext = Path.GetExtension(fileName).TrimStart('.');
        string name = Path.GetFileNameWithoutExtension(fileName);
        name = Clean(name, 8);
        return (name.Length > 0 ? name : Lang.T("Files.FILE"), Clean(ext, 3));
    }

    // ------------------------------------------------------------------ popups
    record struct NameAnswer(string Name, string Ext, int User, DiskDrive? Drive, bool AddHeader, int Load, int Entry);

    /// <summary>
    /// Asks the AMSDOS name (8 + 3 characters) and the user; for a copy the drive of destination, for an import
    /// without header whether to add a binary header (load and entry addresses).
    /// </summary>
    Task<NameAnswer?> AskName(string title, string name, string ext, int user, DiskDrive? drive, AmsdosHeader header, bool newFile)
    {
        TaskCompletionSource<NameAnswer?> tcs = new();
        TextBox nameBox = new() { Text = name, MaxLength = 8, Width = 120, FontFamily = Mono };
        TextBox extBox = new() { Text = ext, MaxLength = 3, Width = 60, FontFamily = Mono };
        NumericUpDown userBox = new() { Minimum = 0, Maximum = 15, Value = user, Increment = 1, FormatString = "0", Width = 100 };
        CheckBox upper = new() { Content = Lang.T("Files.Capitals"), IsChecked = true };
        TextBlock error = new() { Foreground = Warning, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 };
        StackPanel panel = new() { Margin = new Thickness(20), Spacing = 10, MaxWidth = 520 };
        panel.Children.Add(new TextBlock { Text = Lang.T("Files.AMSDOSName8CharactersMostExtension3"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { nameBox, new TextBlock { Text = ".", VerticalAlignment = VerticalAlignment.Center }, extBox, upper },
        });
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { new TextBlock { Text = Lang.T("Files.User"), VerticalAlignment = VerticalAlignment.Center }, userBox },
        });
        ToggleButton toA = null, toB = null;
        if (drive != null)
        {
            toA = new ToggleButton { Content = Lang.T("Main.Drive"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsChecked = drive == DiskDrive.A };
            toB = new ToggleButton { Content = Lang.T("Main.DriveB"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsChecked = drive == DiskDrive.B };
            toA.Click += (_, _) =>
            {
                toA.IsChecked = true;
                toB.IsChecked = false;
            };
            toB.Click += (_, _) =>
            {
                toB.IsChecked = true;
                toA.IsChecked = false;
            };
            panel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new TextBlock { Text = Lang.T("Files.Copy3"), VerticalAlignment = VerticalAlignment.Center }, toA, toB },
            });
        }
        CheckBox addHeader = null;
        TextBox load = null, entry = null;
        if (newFile)
        {
            if (header != null)
                panel.Children.Add(new TextBlock
                {
                    Text = Lang.F("Files.FileAlreadyHasAMSDOSHeaderLoad", header.TypeName, header.Load, header.Entry),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Dim,
                });
            else
            {
                addHeader = new CheckBox { Content = Lang.T("Files.AddBinaryAMSDOSHeaderWithoutFileSeen"), IsChecked = true };
                load = new TextBox { Text = "4000", Width = 80, FontFamily = Mono, MaxLength = 4 };
                entry = new TextBox { Text = "4000", Width = 80, FontFamily = Mono, MaxLength = 4 };
                StackPanel addresses = new()
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = Lang.T("Files.Load"), VerticalAlignment = VerticalAlignment.Center }, load,
                        new TextBlock { Text = Lang.T("Files.Execution"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }, entry,
                    },
                };
                addHeader.IsCheckedChanged += (_, _) => addresses.IsEnabled = addHeader.IsChecked == true;
                panel.Children.Add(addHeader);
                panel.Children.Add(addresses);
            }
        }
        Button ok = new() { Content = "OK", IsDefault = true, MinWidth = 90 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        panel.Children.Add(error);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } });
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            Content = panel,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        ok.Click += (_, _) =>
        {
            string n = (nameBox.Text ?? "").Trim(), x = (extBox.Text ?? "").Trim();
            if (upper.IsChecked == true)
            {
                n = n.ToUpperInvariant();
                x = x.ToUpperInvariant();
            }
            string err = AmsdosFileSystem.CheckName(n, x);
            int l = 0, e = 0;
            if (err == null && addHeader?.IsChecked == true &&
                (!int.TryParse(load.Text, System.Globalization.NumberStyles.HexNumber, null, out l) || l > 0xFFFF ||
                 !int.TryParse(entry.Text, System.Globalization.NumberStyles.HexNumber, null, out e) || e > 0xFFFF))
                err = Lang.T("Files.AddressesHexadecimalFrom0000FFFF");
            if (err != null)
            {
                error.Text = err;
                return;
            }
            DiskDrive? d = drive == null ? null : toB.IsChecked == true ? DiskDrive.B : DiskDrive.A;
            tcs.TrySetResult(new NameAnswer(n, x, (int)(userBox.Value ?? 0), d, addHeader?.IsChecked == true, l, e));
            dlg.Close();
        };
        cancel.Click += (_, _) => dlg.Close();
        dlg.Closed += (_, _) => tcs.TrySetResult(null);
        dlg.Opened += (_, _) =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        };
        dlg.ShowDialog(this);
        return tcs.Task;
    }

    Task<int> Ask(string title, string text, params string[] buttons)
    {
        TaskCompletionSource<int> tcs = new();
        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(20), MaxWidth = 480, Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, row } },
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            Button b = new() { Content = buttons[i], MinWidth = 90 };
            b.Click += (_, _) =>
            {
                tcs.TrySetResult(index);
                dlg.Close();
            };
            row.Children.Add(b);
        }
        dlg.Closed += (_, _) => tcs.TrySetResult(-1);
        dlg.ShowDialog(this);
        return tcs.Task;
    }

    // ------------------------------------------------------------------ tests
    public string StatusText => _status.Text;
    public IReadOnlyList<string> FileLines => _list.ItemsSource as IReadOnlyList<string> ?? Array.Empty<string>();
    public void SelectFile(int index) => _list.SelectedIndex = index;
    public void SetDirectoryTrack(int track) => _dirTrack.Value = track;

    /// <summary>For the tests: a click on a sector of the map (column, line).</summary>
    public void ClickSectorForTest(int column, int row) => _map.ClickForTest(column, row);
}
