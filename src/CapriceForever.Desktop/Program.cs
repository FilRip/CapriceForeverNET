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
        LinuxX11.PrepareClipboard();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
