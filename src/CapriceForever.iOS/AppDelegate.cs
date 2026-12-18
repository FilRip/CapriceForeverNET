// iOS: the application shows the main view of the application (Views/MainWindow.Mobile.cs) in full screen.
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.iOS;
using CapriceForever.Desktop.Views;
using Foundation;
using UIKit;

namespace CapriceForever.Desktop;

/// <summary>Start of the application (Info.plist: the delegate is AppDelegate).</summary>
public static class IosProgram
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

[Register("AppDelegate")]
public partial class AppDelegate : AvaloniaAppDelegate<App>
{
    static MainWindow Main =>
        (Avalonia.Application.Current?.ApplicationLifetime as ISingleViewApplicationLifetime)?.MainView as MainWindow;

    public AppDelegate()
    {
        // like onPause / onResume of Android: the CPC waits while the application is not in front (Home, call,
        // Control Center...), what it wrote is saved
        NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.WillResignActiveNotification, _ => Main?.OnAppPaused());
        NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidBecomeActiveNotification, _ =>
        {
            // the screen stays on while one plays
            UIApplication.SharedApplication.IdleTimerDisabled = true;
            Main?.OnAppResumed();
        });
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}
