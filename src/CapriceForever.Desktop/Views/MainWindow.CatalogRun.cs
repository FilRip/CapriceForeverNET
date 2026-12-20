// Disquettes > Lecteur A / Lecteur B > Insérer, cataloguer et lancer (not in the original Caprice Forever):
// the disk is inserted, its files are listed (name, extension, size, as in Outils > Fichiers), and a double click
// on one types |A (or |B) then RUN"FILE on the CPC, without a reset. A disk started by |CPM: |CPM is typed.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    /// <summary>The dialog of the files, while it is open (tests).</summary>
    Window _catalogDialog;

    async Task InsertCatalogRun(DiskDrive drive, string path)
    {
        string inserted = await InsertDisk(drive, path, run: false);
        if (inserted == null)
            return;
        // the program that "Insérer et lancer" would start (RUN"DISC): selected first
        (AmsdosFormat, string) start = await _runner.InvokeAsync(m => (m.DetectAmsdosFormat(drive) ?? AmsdosFormat.Data, m.DetectAutoStart(drive)));
        // a disk started by |CPM (as Fichier > Ouvrir et lancer detects it): no file to choose, |CPM is typed.
        // |CPM always starts on drive A: from drive B, the user is told so.
        if (start.Item2?.Trim().StartsWith("|CPM", StringComparison.OrdinalIgnoreCase) == true)
        {
            if (drive == DiskDrive.A)
            {
                _runner.Post(m => m.AutoType("|cpm\n"));
                Flash(Lang.T("Main.CatalogRunCpm"));
            }
            else
                ShowMessage(Lang.T("Main.CatalogRun"), Lang.F("Main.CatalogRunCpmDriveB", MediaArchive.DisplayName(inserted)));
            Screen.Focus();
            return;
        }
        (AmsdosFile File, bool Users)? choice = await ChooseDiskFile(drive, MediaArchive.DisplayName(inserted), start.Item1, AutoStartName(start.Item2));
        if (choice == null)
        {
            Screen.Focus();
            return;
        }
        (AmsdosFile file, bool users) = choice.Value;
        // |A or |B (ùA / ùB on a French keyboard) to choose the drive, |USER if the disk uses other users than 0
        string typed = drive == DiskDrive.A ? "|a\n" : "|b\n";
        if (users)
            typed += $"|user,{file.User}\n";
        typed += $"run\"{file.FullName}\n";
        _runner.Post(m => m.AutoType(typed));
        Screen.Focus();
    }

    /// <summary>The files of the catalogue of a disk (format and track of the catalogue chosen); empty if unreadable.</summary>
    Task<List<AmsdosFile>> ReadCatalog(DiskDrive drive, AmsdosFormat format, int track) => _runner.InvokeAsync(m =>
    {
        if (!m.IsDiskInserted(drive))
            return [];
        return m.OpenFileSystem(drive, format, track)?.Files.ToList() ?? [];
    });

    /// <summary>The name in RUN"NAME of the auto-start command, or null.</summary>
    static string AutoStartName(string command)
    {
        if (string.IsNullOrEmpty(command))
            return null;
        int q = command.IndexOf('"');
        if (q < 0)
            return null;
        return command[(q + 1)..].Trim().Trim('"').Trim();
    }

    /// <summary>
    /// Dialog listing the files of the disk, with the format and the track of the catalogue (as in Outils > Fichiers):
    /// a double click (or Lancer) gives the one to start, and whether the disk uses other users than 0.
    /// </summary>
    async Task<(AmsdosFile File, bool Users)?> ChooseDiskFile(DiskDrive drive, string diskName, AmsdosFormat format, string autoName)
    {
        TaskCompletionSource<(AmsdosFile, bool)?> tcs = new();
        FontFamily mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
        ComboBox formatBox = new()
        {
            ItemsSource = new[] { "AMSDOS DATA (&C1-&C9)", "AMSDOS SYSTEM (&41-&49)" },
            SelectedIndex = format == AmsdosFormat.System ? 1 : 0,
            MinWidth = 220,
        };
        NumericUpDown trackBox = new()
        {
            Minimum = 0,
            Maximum = 79,
            Increment = 1,
            FormatString = "0",
            Width = 120,
            Value = AmsdosFileSystem.DefaultDirectoryTrack(format),
        };
        ListBox list = new() { FontFamily = mono, FontSize = 14, Height = 260 };
        TextBlock head = new() { FontFamily = mono, FontSize = 14, Margin = new Thickness(12, 0, 0, 0), Opacity = 0.7 };
        TextBlock empty = new() { Text = Lang.T("Main.CatalogRunEmpty"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), IsVisible = false, Opacity = 0.8 };
        Button ok = new() { Content = Lang.T("Main.CatalogRunRun"), IsDefault = true, MinWidth = 90 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        Window dlg = new()
        {
            Icon = Icon,
            Title = Lang.T("Main.CatalogRun") + " - " + diskName,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = Lang.T("Main.CatalogRunHint"), TextWrapping = TextWrapping.Wrap },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
                    {
                        new TextBlock { Text = Lang.T("TapeToDisk.Format"), VerticalAlignment = VerticalAlignment.Center, Width = 140 }, formatBox,
                    } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
                    {
                        new TextBlock { Text = Lang.T("Files.CatalogueTrack"), VerticalAlignment = VerticalAlignment.Center, Width = 140 }, trackBox,
                    } },
                    head,
                    new Panel { Children = { list, empty } },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 4, 0, 0), Children = { ok, cancel } },
                },
            },
        };

        List<AmsdosFile> files = [];
        bool users = false, filling = false, firstFill = true;
        async Task Fill()
        {
            AmsdosFormat f = formatBox.SelectedIndex == 1 ? AmsdosFormat.System : AmsdosFormat.Data;
            int t = (int)(trackBox.Value ?? 0);
            List<AmsdosFile> read = await ReadCatalog(drive, f, t);
            // the format or the track changed again meanwhile: that reading is not shown
            if (f != (formatBox.SelectedIndex == 1 ? AmsdosFormat.System : AmsdosFormat.Data) || t != (int)(trackBox.Value ?? 0))
                return;
            files = read;
            users = files.Any(x => x.User != 0);
            string Line(AmsdosFile x) =>
                (users ? $"{x.User,2}: " : "") + $"{x.Name,-8} {x.Extension,-3} {x.SizeKB,4} Ko" + (x.Hidden ? "  " + Lang.T("Main.CatalogRunHidden") : "");
            head.Text = (users ? "    " : "") + $"{Lang.T("Main.CatalogRunName"),-8} {Lang.T("Main.CatalogRunExt"),-3} {Lang.T("Main.CatalogRunSize"),7}";
            list.ItemsSource = files.Select(Line).ToList();
            int first = 0;
            if (firstFill && autoName != null)
            {
                int i = files.FindIndex(x => x.User == 0 && (string.Equals(x.FullName, autoName, StringComparison.OrdinalIgnoreCase)
                                                             || string.Equals(x.Name, autoName, StringComparison.OrdinalIgnoreCase)));
                if (i >= 0)
                    first = i;
            }
            firstFill = false;
            list.SelectedIndex = files.Count > 0 ? first : -1;
            if (files.Count > 0)
                list.ScrollIntoView(first);
            empty.IsVisible = files.Count == 0;
            head.IsVisible = files.Count > 0;
            ok.IsEnabled = files.Count > 0;
        }
        formatBox.SelectionChanged += async (_, _) =>
        {
            if (filling)
                return;
            // the track of the catalogue of this format (as in Outils > Fichiers)
            filling = true;
            trackBox.Value = AmsdosFileSystem.DefaultDirectoryTrack(formatBox.SelectedIndex == 1 ? AmsdosFormat.System : AmsdosFormat.Data);
            filling = false;
            await Fill();
        };
        trackBox.ValueChanged += async (_, _) =>
        {
            if (!filling && trackBox.Value != null)
                await Fill();
        };
        await Fill();

        (AmsdosFile, bool)? result = null;
        void Accept()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= files.Count)
                return;
            result = (files[list.SelectedIndex], users);
            dlg.Close();
        }
        ok.Click += (_, _) => Accept();
        list.DoubleTapped += (_, _) => Accept();
        cancel.Click += (_, _) => dlg.Close();
        dlg.Closed += (_, _) =>
        {
            _catalogDialog = null;
            tcs.TrySetResult(result);
        };
        dlg.Opened += (_, _) => list.Focus();
        _catalogDialog = dlg;
        _ = dlg.ShowDialog(this);
        return await tcs.Task;
    }

    public Task InsertCatalogRunForTest(int drive, string path) => InsertCatalogRun((DiskDrive)drive, path);
    public Window CatalogDialogForTest => _catalogDialog;
}
