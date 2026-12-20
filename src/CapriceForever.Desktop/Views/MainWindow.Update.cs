// Aide > Vérifier les mises à jour (Updater.cs): the last version of GitHub, downloaded and installed if the user
// wants it, then the emulator closes and starts again. Windows and Linux only (the item is hidden elsewhere).
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    void InitUpdates()
    {
#if MOBILE
        bool supported = false;
#else
        bool supported = Updater.Supported;
#endif
        CheckUpdatesItem.IsVisible = supported;
        CheckUpdatesSeparator.IsVisible = supported;
    }

    /// <summary>Quitting cancelled (a modified disk: Cancel) after an update: it will be there at the next start.</summary>
    void UpdateCloseCancelled()
    {
#if !MOBILE
        if (!Updater.RestartPending)
            return;
        Updater.RestartPending = false;
        ShowMessage(Lang.T("Update.Title"), Lang.T("Update.InstalledNotRestarted"));
#endif
    }

    public void CheckUpdatesForTest() =>
        Console.WriteLine($"Menu Aide : « {CheckUpdatesItem.Header} » visible {CheckUpdatesItem.IsVisible}");

    async void OnCheckUpdates(object sender, RoutedEventArgs e) => await CheckUpdates();

    public async Task CheckUpdates()
    {
#if !MOBILE
        string title = Lang.T("Update.Title");
        // the search, in a small window that can be cancelled
        using CancellationTokenSource cts = new();
        Window wait = ProgressDialog(title, Lang.T("Update.Searching"), cts, out _, out _);
        _ = wait.ShowDialog(this);
        Updater.Release release;
        try
        {
            release = await Updater.FindLatestAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            wait.Close();
            return;
        }
        catch (Exception ex)
        {
            wait.Close();
            ShowMessage(title, Lang.F("Update.SearchFailed", ex.Message));
            return;
        }
        wait.Close();

        Version current = Updater.CurrentVersion;
        string Short(Version v) => v.Revision > 0 ? v.ToString(4) : v.Build > 0 ? v.ToString(3) : v.ToString(2);
        if (release.Version <= current)
        {
            ShowMessage(title, Lang.F("Update.UpToDate", Short(current)));
            return;
        }
        if (release.AssetUrl == null)
        {
            ShowMessage(title, Lang.F("Update.NoPackage", Short(release.Version), $"{Updater.SystemKey}-{Updater.ArchitectureKey}", release.PageUrl));
            return;
        }
        int answer = await Ask(title, Lang.F("Update.Available", Short(release.Version), Short(current), release.AssetName),
            Lang.T("Update.Install"), Lang.T("Update.SeePage"), Lang.T("Main.Cancel"));
        if (answer == 1)
        {
            try
            {
                await Launcher.LaunchUriAsync(new Uri(release.PageUrl));
            }
            catch (Exception)
            {
            }
            return;
        }
        if (answer != 0)
            return;
        await InstallUpdate(release);
#else
        await Task.CompletedTask;
#endif
    }

#if !MOBILE
    async Task InstallUpdate(Updater.Release release)
    {
        string title = Lang.T("Update.Title");
        using CancellationTokenSource cts = new();
        Window dlg = ProgressDialog(title, Lang.F("Update.Downloading", release.AssetName), cts, out ProgressBar bar, out TextBlock text);
        _ = dlg.ShowDialog(this);
        string archive = null;
        try
        {
            Progress<(long Done, long Total)> progress = new(p =>
            {
                if (p.Total > 0)
                {
                    bar.IsIndeterminate = false;
                    bar.Value = 100.0 * p.Done / p.Total;
                }
                text.Text = Lang.F("Update.Downloaded", p.Done / (1024 * 1024.0), p.Total / (1024 * 1024.0));
            });
            archive = await Updater.DownloadAsync(release, progress, cts.Token);
            bar.IsIndeterminate = true;
            text.Text = Lang.T("Update.Installing");
            string exeName = Path.GetFileName(Environment.ProcessPath ?? "CapriceForever");
            // "dotnet CapriceForever.dll" (development): the dll is looked for
            if (Path.GetFileNameWithoutExtension(exeName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                exeName = Path.GetFileName(typeof(MainWindow).Assembly.Location);
            string appFolder = AppContext.BaseDirectory;
            await Task.Run(() =>
            {
                string newFolder = Updater.Extract(archive, exeName);
                Updater.Install(newFolder, appFolder);
            }, cts.Token);
        }
        catch (OperationCanceledException)
        {
            dlg.Close();
            Updater.DeleteDownload(archive);
            return;
        }
        catch (UnauthorizedAccessException)
        {
            dlg.Close();
            Updater.DeleteDownload(archive);
            ShowMessage(title, Lang.F("Update.NoRights", AppContext.BaseDirectory, release.PageUrl));
            return;
        }
        catch (Exception ex)
        {
            dlg.Close();
            Updater.DeleteDownload(archive);
            ShowMessage(title, Lang.F("Update.Failed", ex.Message, release.PageUrl));
            return;
        }
        Updater.DeleteDownload(archive);
        dlg.Close();
        // the emulator closes as by Fichier > Quitter (the disks modified, the settings...), then starts again
        Updater.RestartPending = true;
        Flash(Lang.T("Update.Restarting"));
        await Task.Delay(300);
        Close();
    }

    /// <summary>A small window with a text, a progress bar and Cancel (closed by the caller).</summary>
    Window ProgressDialog(string title, string message, CancellationTokenSource cts, out ProgressBar bar, out TextBlock detail)
    {
        ProgressBar pb = new() { IsIndeterminate = true, Minimum = 0, Maximum = 100, Height = 6, Width = 380 };
        TextBlock det = new() { FontSize = 12, Opacity = 0.8 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 90 };
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 10,
                Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 }, pb, det, cancel },
            },
        };
        cancel.Click += (_, _) =>
        {
            cts.Cancel();
            dlg.Close();
        };
        dlg.Closing += (_, _) => cts.Cancel();
        bar = pb;
        detail = det;
        return dlg;
    }
#endif
}
