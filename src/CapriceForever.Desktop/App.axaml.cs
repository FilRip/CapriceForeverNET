using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using CapriceForever.Desktop.Views;

namespace CapriceForever.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // the language of the interface, before the first window (languages/*.ini, File > Language)
        var settings = AppSettings.Load();
        Core.Localization.Lang.Load(settings.Language);
        // the colours of the interface (Themes/*.ini, Fichier > Préférences)
        AppTheme.FromSettings(settings).Apply();
#if MOBILE
        // Android and iOS: one view, the main window (Mobile/MobileWindow.cs)
        if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            var view = new MainWindow();
            singleView.MainView = view;
            // iOS: a file given to the application (Files app: "Share" > Caprice Forever, a .dsk touched...)
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
                activatable.Activated += (_, e) =>
                {
                    if (e is FileActivatedEventArgs files)
                        view.OpenFromSystem(files.Files.Select(f => f.LocalPath()).Where(f => f != null).ToList());
                };
        }
#else
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // closing the main window quits, even with the debugger or chip windows still open
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            var window = new MainWindow();
            desktop.MainWindow = window;
            // macOS: the files opened from the Finder (double-click, dropped on the icon of the Dock) come by an
            // event, not by the command line
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
                activatable.Activated += (_, e) =>
                {
                    if (e is FileActivatedEventArgs files)
                        window.OpenFromSystem(files.Files.Select(f => f.LocalPath()).Where(f => f != null).ToList());
                };
        }
#endif
        base.OnFrameworkInitializationCompleted();
    }
}
