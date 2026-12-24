// Android: the activity shows the main view of the application (Views/MainWindow.Mobile.cs) in full screen.
using System;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Avalonia.Controls.ApplicationLifetimes;
using CapriceForever.Desktop.Mobile;
using CapriceForever.Desktop.Views;

namespace CapriceForever.Desktop;

[Activity(Label = "Caprice Forever", Theme = "@style/CapriceTheme", Icon = "@mipmap/appicon", MainLauncher = true,
    LaunchMode = LaunchMode.SingleTask, ScreenOrientation = ScreenOrientation.FullUser,
    // turning the phone, a keyboard plugged...: the activity stays (the emulation goes on)
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout |
                           ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Keyboard |
                           ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Density)]
public class MainActivity : AvaloniaMainActivity<App>
{
    static MainWindow Main =>
        (Avalonia.Application.Current?.ApplicationLifetime as ISingleViewApplicationLifetime)?.MainView as MainWindow;

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();

    protected override void OnCreate(Bundle savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // the screen stays on while one plays
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        HideSystemBars();

        // the documents chosen are written from their start, their old content replaced ("wt")
        PickedFiles.OpenWrite = file =>
            ContentResolver.OpenOutputStream(Android.Net.Uri.Parse(file.Path.OriginalString), "wt");

        // Fichier > Quitter, two presses on Back: the application ends (the process too: a next start begins
        // a new emulation)
        MobileWindow.ExitApplication = () =>
        {
            PickedFiles.Flush();
            FinishAndRemoveTask();
            new Handler(Looper.MainLooper!).PostDelayed(() => Process.KillProcess(Process.MyPid()), 300);
        };

        // the Back key: the menu and the keyboard (MainWindow.OnBackPressed), not the end of the activity
        BackRequested += (_, e) =>
        {
            e.Handled = true;
            Main?.OnBackPressed();
        };
    }

    protected override void OnPause()
    {
        Main?.OnAppPaused();
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        HideSystemBars();
        Main?.OnAppResumed();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
            HideSystemBars();
    }

    /// <summary>Full screen: no status bar nor navigation bar (they come back for a moment with a swipe).</summary>
    void HideSystemBars()
    {
        Android.Views.Window window = Window;
        if (window == null)
            return;
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            window.Attributes.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // Android 15 and later: the application draws under the bars by itself (edge-to-edge, the call is obsolete)
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
                window.SetDecorFitsSystemWindows(false);
            IWindowInsetsController controller = window.InsetsController;
            if (controller == null)
                return;
            controller.Hide(WindowInsets.Type.SystemBars());
            controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
        }
        else
        {
#pragma warning disable CA1422 // the way of Android 7 to 10
            window.DecorView.SystemUiFlags = SystemUiFlags.ImmersiveSticky | SystemUiFlags.Fullscreen |
                SystemUiFlags.HideNavigation | SystemUiFlags.LayoutStable | SystemUiFlags.LayoutHideNavigation |
                SystemUiFlags.LayoutFullscreen;
#pragma warning restore CA1422
        }
    }
}
