// Base of the main window (MainWindow.axaml): a Window on the PC, the view of the phones on Android and iOS
// (Mobile/MobileWindow.cs), where the main window is the whole application.
using System;
using Avalonia.Controls;

namespace CapriceForever.Desktop.Views;

#if MOBILE
public class AppWindow : Mobile.MobileWindow
{
    protected override Type StyleKeyOverride => typeof(UserControl);
}
#else
public class AppWindow : Window
{
    // same look as a Window (the theme has no style for the derived classes)
    protected override Type StyleKeyOverride => typeof(Window);
}
#endif
