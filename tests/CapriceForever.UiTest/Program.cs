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

if (Environment.GetEnvironmentVariable("MEMVIEW") is string mvShot)
{
    // memory editor alone: double-click on a byte, hexadecimal input, then text input
    var mv = new MemoryView(new Avalonia.Media.FontFamily("DejaVu Sans Mono"), 13);
    var writes = new System.Collections.Generic.List<string>();
    mv.WriteByte += (a, v) => writes.Add($"{a:X4}={v:X2}");
    var bytes = new byte[256]; for (int i = 0; i < 256; i++) bytes[i] = (byte)i;
    mv.SetContent(0x4000, bytes);
    mv.Highlight = 0x4012;
    var w = new Avalonia.Controls.Window { Width = 700, Height = 330, Content = mv };
    w.Show();
    Dispatcher.UIThread.RunJobs();
    double cw = mv.DesiredSize.Width / (6 + 48 + 2 + 17), lh = mv.DesiredSize.Height / 16.0;
    void DoubleClick(Avalonia.Point p) { w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left); w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs(); }
    DoubleClick(new Avalonia.Point((6 + 3 * 3 + 0.5) * cw, 1.5 * lh));        // byte 3 of line 1 -> &4013
    w.KeyTextInput("A5C");
    Dispatcher.UIThread.RunJobs();
    w.CaptureRenderedFrame()?.Save(mvShot + "_hex.png");
    w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    DoubleClick(new Avalonia.Point((6 + 48 + 2 + 5 + 0.5) * cw, 2.5 * lh));   // text, byte 5 of line 2 -> &4025
    w.KeyTextInput("Hi!");
    Dispatcher.UIThread.RunJobs();
    w.CaptureRenderedFrame()?.Save(mvShot + "_txt.png");
    Console.WriteLine("Écritures : " + string.Join(" ", writes));
    return;
}

var window = new MainWindow();
window.Show();

void Pump(int ms)
{
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < ms)
    {
        Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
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

if (Environment.GetEnvironmentVariable("DASMNAV") is string navShot)
{
    var dbg = window.OpenDebugger();
    Pump(800);
    void K(Key k) { var t = dbg.RunCommand(k); while (!t.IsCompleted) Pump(20); Pump(300); }
    void D(Key k) { var t = dbg.DasmKeyForTest(k); while (!t.IsCompleted) Pump(20); Pump(100); }
    void S(string what) { var st = dbg.DasmStateForTest; Console.WriteLine($"{what,-22} sel={st.Selected,2} haut=&{st.FirstAddress:X4} ligne=&{st.SelectedAddress:X4}  focus : {dbg.FocusedForTest}"); }
    K(Key.F5);
    dbg.Activate();
    var lbx = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().First();
    (lbx.ContainerFromIndex(lbx.SelectedIndex) as Avalonia.Controls.Control)?.Focus();
    Pump(100);
    S("pause");
    for (int i = 0; i < 40; i++) D(Key.Down);
    S("40 x bas");
    for (int i = 0; i < 60; i++) D(Key.Up);
    S("60 x haut");
    D(Key.PageDown); S("PageDown");
    D(Key.PageDown); S("PageDown");
    D(Key.PageUp); S("PageUp");
    for (int i = 0; i < 3; i++)
    {
        K(Key.F6);
        Console.WriteLine("F6 : " + Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.TextBlock>()
            .First(t => t.Text?.Contains("VBL") == true && !t.Text.Contains("(F6)")).Text);
    }
    dbg.CaptureRenderedFrame()?.Save(navShot);
    window.CaptureRenderedFrame()?.Save(navShot.Replace(".png", "_ecran.png"));
}

if (Environment.GetEnvironmentVariable("ASM") is string asmShot)
{
    // inline assembler: paused machine, instructions written at &4000
    var dbg = window.OpenDebugger();
    dbg.Width = double.Parse(Environment.GetEnvironmentVariable("DBG_WIDTH") ?? "1180");
    Pump(800);
    void K(Key k) { var t = dbg.RunCommand(k); while (!t.IsCompleted) Pump(20); Pump(300); }
    K(Key.F5);
    string A(ushort at, string src) { var t = dbg.AssembleForTest(at, src); while (!t.IsCompleted) Pump(20); Pump(200); return t.Result; }
    Console.WriteLine(A(0x4000, "ld a,&12"));
    Console.WriteLine(A(0x4002, "ld (ix+5),#ff"));
    Console.WriteLine(A(0x4006, "jr $-6"));
    Console.WriteLine(A(0x4008, "call &bb5a"));
    Console.WriteLine(A(0x400B, "mov a,b"));
    Console.WriteLine(A(0x400B, "jr &4200"));
    Console.WriteLine(A(0x400B, "db \"CPC\",0"));
    var bytes = window.Runner.InvokeAsync(m => Enumerable.Range(0, 16).Select(i => m.PeekZ80((ushort)(0x4000 + i))).ToArray());
    while (!bytes.IsCompleted) Pump(20);
    Console.WriteLine("Mémoire &4000 : " + string.Join(" ", bytes.Result.Select(b => b.ToString("X2"))));
    // leave the input open on the next line for the screenshot
    var t2 = dbg.AssembleForTest(0x4000, "nop"); while (!t2.IsCompleted) Pump(20);
    if (t2.IsFaulted) Console.WriteLine(t2.Exception);
    Console.WriteLine("nop : " + t2.Result);
    var b2 = window.Runner.InvokeAsync(m => m.PeekZ80(0x4000)); while (!b2.IsCompleted) Pump(20);
    Console.WriteLine($"&4000 = {b2.Result:X2}");
    var lb = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().First();
    Console.WriteLine("Liste : " + string.Join(" | ", ((System.Collections.Generic.IEnumerable<string>)lb.ItemsSource).Take(3)) + " sel=" + lb.SelectedIndex);
    Pump(500);
    Console.WriteLine("Liste : " + string.Join(" | ", ((System.Collections.Generic.IEnumerable<string>)lb.ItemsSource).Take(3)) + " sel=" + lb.SelectedIndex);
    Pump(400);
    dbg.CaptureRenderedFrame()?.Save(asmShot);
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
