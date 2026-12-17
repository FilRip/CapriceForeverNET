// Disquettes > Inverser les disquettes (A <-> B), and Disquettes > Création d'une disquette: where to save it, then its format (Data or System) with, in the same
// popup, "Insérer" and the drive (A or B) where the new disk goes at once.
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    async void OnNewDisk(object sender, RoutedEventArgs e) => await NewDisk();

    async void OnSwapDisks(object sender, RoutedEventArgs e) => await SwapDisks();

    /// <summary>Disquettes > Inverser les disquettes: A goes into B and B into A (an empty drive too).</summary>
    public async Task SwapDisks()
    {
        string error = await _runner.InvokeAsync(m =>
        {
            try { m.SwapDisks(); return null; }
            catch (Exception ex) { return ex.Message; }
        });
        if (error != null) { ShowMessage("Inverser les disquettes", error); return; }
        (_diskPaths[0], _diskPaths[1]) = (_diskPaths[1], _diskPaths[0]);
        (WriteProtectAItem.IsChecked, WriteProtectBItem.IsChecked) = (WriteProtectBItem.IsChecked, WriteProtectAItem.IsChecked);
        UpdateStatus();
        Screen.Focus();
    }

    /// <summary>
    /// Creates a formatted disk (asks for its file, then its format and the drive). Returns its path, or null.
    /// <paramref name="drive"/>: drive where it goes (null: not inserted), for the tests with a format given.
    /// </summary>
    public async Task<string> NewDisk(string path = null, BlankDiskFormat? format = null, DiskDrive? drive = null)
    {
        path ??= await PickSaveFile("Création d'une disquette : emplacement", "Nouvelle disquette.dsk", DiskFiles,
            _diskPaths[0] != null ? MediaArchive.Folder(_diskPaths[0]) : null);
        if (path == null) return null;
        if (format == null)
        {
            // the drive proposed: the first empty one, else A
            bool a = await _runner.InvokeAsync(m => m.IsDiskInserted(DiskDrive.A));
            bool b = await _runner.InvokeAsync(m => m.IsDiskInserted(DiskDrive.B));
            var choice = await AskNewDiskFormat(a && !b ? DiskDrive.B : DiskDrive.A);
            if (choice == null) return null;
            (format, drive) = choice.Value;
        }
        try { await File.WriteAllBytesAsync(path, BlankDisk.Create(format.Value)); }
        catch (Exception ex) { ShowMessage("Création d'une disquette", $"Impossible d'écrire le fichier :\n{ex.Message}"); return null; }
        // the disk in the drive is replaced (saved first if the CPC modified it: InsertDisk asks)
        if (drive is DiskDrive d) await InsertDisk(d, path, false);
        return path;
    }

    /// <summary>Popup of the format: DATA, SYSTEM or Annuler, with "Insérer" and the buttons Lecteur A / Lecteur B.</summary>
    Task<(BlankDiskFormat Format, DiskDrive? Drive)?> AskNewDiskFormat(DiskDrive proposed)
    {
        var tcs = new TaskCompletionSource<(BlankDiskFormat, DiskDrive?)?>();
        var insert = new CheckBox { Content = "Insérer", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        var driveA = new ToggleButton { Content = "Lecteur A", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsChecked = proposed == DiskDrive.A };
        var driveB = new ToggleButton { Content = "Lecteur B", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsChecked = proposed == DiskDrive.B };
        driveA.Click += (_, _) => { driveA.IsChecked = true; driveB.IsChecked = false; };
        driveB.Click += (_, _) => { driveB.IsChecked = true; driveA.IsChecked = false; };
        insert.IsCheckedChanged += (_, _) => driveA.IsEnabled = driveB.IsEnabled = insert.IsChecked == true;
        var data = new Button { Content = "DATA", MinWidth = 90 };
        var system = new Button { Content = "SYSTEM", MinWidth = 90 };
        var cancel = new Button { Content = "Annuler", MinWidth = 90, IsCancel = true };
        var dlg = new Window
        {
            Icon = Icon,
            Title = "Création d'une disquette : format",
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                MaxWidth = 560,
                Spacing = 14,
                Children =
                {
                    new TextBlock
                    {
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Text = "Format de la nouvelle disquette :\n\n" +
                               "DATA : 178 Ko pour les fichiers, secteurs &C1 à &C9 (le format courant des disquettes de données).\n\n" +
                               "SYSTEM : 169 Ko pour les fichiers, secteurs &41 à &49, les 2 premières pistes gardées pour CP/M " +
                               "(format « Vendor » des disquettes système et des jeux).\n\n" +
                               "Les deux : 40 pistes, 1 face, 9 secteurs de 512 octets.",
                    },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { insert, driveA, driveB } },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { data, system, cancel } },
                },
            },
        };
        DiskDrive? Drive() => insert.IsChecked == true ? (driveB.IsChecked == true ? DiskDrive.B : DiskDrive.A) : null;
        data.Click += (_, _) => { tcs.TrySetResult((BlankDiskFormat.Data, Drive())); dlg.Close(); };
        system.Click += (_, _) => { tcs.TrySetResult((BlankDiskFormat.System, Drive())); dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        dlg.Closed += (_, _) => tcs.TrySetResult(null);
        dlg.ShowDialog(this);
        return tcs.Task;
    }
}
