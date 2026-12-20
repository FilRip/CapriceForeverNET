using UIKit;

namespace CapriceForever.Desktop;

/// <summary>Start of the application (Info.plist: the delegate is AppDelegate, the scene SceneDelegate).</summary>
public static class IosProgram
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}
