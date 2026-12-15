// Headless test of the desktop application: opens the main window without a screen,
// types a BASIC command with the simulated PC keyboard and saves a capture of the window.
using System;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using CapriceForever.Desktop;
using CapriceForever.Desktop.Views;

string output = args.Length > 0 ? args[0] : "window.png";
string text = args.Length > 1 ? args[1] : null;

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .SetupWithoutStarting();

var window = new MainWindow();
window.Show();

void Pump(int ms)
{
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < ms)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(5);
    }
}

Pump(3000); // boot
Console.WriteLine($"Avant : {window.Runner.Speed * 100:F0} %");
if (Environment.GetEnvironmentVariable("SWITCH_MODEL") is string sm)
{
    window.ChangeModel(System.Linq.Enumerable.First(CapriceForever.Core.Host.MachineProfile.BuiltIn, m => m.Name == sm));
    Pump(3000);
    Console.WriteLine($"Après changement : {window.Runner.Speed * 100:F0} %");
}

if (Environment.GetEnvironmentVariable("SETTINGS_SHOT") is string shot)
{
    var dlg = new SettingsWindow(CapriceForever.Core.Host.MachineProfile.BuiltIn[4], null);
    dlg.Show();
    Pump(500);
    dlg.CaptureRenderedFrame()?.Save(shot);
    dlg.Close();
}

if (Environment.GetEnvironmentVariable("OPEN_FILE") is string of)
{
    var task = window.OpenAndRun(of);
    Pump(800);
    // archive with several files: capture of the choice dialog, then 2nd file + Enter
    if (!task.IsCompleted && window.OwnedWindows.Count > 0)
    {
        var dlg = window.OwnedWindows[0];
        dlg.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("CHOOSE_SHOT") ?? "choose.png");
        if (Environment.GetEnvironmentVariable("CHOOSE_INDEX") is string ci)
        {
            var lb = System.Linq.Enumerable.First(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.ListBox>());
            lb.SelectedIndex = int.Parse(ci);
        }
        var ok = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.Button>().First(b => b.IsDefault);
        ok.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Pump(300);
    }
    while (!task.IsCompleted) Pump(50);
    Pump(int.Parse(Environment.GetEnvironmentVariable("WAIT_MS") ?? "5000"));
}

if (Environment.GetEnvironmentVariable("DEBUGGER") is string dbgShot)
{
    var dbg = window.OpenDebugger();
    if (Environment.GetEnvironmentVariable("DBG_HEIGHT") is string dh) dbg.Height = double.Parse(dh);
    Pump(800);
    dbg.Activate();
    Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().First().Focus();
    Pump(100);
    void K(Key k) { var t = dbg.RunCommand(k); while (!t.IsCompleted) Pump(20); Pump(300); }
    K(Key.F5);          // pause
    K(Key.F7); K(Key.F7); K(Key.F7);
    dbg.CaptureRenderedFrame()?.Save(dbgShot + "_pas.png");
    K(Key.F9);          // breakpoint on the current line
    K(Key.F5);          // continue: stops again on it
    Pump(3000);
    Console.WriteLine("Pause = " + window.Runner.Paused);
    dbg.CaptureRenderedFrame()?.Save(dbgShot + "_arret.png");
    K(Key.F9); K(Key.F5); Pump(500);
}

if (Environment.GetEnvironmentVariable("MF2") == "1")
{
    window.KeyPress(Key.F10, RawInputModifiers.None, PhysicalKey.F10, null); window.KeyRelease(Key.F10, RawInputModifiers.None, PhysicalKey.F10, null);
    Pump(3000);
}

if (Environment.GetEnvironmentVariable("QUICK") == "1")
{
    // F3 = quick save, F5 = reset, Shift+F3 = quick load
    window.KeyPress(Key.F3, RawInputModifiers.None, PhysicalKey.F3, null); window.KeyRelease(Key.F3, RawInputModifiers.None, PhysicalKey.F3, null);
    Pump(1500);
    window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null); window.KeyRelease(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
    Pump(3000);
    window.CaptureRenderedFrame()?.Save("after_reset.png");
    window.KeyPress(Key.F3, RawInputModifiers.Shift, PhysicalKey.F3, null); window.KeyRelease(Key.F3, RawInputModifiers.Shift, PhysicalKey.F3, null);
    Pump(1500);
}

if (text != null)
{
    int keyMs = int.Parse(Environment.GetEnvironmentVariable("KEY_MS") ?? "60");
    foreach (char c in text)
    {
        (PhysicalKey key, bool shift) = c switch
        {
            >= 'a' and <= 'z' => (PhysicalKey.A + (c - 'a'), false),
            >= '0' and <= '9' => (c == '0' ? PhysicalKey.Digit0 : PhysicalKey.Digit1 + (c - '1'), false),
            ' ' => (PhysicalKey.Space, false),
            '(' => (PhysicalKey.Digit8, true),
            ')' => (PhysicalKey.Digit9, true),
            ',' => (PhysicalKey.Comma, false),
            '\n' => (PhysicalKey.Enter, false),
            _ => (PhysicalKey.None, false),
        };
        if (key == PhysicalKey.None) continue;
        if (shift) window.KeyPress(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null);
        window.KeyPress(Key.None, RawInputModifiers.None, key, null);
        Pump(keyMs);
        window.KeyRelease(Key.None, RawInputModifiers.None, key, null);
        if (shift) window.KeyRelease(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null);
        Pump(keyMs);
    }
    Pump(int.Parse(Environment.GetEnvironmentVariable("AFTER_MS") ?? "1500"));
}

if (Environment.GetEnvironmentVariable("JOYTEST") == "1")
{
    window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null); Pump(100);
    window.KeyRelease(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null); Pump(100);
    window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
    window.KeyPress(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
    Pump(1500);
}

var frame = window.CaptureRenderedFrame();
frame?.Save(output);
Console.WriteLine($"Capture : {output}  ({window.Runner.Speed * 100:F0} % de la vitesse réelle, son {(window.Runner.AudioAvailable ? "disponible" : "indisponible")})");
window.Close();
