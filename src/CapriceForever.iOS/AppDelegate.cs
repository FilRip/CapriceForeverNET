// iOS: the application shows the main view of the application (Views/MainWindow.Mobile.cs) in full screen.
// The applications built with Xcode 27 must use the "scenes" of iOS (UIScene: without them, they stop at their
// start), which AvaloniaAppDelegate of Avalonia 11 does not do: it makes its window (with the view of the
// application) at the start, and SceneDelegate (declared in Info.plist) puts that window in the scene that iOS gives.
using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.iOS;
using CapriceForever.Desktop.Views;
using Foundation;
using UIKit;

namespace CapriceForever.Desktop;

/// <summary>Start of the application (Info.plist: the delegate is AppDelegate, the scene SceneDelegate).</summary>
public static class IosProgram
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

[Register("AppDelegate")]
public partial class AppDelegate : AvaloniaAppDelegate<App>
{
    internal static MainWindow Main =>
        (Avalonia.Application.Current?.ApplicationLifetime as ISingleViewApplicationLifetime)?.MainView as MainWindow;

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}

[Register("SceneDelegate")]
public class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    [Export("window")]
    public UIWindow Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene) return;
        // the window of AvaloniaAppDelegate, made at the start without scene
        Window = (UIApplication.SharedApplication.Delegate as AppDelegate)?.Window;
        if (Window == null) return;
        Window.WindowScene = windowScene;
        Window.Frame = windowScene.CoordinateSpace.Bounds;
        Window.MakeKeyAndVisible();
        // started by a file (Files app: a .dsk touched...)
        OpenFiles(connectionOptions?.UrlContexts);
    }

    /// <summary>A file given to the application while it runs.</summary>
    [Export("scene:openURLContexts:")]
    public void OpenUrlContexts(UIScene scene, NSSet<UIOpenUrlContext> urlContexts) => OpenFiles(urlContexts);

    // like onResume / onPause of Android: the CPC waits while the application is not in front (Home, call,
    // Control Center...), what it wrote is saved; the screen stays on while one plays
    [Export("sceneDidBecomeActive:")]
    public void DidBecomeActive(UIScene scene)
    {
        UIApplication.SharedApplication.IdleTimerDisabled = true;
        AppDelegate.Main?.OnAppResumed();
    }

    [Export("sceneWillResignActive:")]
    public void WillResignActive(UIScene scene)
    {
        AppDelegate.Main?.OnAppPaused();
    }

    /// <summary>
    /// The files given by iOS: those of other places are copied (they are open only for a moment, in their
    /// "security scope"), then loaded like the files of the command line.
    /// </summary>
    static void OpenFiles(NSSet<UIOpenUrlContext> contexts)
    {
        if (contexts == null || contexts.Count == 0) return;
        var paths = new List<string>();
        foreach (var context in contexts)
        {
            var url = context?.Url;
            if (url == null || !url.IsFileUrl || string.IsNullOrEmpty(url.Path)) continue;
            bool scoped = url.StartAccessingSecurityScopedResource();
            try
            {
                string path = url.Path;
                if (!InsideApplication(path))
                {
                    string folder = Path.Combine(Path.GetTempPath(), "Ouverts");
                    Directory.CreateDirectory(folder);
                    string copy = Path.Combine(folder, Path.GetFileName(path));
                    File.Copy(path, copy, true);
                    path = copy;
                }
                paths.Add(path);
            }
            catch (Exception)
            {
                // not readable: left out
            }
            finally
            {
                if (scoped) url.StopAccessingSecurityScopedResource();
            }
        }
        if (paths.Count > 0) AppDelegate.Main?.OpenFromSystem(paths);
    }

    /// <summary>In the container of the application ("/private/var/..." and "/var/..." are the same).</summary>
    static bool InsideApplication(string path)
    {
        static string WithoutPrivate(string p) => p.StartsWith("/private/", StringComparison.Ordinal) ? p[8..] : p;
        string home = WithoutPrivate(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).TrimEnd('/') + "/";
        return home.Length > 1 && WithoutPrivate(path).StartsWith(home, StringComparison.Ordinal);
    }
}
