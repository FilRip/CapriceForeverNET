// Headless test of the phone version (MOBILE) on the PC: the main view in a "phone" of 412 x 880 (then turned),
// the Back key, the Débogueur Z80 in a tab, the keyboard, two Back presses to quit.
// Usage: dotnet run -- <folder of the captures>
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using CapriceForever.Desktop;
using CapriceForever.Desktop.Mobile;
using CapriceForever.Desktop.Views;

string dir = args.Length > 0 ? args[0] : ".";
Directory.CreateDirectory(dir);

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .SetupWithoutStarting();

bool quit = false;
MobileWindow.ExitApplication = () => quit = true;

MainWindow view = new();
Avalonia.Controls.Window phone = new() { Width = 412, Height = 880, Content = view };
phone.Show();

void Pump(int ms)
{
    Stopwatch sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < ms)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Thread.Sleep(5);
    }
}

void Shot(string name)
{
    Pump(300);
    phone.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    Console.WriteLine($"{name} : {view.MobileStateForTest}");
}

Pump(3000);
if (Environment.GetEnvironmentVariable("MOBILE_KEYBOARD") is string kb)
    view.ShowVirtualKeyboard(kb == "1");
Shot("1_demarrage");

// a click (a finger) on a control of the view, at its centre
void Tap(Avalonia.Controls.Control c)
{
    Point? p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), phone);
    if (p is not Point pt)
    {
        Console.WriteLine("  (pas affiché)");
        return;
    }
    phone.MouseDown(pt, Avalonia.Input.MouseButton.Left);
    phone.MouseUp(pt, Avalonia.Input.MouseButton.Left);
    Pump(800);
}
// ▶ over the screen: shows the menu and the keyboard; ◀ of the keyboard: hides them
Control show = view.ShowChromeButtonForTest;
Console.WriteLine($"▶ : {(show.IsVisible ? $"{show.Bounds.Width:0}x{show.Bounds.Height:0}, opacité {show.Opacity:0.00}" : "caché")}");
Tap(show);
Shot("1b_fleche_droite");
Control hideKey = view.VirtualKeyboardForTest.HideKeyForTest;
Console.WriteLine($"◀ : {(hideKey != null && hideKey.IsEffectivelyVisible ? $"{hideKey.Bounds.Width:0}x{hideKey.Bounds.Height:0}" : "absent")}, ▶ {(show.IsVisible ? "visible" : "caché")}");
Tap(hideKey);
Console.WriteLine($"après ◀ : {view.MobileStateForTest}, ▶ {(show.IsVisible ? "visible" : "caché")}");

view.OnBackPressed();                     // the menu and the keyboard
Pump(1200);
Shot("2_back");

// the Back key as a key (Escape without the Escape key), with the focus on the screen of the CPC: hides, shows
phone.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
phone.KeyRelease(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
Pump(1200);
Console.WriteLine($"touche Retour : {view.MobileStateForTest}");
phone.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
phone.KeyRelease(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
Pump(1200);
Console.WriteLine($"touche Retour : {view.MobileStateForTest}");

view.OpenDebugger();                      // a window: in a tab
Pump(1000);
Shot("3_debogueur");

phone.Width = 880;
phone.Height = 412;    // landscape
Pump(800);
Shot("4_paysage_debogueur");

view.ShowAboutForTest();                  // a message over the debugger tab
Pump(800);
Shot("5_message");

view.CloseActiveWindowForTest();          // the message closed: back to the debugger
view.CloseActiveWindowForTest();          // the debugger closed: back to the keyboard
Pump(800);
Shot("6_paysage_clavier");

view.ToggleKeepAspectForTest();           // Affichage > Garder l'aspect ratio unchecked
Pump(500);
Shot("7_sans_aspect");
view.OnBackPressed();                     // hides the menu and the keyboard
Pump(1200);
Shot("8_sans_aspect_plein_ecran");
view.ToggleKeepAspectForTest();

phone.Width = 412;
phone.Height = 880;
Pump(500);
view.OnBackPressed();                     // shows
Pump(1200);
view.OnBackPressed();                     // hides
Pump(300);
view.OnBackPressed();                     // < 1 s: quits
Pump(1500);
Console.WriteLine(quit ? "Deux appuis sur Back : l'application se ferme" : "ERREUR : pas fermée");
