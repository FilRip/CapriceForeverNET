// Disquettes > Inverser les disquettes (A <-> B), and Disquettes > Création d'une disquette: where to save it, then its format (Data, System or ROMDOS D10) with, in the same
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
        if (NetRefuses())
            return;
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                m.SwapDisks();
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(Lang.T("Main.SwapDisks"), error);
            return;
        }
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
        path ??= await PickSaveFile(Lang.T("Main.CreateDiskLocation"), Lang.T("Main.NewDiskDsk"), DiskFiles,
            _diskPaths[0] != null ? MediaArchive.Folder(_diskPaths[0]) : null);
        if (path == null)
            return null;
        if (format == null)
        {
            // the drive proposed: the first empty one, else A
            bool a = await _runner.InvokeAsync(m => m.IsDiskInserted(DiskDrive.A));
            bool b = await _runner.InvokeAsync(m => m.IsDiskInserted(DiskDrive.B));
            (BlankDiskFormat Format, DiskDrive? Drive)? choice = await AskNewDiskFormat(a && !b ? DiskDrive.B : DiskDrive.A);
            if (choice == null)
                return null;
            (format, drive) = choice.Value;
        }
        try
        {
            await File.WriteAllBytesAsync(path, BlankDisk.Create(format.Value));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CreateDisk"), Lang.F("Main.CannotWriteFileN", ex.Message));
            return null;
        }
        // the disk in the drive is replaced (saved first if the CPC modified it: InsertDisk asks)
        if (drive is DiskDrive d)
            await InsertDisk(d, path, false);
        return path;
    }

    /// <summary>Popup of the format: DATA, SYSTEM, ROMDOS D10 or Annuler, with "Insérer" and the buttons Lecteur A / Lecteur B.</summary>
    Task<(BlankDiskFormat Format, DiskDrive? Drive)?> AskNewDiskFormat(DiskDrive proposed)
    {
        TaskCompletionSource<(BlankDiskFormat, DiskDrive?)?> tcs = new();
        CheckBox insert = new() { Content = Lang.T("Main.Insert"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        ToggleButton driveA = new() { Content = Lang.T("Main.Drive"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsChecked = proposed == DiskDrive.A };
        ToggleButton driveB = new() { Content = Lang.T("Main.DriveB"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsChecked = proposed == DiskDrive.B };
        driveA.Click += (_, _) =>
        {
            driveA.IsChecked = true;
            driveB.IsChecked = false;
        };
        driveB.Click += (_, _) =>
        {
            driveB.IsChecked = true;
            driveA.IsChecked = false;
        };
        insert.IsCheckedChanged += (_, _) => driveA.IsEnabled = driveB.IsEnabled = insert.IsChecked == true;
        Button data = new() { Content = "DATA", MinWidth = 90 };
        Button system = new() { Content = "SYSTEM", MinWidth = 90 };
        Button romdos = new() { Content = "ROMDOS D10", MinWidth = 90 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), MinWidth = 90, IsCancel = true };
        Window dlg = new()
        {
            Icon = Icon,
            Title = Lang.T("Main.CreateDiskFormat"),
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
                        Text = Lang.T("Main.FormatNewDiskNN") +
                               Lang.T("Main.DATA178KBFilesSectorsC1C9UsualFormat") +
                               Lang.T("Main.SYSTEM169KBFilesSectors4149First2") +
                               Lang.T("Main.VendorFormatSystemDisksGamesNN") +
                               Lang.T("Main.Both40Tracks1Side9Sectors512Bytes") +
                               Lang.T("Main.RomdosD10796KBFiles"),
                    },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { insert, driveA, driveB } },
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { data, system, romdos, cancel } },
                },
            },
        };
        DiskDrive? Drive() => insert.IsChecked == true ? (driveB.IsChecked == true ? DiskDrive.B : DiskDrive.A) : null;
        data.Click += (_, _) =>
        {
            tcs.TrySetResult((BlankDiskFormat.Data, Drive()));
            dlg.Close();
        };
        system.Click += (_, _) =>
        {
            tcs.TrySetResult((BlankDiskFormat.System, Drive()));
            dlg.Close();
        };
        romdos.Click += (_, _) =>
        {
            tcs.TrySetResult((BlankDiskFormat.RomdosD10, Drive()));
            dlg.Close();
        };
        cancel.Click += (_, _) => dlg.Close();
        dlg.Closed += (_, _) => tcs.TrySetResult(null);
        dlg.ShowDialog(this);
        return tcs.Task;
    }
}
