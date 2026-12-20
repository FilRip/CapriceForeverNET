// iOS: the application shows the main view of the application (Views/MainWindow.Mobile.cs) in full screen.
// The applications built with Xcode 27 must use the "scenes" of iOS (UIScene: without them, they stop at their
// start), which AvaloniaAppDelegate of Avalonia 11 does not do: it makes its window (with the view of the
// application) at the start, and SceneDelegate (declared in Info.plist) puts that window in the scene that iOS gives.
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.iOS;
using CapriceForever.Desktop.Views;
using Foundation;

namespace CapriceForever.Desktop;

[Register("AppDelegate")]
public partial class AppDelegate : AvaloniaAppDelegate<App>
{
    internal static MainWindow Main =>
        (Avalonia.Application.Current?.ApplicationLifetime as ISingleViewApplicationLifetime)?.MainView as MainWindow;

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}
