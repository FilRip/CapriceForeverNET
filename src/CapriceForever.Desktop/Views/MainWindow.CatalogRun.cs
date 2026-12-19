// Disquettes > Lecteur A / Lecteur B > Insérer, cataloguer et lancer (not in the original Caprice Forever):
// the disk is inserted, its files are listed (name, extension, size, as in Outils > Fichiers), and a double click
// on one types |A (or |B) then RUN"FILE on the CPC, without a reset.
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
using CapriceForever.Core.Localization;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    /// <summary>The dialog of the files, while it is open (tests).</summary>
    Window _catalogDialog;

    async Task InsertCatalogRun(DiskDrive drive, string path)
    {
        string inserted = await InsertDisk(drive, path, run: false);
        if (inserted == null) return;
        var cat = await _runner.InvokeAsync(m =>
        {
            var format = m.DetectAmsdosFormat(drive) ?? AmsdosFormat.Data;
            var fs = m.OpenFileSystem(drive, format, AmsdosFileSystem.DefaultDirectoryTrack(format));
            var files = fs?.Files.ToList() ?? new List<AmsdosFile>();
            // the program that "Insérer et lancer" would start (RUN"DISC): selected first
            string auto = m.DetectAutoStart(drive);
            return (files, auto);
        });
        string diskName = MediaArchive.DisplayName(inserted);
        if (cat.files.Count == 0)
        {
            ShowMessage(Lang.T("Main.CatalogRun"), Lang.F("Main.CatalogRunNoFile", diskName));
            return;
        }
        var file = await ChooseDiskFile(diskName, cat.files, AutoStartName(cat.auto));
        if (file == null) { Screen.Focus(); return; }
        // |A or |B (ùA / ùB on a French keyboard) to choose the drive, |USER if the disk uses other users than 0
        string typed = (drive == DiskDrive.A ? "|a\n" : "|b\n");
        if (cat.files.Any(f => f.User != 0)) typed += $"|user,{file.User}\n";
        typed += $"run\"{file.FullName}\n";
        _runner.Post(m => m.AutoType(typed));
        Screen.Focus();
    }

    /// <summary>The name in RUN"NAME of the auto-start command, or null.</summary>
    static string AutoStartName(string command)
    {
        if (string.IsNullOrEmpty(command)) return null;
        int q = command.IndexOf('"');
        if (q < 0) return null;
        return command[(q + 1)..].Trim().Trim('"').Trim();
    }

    /// <summary>Dialog listing the files of the disk: a double click (or Lancer) gives the one to start.</summary>
    Task<AmsdosFile> ChooseDiskFile(string diskName, List<AmsdosFile> files, string autoName)
    {
        var tcs = new TaskCompletionSource<AmsdosFile>();
        var mono = new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
        bool users = files.Any(f => f.User != 0);
        string Line(AmsdosFile f) =>
            (users ? $"{f.User,2}: " : "") + $"{f.Name,-8} {f.Extension,-3} {f.SizeKB,4} Ko" + (f.Hidden ? "  " + Lang.T("Main.CatalogRunHidden") : "");
        var list = new ListBox { ItemsSource = files.Select(Line).ToList(), FontFamily = mono, FontSize = 14, MinHeight = 160, MaxHeight = 420 };
        int first = 0;
        if (autoName != null)
        {
            int i = files.FindIndex(f => f.User == 0 && (string.Equals(f.FullName, autoName, StringComparison.OrdinalIgnoreCase)
                                                         || string.Equals(f.Name, autoName, StringComparison.OrdinalIgnoreCase)));
            if (i >= 0) first = i;
        }
        list.SelectedIndex = first;
        var head = new TextBlock
        {
            Text = (users ? "    " : "") + $"{Lang.T("Main.CatalogRunName"),-8} {Lang.T("Main.CatalogRunExt"),-3} {Lang.T("Main.CatalogRunSize"),7}",
            FontFamily = mono, FontSize = 14, Margin = new Thickness(12, 0, 0, 0), Opacity = 0.7,
        };
        var ok = new Button { Content = Lang.T("Main.CatalogRunRun"), IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        var dlg = new Window
        {
            Icon = Icon,
            Title = Lang.T("Main.CatalogRun") + " - " + diskName,
            Width = 460,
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
                    head,
                    list,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 4, 0, 0), Children = { ok, cancel } },
                },
            },
        };
        AmsdosFile result = null;
        void Accept()
        {
            if (list.SelectedIndex < 0) return;
            result = files[list.SelectedIndex];
            dlg.Close();
        }
        ok.Click += (_, _) => Accept();
        list.DoubleTapped += (_, _) => Accept();
        cancel.Click += (_, _) => dlg.Close();
        dlg.Closed += (_, _) => { _catalogDialog = null; tcs.TrySetResult(result); };
        dlg.Opened += (_, _) => { list.Focus(); list.ScrollIntoView(first); };
        _catalogDialog = dlg;
        dlg.ShowDialog(this);
        return tcs.Task;
    }

    public Task InsertCatalogRunForTest(int drive, string path) => InsertCatalogRun((DiskDrive)drive, path);
    public Window CatalogDialogForTest => _catalogDialog;
}
