using System;
using Avalonia;

namespace CapriceForever.Desktop;

internal static class Program
{
    /// <summary>Arguments of the command line (a file to load at the start).</summary>
    public static string[] Args { get; private set; } = Array.Empty<string>();

    [STAThread]
    public static void Main(string[] args)
    {
        Args = args ?? Array.Empty<string>();
        // the old files of the last update (Aide > Vérifier les mises à jour), no longer in use
        System.Threading.Tasks.Task.Run(() => Updater.DeleteOldFiles());
        LinuxX11.PrepareClipboard();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        // an update installed: the new program starts, once this one is closed (settings saved...)
        if (Updater.RestartPending)
            Updater.StartAgain();
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
