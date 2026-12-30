// Headless test of the desktop application: opens the main window without a screen,
// types a BASIC command with the simulated PC keyboard and saves a capture of the window.
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using CapriceForever.Desktop;
using CapriceForever.Desktop.Views;
using Avalonia.Controls;
using Avalonia.VisualTree;
using System.Threading.Tasks;
using CapriceForever.Desktop.Emulation;
using System.Reflection;
using Avalonia.Controls.Presenters;
using CapriceForever.Core.Host;
using System.Collections.Generic;
using System.IO.Compression;
using CapriceForever.Core.Disk;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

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
    MemoryView mv = new(new Avalonia.Media.FontFamily("DejaVu Sans Mono"), 13);
    List<string> writes = [];
    mv.WriteByte += (a, v) => writes.Add($"{a:X4}={v:X2}");
    byte[] bytes = new byte[256];
    for (int i = 0; i < 256; i++)
        bytes[i] = (byte)i;
    mv.SetContent(0x4000, bytes);
    mv.Highlight = 0x4012;
    Window w = new() { Width = 700, Height = 330, Content = mv };
    w.Show();
    Dispatcher.UIThread.RunJobs();
    double cw = mv.DesiredSize.Width / (6 + 48 + 2 + 17), lh = mv.DesiredSize.Height / 16.0;
    void DoubleClick(Avalonia.Point p)
    {
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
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

// command line of the emulator (CMDLINE_ARG): given to Program.Args before the window is made
if ((Environment.GetEnvironmentVariable("CMDLINE_ARG") is string cmdArg ? new[] { cmdArg }
     : Environment.GetEnvironmentVariable("CMDLINE_ARGS")?.Split('|')) is string[] cmdArgs)
    typeof(MainWindow).Assembly.GetType("CapriceForever.Desktop.Program").GetProperty("Args")
        .GetSetMethod(true).Invoke(null, new object[] { cmdArgs });
MainWindow window = new();
window.Show();

void Pump(int ms)
{
    Stopwatch sw = Stopwatch.StartNew();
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
    SettingsWindow dlg = new(CapriceForever.Core.Host.MachineProfile.BuiltIn[int.Parse(Environment.GetEnvironmentVariable("SETTINGS_INDEX") ?? "4")], null);
    dlg.Show();
    Pump(500);
    dlg.CaptureRenderedFrame()?.Save(shot);
    // the peripherals (Multiface 2, Le Hacker...)
    CheckBox hackerBox = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.CheckBox>()
        .FirstOrDefault(b => (b.Content as string)?.StartsWith("Le Hacker") == true);
    if (hackerBox != null)
    {
        Avalonia.Controls.ControlExtensions.BringIntoView(hackerBox);
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_peripheriques.png"));
    }
    // the M4 Board (its SD card folder under it)
    CheckBox m4Box = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.CheckBox>()
        .FirstOrDefault(b => (b.Content as string)?.StartsWith("M4 ") == true || (b.Content as string)?.StartsWith("Carte M4") == true);
    if (m4Box != null)
    {
        string Upper() => string.Join(" | ", Enumerable.Range(0, 16).Select(i => $"{i}:{dlg.UpperRomForTest(i)}"));
        Console.WriteLine("ROMs avant : " + Upper());
        m4Box.IsChecked = true;
        dlg.SiliconDiscForTest.IsChecked = true;
        Console.WriteLine("M4 et Silicon Disc cochés : " + Upper());
        m4Box.IsChecked = false;
        dlg.SiliconDiscForTest.IsChecked = false;
        Console.WriteLine("Décochés : " + Upper());
        // the USIfAC II: its built-in ROM in 5, taken out when unchecked
        dlg.UsifacForTest.IsChecked = true;
        Console.WriteLine("USIfAC II cochée : " + Upper());
        Avalonia.Controls.ControlExtensions.BringIntoView((dlg.UsifacForTest.Parent as Avalonia.Visual)?.GetVisualChildren().OfType<Control>().SkipWhile(c => c != dlg.UsifacForTest).Skip(1).FirstOrDefault() ?? dlg.UsifacForTest);
        Pump(400);
        dlg.UsifacModuleForTest.SelectedIndex = 2;
        Pump(300);
        Avalonia.Controls.ControlExtensions.BringIntoView(dlg.UsifacModuleForTest, new Avalonia.Rect(0, 0, 10, 400));
        Pump(300);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_usifac.png"));
        dlg.UsifacForTest.IsChecked = false;
        Console.WriteLine("USIfAC II décochée : " + Upper());
        m4Box.IsChecked = true;
        // the list of the network cards, under the folder of the SD card
        ComboBox m4Net = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<ComboBox>()
            .FirstOrDefault(c => c.ItemsSource is System.Collections.Generic.List<string> l && l.Count > 0 && (l[0].StartsWith("The one") || l[0].StartsWith("Celle")));
        Console.WriteLine("Cartes réseau M4 : " + (m4Net == null ? "?" : string.Join(" | ", (System.Collections.Generic.List<string>)m4Net.ItemsSource)));
        Avalonia.Controls.ControlExtensions.BringIntoView((Control)m4Net ?? m4Box);
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_m4.png"));
        // the Net4CPC: its network card under the check box
        dlg.Net4CpcForTest.IsChecked = true;
        Avalonia.Controls.ControlExtensions.BringIntoView(dlg.Net4CpcForTest, new Avalonia.Rect(0, 0, 10, 200));
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_net4cpc.png"));
        // the Cyboard: checking it unchecks the Net4CPC (the same ports); its card and its network card under it
        dlg.CyboardForTest.IsChecked = true;
        Pump(100);
        Console.WriteLine($"Cyboard cochée : Net4CPC {dlg.Net4CpcForTest.IsChecked}");
        Avalonia.Controls.ControlExtensions.BringIntoView(dlg.CyboardForTest, new Avalonia.Rect(0, 0, 10, 260));
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_cyboard.png"));
        dlg.Net4CpcForTest.IsChecked = true;
        Pump(100);
        Console.WriteLine($"Net4CPC recochée : Cyboard {dlg.CyboardForTest.IsChecked}");
        // the Symbiface II: checking it unchecks the Cyboard (the same IDE ports); folder, size, ROMs, switches under it
        dlg.CyboardForTest.IsChecked = true;
        dlg.Symbiface2ForTest.IsChecked = true;
        Pump(100);
        Console.WriteLine($"Symbiface II cochée : Cyboard {dlg.CyboardForTest.IsChecked}");
        Avalonia.Controls.ControlExtensions.BringIntoView(dlg.Symbiface2ForTest, new Avalonia.Rect(0, 0, 10, 520));
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_symbiface2.png"));
        dlg.Symbiface2ForTest.IsChecked = false;
        // the RSF3: checking it unchecks the Symbiface II (the same ports)
        dlg.Symbiface2ForTest.IsChecked = true;
        dlg.Rsf3ForTest.IsChecked = true;
        Pump(100);
        Console.WriteLine($"RSF3 cochée : Symbiface II {dlg.Symbiface2ForTest.IsChecked}");
        Avalonia.Controls.ControlExtensions.BringIntoView(dlg.Rsf3ForTest, new Avalonia.Rect(0, 0, 10, 420));
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_rsf3.png"));
        dlg.Rsf3ForTest.IsChecked = false;
    }
    // the row of the cartridge (CPC+), its list of built-in cartridges open
    Button builtIn = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.Button>().FirstOrDefault(b => (b.Content as string)?.StartsWith("Intégrée") == true);
    if (builtIn != null)
    {
        Avalonia.Controls.ControlExtensions.BringIntoView(builtIn);
        Pump(300);
        builtIn.Flyout?.ShowAt(builtIn);
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_cartouche.png"));
        builtIn.Flyout?.Hide();
    }
    // the speech synthesizers: only one checked at a time
    List<CheckBox> cbs = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.CheckBox>().ToList();
    CheckBox dk = cbs.FirstOrDefault(b => (b.Content as string)?.StartsWith("Speech dk") == true);
    CheckBox ssa = cbs.FirstOrDefault(b => (b.Content as string)?.StartsWith("Speech Amstrad") == true);
    if (dk != null && ssa != null)
    {
        dk.IsChecked = true;
        Pump(50);
        Console.WriteLine($"Speech : dk coché -> dk {dk.IsChecked} ssa {ssa.IsChecked}");
        ssa.IsChecked = true;
        Pump(50);
        Console.WriteLine($"Speech : ssa coché -> dk {dk.IsChecked} ssa {ssa.IsChecked}");
        string RomList() => string.Join(", ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.TextBox>()
            .Select(t => t.Text).Where(t => t != null && (t.StartsWith("Default") || t == "Empty")).Take(18));
        dk.IsChecked = true;
        Pump(50);
        Console.WriteLine($"Speech : dk recoché -> ROMs {RomList()}");
        dk.IsChecked = false;
        Pump(50);
        Console.WriteLine($"Speech : dk décoché -> ROMs {RomList()}");
        dk.IsChecked = true;
        Pump(50);
        TextBox dkBox = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.TextBox>().First(t => t.Text == CapriceForever.Core.Host.MachineProfile.DefaultDkSpeech);
        Avalonia.Controls.ControlExtensions.BringIntoView(dkBox);
        Pump(300);
        Button romBtn = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.Button>().Where(b => (b.Content as string)?.StartsWith("Intégrée") == true).Skip(1).First();
        romBtn.Flyout?.ShowAt(romBtn);
        Pump(400);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_roms.png"));
        romBtn.Flyout?.Hide();
        Avalonia.Controls.ControlExtensions.BringIntoView(ssa);
        Pump(300);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_speech.png"));
    }
    // the storage cards (X-Mem, X-Mass, Albireo)
    CheckBox xmem = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.CheckBox>().FirstOrDefault(b => (b.Content as string)?.StartsWith("X-Mem") == true);
    if (xmem != null)
    {
        xmem.IsChecked = true;
        Pump(200);
        CheckBox albi = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.CheckBox>().First(b => (b.Content as string)?.StartsWith("Albireo") == true);
        Avalonia.Controls.ControlExtensions.BringIntoView(albi);
        Pump(300);
        Avalonia.Controls.ControlExtensions.BringIntoView(xmem);
        Pump(300);
        dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_stockage.png"));
    }
    // bottom of the list: the upper ROMs up to 31
    ScrollViewer sv = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.ScrollViewer>().First();
    sv.ScrollToEnd();
    Pump(400);
    Console.WriteLine("Lignes ROM haute : " + Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.TextBlock>().Count(t => t.Text?.StartsWith("ROM haute") == true));
    dlg.CaptureRenderedFrame()?.Save(shot.Replace(".png", "_fin.png"));
    dlg.Close();
}

if (Environment.GetEnvironmentVariable("OPEN_FILE") is string of)
{
    Task task = window.OpenAndRun(of);
    Pump(800);
    // archive with several files: capture of the choice dialog, then 2nd file + Enter
    if (!task.IsCompleted && window.OwnedWindows.Count > 0)
    {
        Window dlg = window.OwnedWindows[0];
        dlg.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("CHOOSE_SHOT") ?? "choose.png");
        if (Environment.GetEnvironmentVariable("CHOOSE_INDEX") is string ci)
        {
            ListBox lb = System.Linq.Enumerable.First(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.ListBox>());
            lb.SelectedIndex = int.Parse(ci);
        }
        Button ok = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.Button>().First(b => b.IsDefault);
        ok.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Pump(300);
    }
    while (!task.IsCompleted)
        Pump(50);
    Pump(int.Parse(Environment.GetEnvironmentVariable("WAIT_MS") ?? "5000"));
}

if (Environment.GetEnvironmentVariable("DEBUGGER") is string dbgShot)
{
    DebuggerWindow dbg = window.OpenDebugger();
    if (Environment.GetEnvironmentVariable("DBG_HEIGHT") is string dh)
        dbg.Height = double.Parse(dh);
    Pump(800);
    dbg.Activate();
    Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().First().Focus();
    Pump(100);
    void K(Key k)
    {
        Task t = dbg.RunCommand(k);
        while (!t.IsCompleted)
            Pump(20);
        Pump(300);
    }
    K(Key.F5);          // pause
    K(Key.F7);
    K(Key.F7);
    K(Key.F7);
    dbg.CaptureRenderedFrame()?.Save(dbgShot + "_pas.png");
    K(Key.F9);          // breakpoint on the current line
    K(Key.F5);          // continue: stops again on it
    Pump(3000);
    Console.WriteLine("Pause = " + window.Runner.Paused);
    dbg.CaptureRenderedFrame()?.Save(dbgShot + "_arret.png");
    K(Key.F9);
    K(Key.F5);
    Pump(500);
}

// Débogueur Z80 opened while the CPC runs (DBGRUN): the button Pause has its text
if (Environment.GetEnvironmentVariable("DBGRUN") is string runShot)
{
    DebuggerWindow dbg = window.OpenDebugger();
    Pump(2000);
    Button run = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Button>().First();
    Console.WriteLine($"Bouton : « {run.Content} » ; {dbg.StatusForTest}");
    dbg.CaptureRenderedFrame()?.Save(runShot + ".png");
}

// Breakpoints that decide (DBGBP): on a port (OUT &F6: the PPI, the keyboard read at each frame), from a pass
// (interrupt entry &0038, 10th pass), with a condition never true, an unreadable condition
if (Environment.GetEnvironmentVariable("DBGBP") is string bpShot)
{
    DebuggerWindow dbg = window.OpenDebugger();
    dbg.Height = 900;
    Pump(2000);
    void Wait(Task t)
    {
        while (!t.IsCompleted)
            Pump(20);
        Pump(200);
    }
    T WaitFor<T>(Task<T> t)
    {
        Wait(t);
        return t.Result;
    }
    Wait(dbg.RunCommand(Key.F5));
    Console.WriteLine("Condition illisible : " + WaitFor(dbg.AddBreakpointForTest(0, "&0038", "A = = 3", "")));
    WaitFor(dbg.AddBreakpointForTest(3, "&F6", "", ""));
    Console.WriteLine("Liste : " + string.Join(" | ", dbg.BreakpointsForTest));
    Console.WriteLine("Arrêt : " + WaitFor(dbg.RunUntilBreakpointForTest(3000)));
    Console.WriteLine("Liste : " + string.Join(" | ", dbg.BreakpointsForTest));
    dbg.CaptureRenderedFrame()?.Save(bpShot + "_port.png");
    // the beam of the video shown over the image (paused in the middle of a frame), in white then black
    Console.WriteLine("Balayage : " + WaitFor(dbg.BeamForTest(true, true)) + " ; " + dbg.BeamShownForTest);
    window.CaptureRenderedFrame()?.Save(bpShot + "_beam_white.png");
    WaitFor(dbg.BeamForTest(true, false));
    window.CaptureRenderedFrame()?.Save(bpShot + "_beam_black.png");
    Console.WriteLine("Balayage décoché : « " + WaitFor(dbg.BeamForTest(false, false)) + " » ; " + (dbg.BeamShownForTest?.ToString() ?? "aucun"));
    // after a pause at the end of a frame: above the image, then on the image after 1200 instructions
    Wait(dbg.ClearBreakpointsForTest());
    Wait(dbg.RunCommand(Key.F5));
    Pump(500);
    Wait(dbg.RunCommand(Key.F5));
    Console.WriteLine("Balayage après la pause : " + WaitFor(dbg.BeamForTest(true, true)));
    Wait(window.Runner.InvokeAsync(m =>
    {
        for (int i = 0; i < 1200; i++)
            m.StepInstruction();
        return 0;
    }));
    Console.WriteLine("Balayage 1200 instructions plus loin : " + WaitFor(dbg.BeamForTest(true, true)));
    window.CaptureRenderedFrame()?.Save(bpShot + "_beam_steps.png");
    WaitFor(dbg.BeamForTest(false, false));
    // "<<" and ">>": 1200 instructions after the start of the frame, "<<" goes back to it, then to the frame
    // before; ">>" comes forward again, up to the last state kept; disabled while the CPC runs
    ushort Pc() => WaitFor(window.Runner.InvokeAsync(m => m.GetZ80State().PC));
    Console.WriteLine($"Rembobinage, boutons en pause : {WaitFor(dbg.RewindButtonsForTest())} ; PC &{Pc():X4}");
    for (int i = 0; i < 3; i++)
        Console.WriteLine($"<< : {WaitFor(dbg.RewindStepForTest(-1))} ; PC &{Pc():X4} ; {dbg.StatusForTest} ; historique {WaitFor(window.Runner.InvokeAsync(m => m.GetHistory().Count))}");
    for (int i = 0; i < 3; i++)
        Console.WriteLine($">> : {WaitFor(dbg.RewindStepForTest(1))} ; PC &{Pc():X4} ; {dbg.StatusForTest}");
    // the keys: Ctrl+F7 back, Ctrl+F8 forward
    Wait(dbg.RunCommand(Key.F7, KeyModifiers.Control));
    Console.WriteLine($"Ctrl+F7 : PC &{Pc():X4} ; {dbg.StatusForTest}");
    Wait(dbg.RunCommand(Key.F8, KeyModifiers.Control));
    Console.WriteLine($"Ctrl+F8 : PC &{Pc():X4} ; {dbg.StatusForTest}");
    window.CaptureRenderedFrame()?.Save(bpShot + "_rewind_forward_end.png");
    Wait(dbg.RunCommand(Key.F5));
    Pump(300);
    Console.WriteLine($"Boutons en marche : {WaitFor(dbg.RewindButtonsForTest())}");
    Wait(dbg.RunCommand(Key.F5));
    Console.WriteLine($"Boutons après la pause : {WaitFor(dbg.RewindButtonsForTest())}");
    Console.WriteLine($"<< après la pause : {WaitFor(dbg.RewindStepForTest(-1))} ; {dbg.StatusForTest}");
    dbg.CaptureRenderedFrame()?.Save(bpShot + "_rewind_debugger.png");
    Wait(dbg.RunCommand(Key.F5));
    Pump(300);
    Wait(dbg.RunCommand(Key.F5));
    Wait(dbg.ClearBreakpointsForTest());
    WaitFor(dbg.AddBreakpointForTest(0, "&0038", "", "10"));
    WaitFor(dbg.AddBreakpointForTest(0, "&B941", "A = &1234", ""));
    Console.WriteLine("Arrêt : " + WaitFor(dbg.RunUntilBreakpointForTest(3000)));
    Console.WriteLine("Cycles : " + dbg.CyclesForTest);
    Console.WriteLine("Liste : " + string.Join(" | ", dbg.BreakpointsForTest));
    // the time of an instruction (step), of what a step over runs
    Wait(dbg.RunCommand(Key.F7));
    Console.WriteLine("Pas à pas : " + dbg.CyclesForTest);
    for (int i = 0; i < 40 && !dbg.DasmTextForTest.Any(l => l.Contains('▶') && l.Contains("call")); i++)
        Wait(dbg.RunCommand(Key.F7));
    Console.WriteLine("Ligne du PC : " + dbg.DasmTextForTest.FirstOrDefault(l => l.Contains('▶'))?.Trim());
    Wait(dbg.RunCommand(Key.F8));
    Pump(500);
    Console.WriteLine("Pas par-dessus : " + dbg.CyclesForTest);
    Wait(dbg.ClearBreakpointsForTest());
    WaitFor(dbg.AddBreakpointForTest(4, "&F5", "VAL = 0 OR PORT >= &F500", ""));
    Console.WriteLine("Arrêt : " + WaitFor(dbg.RunUntilBreakpointForTest(3000)));
    dbg.CaptureRenderedFrame()?.Save(bpShot + "_cond.png");
    Wait(dbg.ClearBreakpointsForTest());
    // traces: a breakpoint that writes (registers, bytes and words of the memory, a label) and does not stop
    Console.WriteLine("Trace illisible : " + WaitFor(dbg.AddBreakpointForTest(0, "&0038", "", "", "A={A} {[&C000")));
    WaitFor(dbg.AddBreakpointForTest(0, "&0038", "", "", "A={A} HL={HL} SP={SP} [&B8FF]={[&B8FF]} [[SP]]={[[SP]]} B={B:d} {{ok}} {[KM_READ_CHAR]}"));
    WaitFor(dbg.AddBreakpointForTest(3, "&F6", "", "", ""));
    Console.WriteLine("Liste : " + string.Join(" | ", dbg.BreakpointsForTest));
    dbg.ClearTracesForTest();
    Wait(dbg.RunCommand(Key.F5));
    Pump(1000);
    Wait(dbg.RunCommand(Key.F5));
    Wait(dbg.RefreshTracesForTest());
    List<string> traces = dbg.TracesForTest;
    Console.WriteLine($"Traces : {traces.Count} lignes");
    foreach (string line in traces.Take(4))
        Console.WriteLine("  " + line);
    dbg.SelectTabForTest(3);
    Pump(300);
    dbg.CaptureRenderedFrame()?.Save(bpShot + "_traces.png");
    dbg.SelectTabForTest(0);
    Pump(300);
    dbg.CaptureRenderedFrame()?.Save(bpShot + "_tracebp.png");
    // a breakpoint already there (F9) given a trace by the case and the message only (no "Modifier"), then the same
    // place added again with the fields: replaced, not doubled
    Wait(dbg.ClearBreakpointsForTest());
    WaitFor(dbg.AddBreakpointForTest(0, "&0038", "", ""));
    Console.WriteLine("Trace par la case : " + string.Join(" | ", WaitFor(dbg.TraceSelectedForTest(0, true, "HL={HL} (HL)={[[HL]]}"))));
    dbg.ClearTracesForTest();
    Console.WriteLine("Arrêt (aucun attendu) : « " + WaitFor(dbg.RunUntilBreakpointForTest(1000)) + " »");
    Wait(dbg.RunCommand(Key.F5));
    Wait(dbg.RefreshTracesForTest());
    Console.WriteLine($"Traces : {dbg.TracesForTest.Count} lignes, " + dbg.TracesForTest.FirstOrDefault());
    WaitFor(dbg.AddBreakpointForTest(0, "&0038", "", "", "A={A}"));
    Console.WriteLine("Même adresse ajoutée : " + string.Join(" | ", dbg.BreakpointsForTest));
    Console.WriteLine("Trace décochée : " + string.Join(" | ", WaitFor(dbg.TraceSelectedForTest(0, false, "A={A}"))));
    // the execution history: the last instructions before the stop (here the breakpoint &0038, the interrupt)
    Console.WriteLine("Arrêt : " + WaitFor(dbg.RunUntilBreakpointForTest(3000)));
    string history = WaitFor(dbg.HistoryForTest(keepOpen: true));
    Pump(800);
    dbg.HistoryWindowForTest?.CaptureRenderedFrame()?.Save(bpShot + "_history.png");
    dbg.HistoryWindowForTest?.Close();
    string[] historyLines = history.Split('\n');
    Console.WriteLine($"Historique : {historyLines.Length} lignes");
    foreach (string line in historyLines.Take(3).Concat(historyLines.TakeLast(9)))
        Console.WriteLine("  " + line.TrimEnd());
    File.WriteAllText(bpShot + "_history.txt", history);
    // the call stack: a stop in a routine called from BASIC (a breakpoint in TXT_OUTPUT, &BB5A, typed key)
    Wait(dbg.ClearBreakpointsForTest());
    WaitFor(dbg.AddBreakpointForTest(0, "&BB5A", "", ""));
    window.Runner.Post(m => m.AutoType("A"));
    Console.WriteLine("Arrêt : " + WaitFor(dbg.RunUntilBreakpointForTest(3000)));
    Pump(500);
    foreach (string line in dbg.CallStackForTest)
        Console.WriteLine("  " + line.TrimEnd());
    Console.WriteLine("Double-clic sur la ligne 2 : &" + WaitFor(dbg.GoToCallForTest(1)).ToString("X4"));
    dbg.SelectTabForTest(4);
    Pump(300);
    dbg.CaptureRenderedFrame()?.Save(bpShot + "_callstack.png");
    Wait(dbg.ClearBreakpointsForTest());
    // code coverage: a loop whose bytes look like a text ("ABCDEFG",0: ld b,c ... nop, jr back): data for the
    // assistant before it runs, code once it ran; then the routines of the firmware by time
    Wait(dbg.ResetCoverageForTest());
    Wait(window.Runner.InvokeAsync(m =>
    {
        byte[] loop = [0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x00, 0x18, 0xF6];
        for (int i = 0; i < loop.Length; i++)
            m.PokeZ80((ushort)(0x8000 + i), loop[i]);
        return 0;
    }));
    Wait(dbg.GoToForTest("&8000"));
    Console.WriteLine("Avant exécution : " + string.Join(" | ", dbg.DasmTextForTest.Where(l => l.Contains("800")).Take(3).Select(l => l.Split('\n')[^1].Trim())));
    Wait(window.Runner.InvokeAsync(m =>
    {
        ushort pc = m.GetZ80State().PC;
        m.SetRegister("PC", 0x8000);
        for (int i = 0; i < 100; i++)
            m.StepInstruction();
        m.SetRegister("PC", pc);
        return 0;
    }));
    Wait(dbg.GoToForTest("&8000"));
    Console.WriteLine("Après exécution : " + string.Join(" | ", dbg.DasmTextForTest.Where(l => l.Contains("800")).Take(9).Select(l => l.Split('\n')[^1].Trim())));
    Wait(dbg.RunCommand(Key.F5));
    Pump(1500);
    Wait(dbg.RunCommand(Key.F5));
    dbg.SelectTabForTest(5);
    Pump(300);
    foreach (string line in WaitFor(dbg.CoverageForTest()).Take(7))
        Console.WriteLine("  " + line);
    Console.WriteLine("Double-clic sur la 1re routine : &" + WaitFor(dbg.GoToRoutineForTest(0)).ToString("X4"));
    Pump(300);
    dbg.CaptureRenderedFrame()?.Save(bpShot + "_coverage.png");
    // the shares of the time of the heat (Préférences): from 5 % for █, the lines of the firmware cool down
    Console.WriteLine("Chaleur (défaut) : " + string.Concat(dbg.DasmTextForTest.Select(l => l.Split('\n')[^1]).Where(l => l.Length > 2).Select(l => l[2])));
    typeof(MainWindow).GetMethod("OnPreferences", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
        .Invoke(window, new object[] { null, null });
    Pump(800);
    PreferencesWindow heatPrefs = window.OwnedWindows.OfType<PreferencesWindow>().Last();
    heatPrefs.SetHeatForTest(5, 1, 0.5);
    heatPrefs.CaptureRenderedFrame()?.Save(bpShot + "_heat_prefs.png");
    heatPrefs.OkForTest();
    Pump(800);
    // the folder of the profiles (.ini): another one with one profile, then the default one again ("Settings" next to the ROMs)
    string ProfilesMenu()
    {
        MenuItem models = (MenuItem)typeof(MainWindow).GetField("ModelsMenu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(window);
        MenuItem sub = models.Items.OfType<MenuItem>().FirstOrDefault(i => i.Items.Count > 0);
        return sub == null ? "aucun" : sub.Items.Count + " (" + string.Join(", ", sub.Items.OfType<MenuItem>().Take(3).Select(i => i.Header)) + ")";
    }
    string otherProfiles = Path.Combine(Path.GetTempPath(), "cf_profiles_test");
    Directory.CreateDirectory(otherProfiles);
    File.Copy(Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(window.SettingsForTest.RomsDirectory)), "Settings", "6128 PLUS UK.ini"), Path.Combine(otherProfiles, "Mon 6128 Plus.ini"), true);
    Console.WriteLine("Profils (défaut) : " + ProfilesMenu());
    foreach (string folder in new[] { otherProfiles, "" })
    {
        typeof(MainWindow).GetMethod("OnPreferences", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Invoke(window, new object[] { null, null });
        Pump(800);
        PreferencesWindow profilePrefs = window.OwnedWindows.OfType<PreferencesWindow>().Last();
        if (folder.Length > 0)
            profilePrefs.CaptureRenderedFrame()?.Save(bpShot + "_profiles_prefs.png");
        profilePrefs.SetProfilesFolderForTest(folder);
        profilePrefs.OkForTest();
        Pump(800);
        Console.WriteLine($"Profils ({(folder.Length > 0 ? "autre dossier" : "retour au défaut")}) : {ProfilesMenu()}, réglage « {window.SettingsForTest.ProfilesDirectory} »");
    }
    Directory.Delete(otherProfiles, true);
    Console.WriteLine($"Seuils : {window.SettingsForTest.DebuggerHeatWarm} {window.SettingsForTest.DebuggerHeatHot} {window.SettingsForTest.DebuggerHeatHottest}");
    Console.WriteLine("Chaleur (0,5 / 1 / 5 %) : " + string.Concat(dbg.DasmTextForTest.Select(l => l.Split('\n')[^1]).Where(l => l.Length > 2).Select(l => l[2])));
    window.SettingsForTest.DebuggerHeatWarm = 0.01;
    window.SettingsForTest.DebuggerHeatHot = 0.1;
    window.SettingsForTest.DebuggerHeatHottest = 1.0;
    Wait(dbg.ClearBreakpointsForTest());
}

// Speed of the emulation with the Débogueur Z80 open while the CPC runs (DBGSPEED): speed without it, with it,
// and the time a refresh of the debugger takes on the emulation thread
if (Environment.GetEnvironmentVariable("DBGSPEED") is not null)
{
    double Measure()
    {
        double sum = 0;
        for (int i = 0; i < 5; i++)
        {
            Pump(1000);
            sum += window.Runner.Speed;
        }
        return sum / 5 * 100;
    }
    Pump(3000);
    Console.WriteLine($"Vitesse sans débogueur : {Measure():F1} %");
    DebuggerWindow dbg = window.OpenDebugger();
    dbg.Height = 900;
    Pump(1500);
    dbg.LiveRefreshForTest(false);
    Pump(500);
    dbg.ClearTimingsForTest();
    Console.WriteLine($"Vitesse avec débogueur (3 fois par seconde) : {Measure():F1} %");
    Console.WriteLine("Rafraîchissement : " + dbg.RefreshTimingsForTest);
    dbg.LiveRefreshForTest(true);
    Pump(500);
    dbg.ClearTimingsForTest();
    Console.WriteLine($"Vitesse avec débogueur (en direct) : {Measure():F1} %");
    Console.WriteLine("Rafraîchissement : " + dbg.RefreshTimingsForTest);
    dbg.CaptureRenderedFrame()?.Save("/tmp/notes/live.png");
}

// Débogueur Z80, the annotations (DBGNOTES: the captures): labels and comments written at &0591 (start of the lower
// ROM) and a name given to &A701; the jumpblock of the firmware named and commented; the lines copied; the file
// saved, emptied then taken back by itself (its bytes are found in the memory)
if (Environment.GetEnvironmentVariable("DBGNOTES") is string notesShot)
{
    DebuggerWindow dbg = window.OpenDebugger();
    dbg.Height = 900;
    Pump(800);
    void Wait(Task t)
    {
        while (!t.IsCompleted)
            Pump(20);
        Pump(300);
    }
    Wait(dbg.RunCommand(Key.F5));
    CapriceForever.Core.Debug.DebugAnnotations.Session.Clear();
    Task<string> n1 = dbg.NoteForTest(0x0591, "demarrage:\nDémarrage de la machine\nuser = &A701");
    Wait(n1);
    Console.WriteLine("Annotation : " + n1.Result);
    Wait(dbg.NoteForTest(0x0597, "; PSG : registre 0"));
    Wait(dbg.NoteForTest(0x058C, ""));
    Task<string> copy = dbg.CopyForTest(0, 4);
    Wait(copy);
    Console.WriteLine("Copie :\n" + copy.Result);
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_0591.png");
    // data marked by the user: 9 bytes from &BB00 (db), then 3 words (dw), then back to the code
    Wait(dbg.NoteForTest(0xBB00, "db 9"));
    Console.WriteLine("db 9 :\n" + string.Join("\n", dbg.DasmTextForTest.Take(4)));
    Wait(dbg.NoteForTest(0xBB00, "dw 3"));
    Console.WriteLine("dw 3 :\n" + string.Join("\n", dbg.DasmTextForTest.Take(3)));
    Wait(dbg.NoteForTest(0xBB00, ""));
    // export .asm: &0580 - &05C0, entry &0591 (the label demarrage)
    Task<string> asm = dbg.AsmForTest(0x0580, 0x05C0, 0x0591);
    Wait(asm);
    Console.WriteLine("Export .asm :\n" + string.Join("\n", asm.Result.Split('\n').Take(30)));
    AsmExportWindow asmDialog = new(0x0580, 0x067F, 0x0580, true, (string t, out ushort v) => ushort.TryParse(t.TrimStart('&'), System.Globalization.NumberStyles.HexNumber, null, out v));
    _ = asmDialog.ShowDialog(dbg);
    Pump(400);
    asmDialog.CaptureRenderedFrame()?.Save(notesShot + "_asm.png");
    asmDialog.AcceptForTest("&0580", "&05C0", "&0591");
    Console.WriteLine("Fenêtre export : " + asmDialog.Result);
    // the tab of the labels, a label shown; the stack; breakpoints removed by Suppr
    dbg.SelectTabForTest(1);
    Pump(300);
    Console.WriteLine("Labels : " + string.Join(" | ", dbg.LabelsForTest));
    Wait(dbg.ShowLabelForTest(0));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_labels.png");
    Console.WriteLine("Pile :\n" + dbg.StackForTest);
    // cross references: one tab by address (demarrage, then &0038), the red cross closes a tab
    System.Diagnostics.Stopwatch refsWatch = System.Diagnostics.Stopwatch.StartNew();
    Wait(dbg.FindReferencesForTest(0x0591));
    Console.WriteLine($"Références de demarrage ({refsWatch.ElapsedMilliseconds} ms) :\n" + string.Join("\n", dbg.ReferencesForTest.Take(8)));
    Wait(dbg.FindReferencesForTest(0x0038));
    Console.WriteLine("Références de &0038 :\n" + string.Join("\n", dbg.ReferencesForTest.Take(8)));
    Wait(dbg.FindReferencesForTest(0x0591));
    Console.WriteLine("Onglets : " + string.Join(" | ", dbg.TabTitlesForTest));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_refs.png");
    dbg.CloseTabForTest(6);
    dbg.CloseTabForTest(0);
    Pump(200);
    Console.WriteLine("Onglets après fermeture : " + string.Join(" | ", dbg.TabTitlesForTest));
    // the selection kept by address: a line chosen, the wheel (it stays), Shift + click after scrolling, Ctrl+C
    Wait(dbg.GoToForTest("&B900"));
    Wait(dbg.ClickLineForTest(2, false));
    string Chosen() => string.Join(",", dbg.SelectedAddressesForTest.Select(a => a.ToString("X4")));
    Console.WriteLine($"Clic : choisies {Chosen()} ; courante {dbg.CursorForTest:X4} ; index {dbg.SelectedLineForTest}");
    Wait(dbg.WheelForTest(9));
    Console.WriteLine($"Après la molette : choisies {Chosen()} ; courante {dbg.CursorForTest:X4} ; index {dbg.SelectedLineForTest}");
    Wait(dbg.ClickLineForTest(1, true));
    Console.WriteLine($"Maj + clic : {Chosen()} ; courante {dbg.CursorForTest:X4}");
    Wait(dbg.WheelForTest(30));
    Task<string> copied = dbg.CopyAllSelectedForTest();
    Wait(copied);
    Console.WriteLine("Copie hors de la vue :\n" + copied.Result);
    Wait(dbg.WheelForTest(-36));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_selection.png");
    // the tab Espions: a label, an address, a name unknown (refused), SCREEN; one removed (Suppr)
    dbg.SelectWatchesTabForTest();
    Wait(dbg.AddWatchForTest("user"));
    Wait(dbg.AddWatchForTest("&BB5A"));
    Wait(dbg.AddWatchForTest("zzz"));
    Console.WriteLine("Espion inconnu : " + dbg.StatusForTest);
    Wait(dbg.AddWatchForTest("SCREEN"));
    Wait(dbg.AddWatchForTest("&B4C1"));
    Console.WriteLine("Espions :\n" + string.Join("\n", dbg.WatchesForTest));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_espions.png");
    Wait(dbg.RemoveWatchForTest(1));
    Console.WriteLine("Après Suppr :\n" + string.Join("\n", dbg.WatchesForTest));
    while (dbg.WatchesForTest.Count > 0)
        Wait(dbg.RemoveWatchForTest(0));
    // Paramètres de l'assistant: all the options, then without the hardware (ports), then nothing but the firmware
    Wait(dbg.ShowLabelForTest(0));
    Console.WriteLine("Assistant complet :\n" + string.Join("\n", dbg.DasmTextForTest.Take(12)));
    Wait(dbg.AssistantForTest(new() { Hardware = false }));
    Console.WriteLine("Sans matériel :\n" + string.Join("\n", dbg.DasmTextForTest.Take(12)));
    Wait(dbg.AssistantForTest(new()));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_assistant.png");
    AssistantSettingsWindow assistDialog = new(new() { Texts = false });
    _ = assistDialog.ShowDialog(dbg);
    Pump(400);
    assistDialog.CaptureRenderedFrame()?.Save(notesShot + "_assistant_dlg.png");
    assistDialog.AcceptForTest(true, false, true, true);
    Console.WriteLine($"Fenêtre assistant : firmware {assistDialog.Result.Firmware}, système {assistDialog.Result.SystemVariables}, textes {assistDialog.Result.Texts}, matériel {assistDialog.Result.Hardware}");
    dbg.SelectTabForTest(0);
    Pump(300);
    Task<int> bpLeft = dbg.BreakpointsDeleteForTest([0x4000, 0x4001, 0x4002], 2);
    Wait(bpLeft);
    Console.WriteLine("Points d'arrêt après Suppr de 2 sur 3 : " + bpLeft.Result + " ; " + dbg.StatusForTest);
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_bp.png");
    // the window Mémoire (Outils > Mémoire, right click on a register of the debugger)
    MemoryWindow memWin = window.OpenMemory();
    Pump(500);
    Wait(memWin.ShowMemory(0xA701, "HL"));
    Console.WriteLine("Fenêtre Mémoire : " + memWin.StateForTest + " ; &A701 : " + memWin.InfoForTest(0xA701) + " | &C050 : " + memWin.InfoForTest(0xC050));
    memWin.CaptureRenderedFrame()?.Save(notesShot + "_memoire.png");
    // the search: text, hexadecimal with ??, regular expressions, the bit 7 ignored, the ROMs included; next, previous
    string Find(string text, bool hex, bool regex, bool matchCase, bool bit7, bool roms, bool backward = false)
    {
        Task<string> t = memWin.SearchForTest(text, hex, regex, matchCase, bit7, roms, backward);
        Wait(t);
        return t.Result;
    }
    Console.WriteLine("Recherche « BASIC » (RAM) : " + Find("BASIC", false, false, true, false, false));
    Console.WriteLine("Recherche « BASIC » (avec les ROM) : " + Find("BASIC", false, false, true, false, true));
    Console.WriteLine("Recherche « basic » (casse respectée, ROM) : " + Find("basic", false, false, true, false, true));
    Console.WriteLine("Recherche « basic » (casse ignorée, ROM) : " + Find("basic", false, false, false, false, true));
    Wait(memWin.SetBlockForTest(0));
    Console.WriteLine("Recherche hexa C3 ?? BA : " + Find("C3 ?? BA", true, false, false, false, false));
    Console.WriteLine("  suivant : " + Find("C3 ?? BA", true, false, false, false, false));
    Console.WriteLine("  précédent : " + Find("C3 ?? BA", true, false, false, false, false, true));
    Console.WriteLine("Expression texte Ready|Bye (bit 7, ROM) : " + Find("Ready|Bye", false, true, true, true, true));
    Console.WriteLine("Expression hexa 3E (01|02) C9 (ROM) : " + Find("3E (01|02) C9", true, true, false, false, true));
    memWin.CaptureRenderedFrame()?.Save(notesShot + "_recherche.png");
    Console.WriteLine("Expression illisible : " + Find("([A-", false, true, false, false, false));
    Wait(memWin.SetBlockForTest(1));
    Pump(500);
    Console.WriteLine("Bloc 1 : " + memWin.StateForTest);
    // resized, 8 bytes per line in groups of 4, then 32 bytes per line without groups (horizontal scroll bar)
    Wait(memWin.SetBlockForTest(0));
    memWin.Width = 560;
    memWin.Height = 700;
    Pump(500);
    Wait(memWin.LayoutForTest(8, 4));
    Pump(500);
    Console.WriteLine("8 / 4 : " + memWin.StateForTest);
    memWin.CaptureRenderedFrame()?.Save(notesShot + "_memoire_8.png");
    Wait(memWin.LayoutForTest(32, 0));
    Pump(500);
    Console.WriteLine("32 / 0 : " + memWin.StateForTest);
    memWin.CaptureRenderedFrame()?.Save(notesShot + "_memoire_32.png");
    Wait(memWin.LayoutForTest(16, 8));
    Wait(dbg.NoteForTest(0xBB5A, "affiche:\nnotre routine d'affichage"));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_bb5a.png");
    Wait(dbg.NoteForTest(0x0000, ""));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_0000.png");
    // without the automatic comments: only the label and the comment of the user (and the JP that uses the label)
    Wait(dbg.AutoCommentsForTest(false));
    dbg.CaptureRenderedFrame()?.Save(notesShot + "_0000_manuel.png");
    Wait(dbg.AutoCommentsForTest(true));
    string file = CapriceForever.Core.Debug.DebugAnnotations.Session.FilePath;
    Console.WriteLine("Fichier : " + file + (System.IO.File.Exists(file) ? "\n" + System.IO.File.ReadAllText(file) : " (absent)"));
    CapriceForever.Core.Debug.DebugAnnotations.Session.Clear();
    Wait(dbg.CheckSavedNotesForTest());
    Console.WriteLine("Repris : " + dbg.StatusForTest + " ; " + CapriceForever.Core.Debug.DebugAnnotations.Session.Count + " annotations");
}

// Débogueur Z80, a ROM chosen in the list "Mémoire" (DBGROM: the captures): ROM 7 (AMSDOS) shown at &C000 while BASIC is
// mapped, a breakpoint in it (&C006, its start, called at the reset), stop there and steps; then a breakpoint in the
// lower ROM at &0038 (the interrupts): it stops only when the lower ROM is mapped, not on the RAM at &0038
if (Environment.GetEnvironmentVariable("DBGROM") is string romShot)
{
    Pump(3000);
    DebuggerWindow dbg = window.OpenDebugger();
    Pump(800);
    void K(Key k)
    {
        Task t = dbg.RunCommand(k);
        while (!t.IsCompleted)
            Pump(20);
        Pump(300);
    }
    void Wait(Task t)
    {
        while (!t.IsCompleted)
            Pump(20);
        Pump(300);
    }
    (ushort Pc, string Map) Where()
    {
        Task<(ushort, string)> t = window.Runner.InvokeAsync(m => (m.GetZ80State().PC, m.MappingAt(m.GetZ80State().PC)));
        while (!t.IsCompleted)
            Pump(10);
        return t.Result;
    }
    K(Key.F5);                                          // pause
    Console.WriteLine("Liste : " + string.Join(" | ", dbg.BlockStateForTest.Items));
    Wait(dbg.SetBlockForTest(CapriceForever.Core.Host.CpcMachine.UpperRomBlock(7)));
    Console.WriteLine($"Vue : {dbg.MemoryLabelForTest} ; {dbg.StatusForTest}");
    Console.WriteLine($"Z80 en &C000 : {Where().Map} sur le PC ; 1res lignes : " + string.Join(" / ", dbg.DasmTextForTest.Take(3)));
    Wait(dbg.ToggleBreakpointAtForTest(0xC006));
    Console.WriteLine("Ligne : " + dbg.DasmTextForTest[0]);
    dbg.CaptureRenderedFrame()?.Save(romShot + "_vue.png");
    K(Key.F5);                                          // continue
    window.Runner.Post(m => m.Reset());
    for (int i = 0; i < 300 && !window.Runner.Paused; i++)
        Pump(20);
    Pump(500);
    (ushort pc, string map) = Where();
    Console.WriteLine($"Arrêt : pause {window.Runner.Paused}, PC &{pc:X4}, {map} ; vue {dbg.MemoryLabelForTest} ; {dbg.StatusForTest}");
    dbg.CaptureRenderedFrame()?.Save(romShot + "_arret.png");
    for (int i = 0; i < 3; i++)
    {
        K(Key.F7);
        (pc, map) = Where();
        Console.WriteLine($"  F7 : PC &{pc:X4}, {map}");
    }
    // the lower ROM: breakpoint at &0038
    Wait(dbg.ToggleBreakpointAtForTest(0xC006));        // removed (view of the Z80: ROM 7 mapped there now)
    Wait(dbg.SetBlockForTest(CapriceForever.Core.Host.CpcMachine.LowerRomBlock));
    Wait(dbg.ToggleBreakpointAtForTest(0x0038));
    int stops = 0, lower = 0;
    for (int n = 0; n < 5; n++)
    {
        K(Key.F5);
        for (int i = 0; i < 100 && !window.Runner.Paused; i++)
            Pump(20);
        if (!window.Runner.Paused)
            break;
        (pc, map) = Where();
        stops++;
        if (pc == 0x38 && map == CapriceForever.Core.Localization.Lang.T("Hardware.LowerROM"))
            lower++;
    }
    Console.WriteLine($"&0038 ROM basse : {stops} arrêts, dont {lower} avec la ROM basse connectée");
    if (window.Runner.Paused)
        K(Key.F5);
}

// Débogueur Z80: right click on a line of the disassembly (DBGRCLICK: the capture): breakpoint on it, again: removed
if (Environment.GetEnvironmentVariable("DBGRCLICK") is string rclickShot)
{
    Pump(2500);
    DebuggerWindow dbg = window.OpenDebugger();
    Pump(800);
    Task pause = dbg.RunCommand(Key.F5);
    while (!pause.IsCompleted)
        Pump(20);
    Pump(500);
    Avalonia.Controls.ListBox list = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().First();
    void RightClick(int line)
    {
        Control item = list.ContainerFromIndex(line);
        Point p = item.TranslatePoint(new Point(40, item.Bounds.Height / 2), dbg) ?? default;
        dbg.MouseDown(p, MouseButton.Right);
        dbg.MouseUp(p, MouseButton.Right);
        Pump(600);
    }
    RightClick(4);
    Console.WriteLine("Clic droit : " + dbg.DasmTextForTest[4] + " ; sélection " + list.SelectedIndex);
    dbg.CaptureRenderedFrame()?.Save(rclickShot);
    RightClick(4);
    Console.WriteLine("Clic droit encore : " + dbg.DasmTextForTest[4]);
    Task run = dbg.RunCommand(Key.F5);
    while (!run.IsCompleted)
        Pump(20);
}

// Débogueur Z80: double click in the list of the breakpoints (DBGBPSHOW: the capture): the disassembly goes there
// (a breakpoint of the RAM at &BB00, one of the ROM 7 at &C006), the PC does not move
if (Environment.GetEnvironmentVariable("DBGBPSHOW") is string bpShowShot)
{
    Pump(2500);
    DebuggerWindow dbg = window.OpenDebugger();
    Pump(800);
    void Wait(Task t)
    {
        while (!t.IsCompleted)
            Pump(20);
        Pump(300);
    }
    ushort Pc()
    {
        Task<ushort> t = window.Runner.InvokeAsync(m => m.GetZ80State().PC);
        while (!t.IsCompleted)
            Pump(10);
        return t.Result;
    }
    Wait(dbg.RunCommand(Key.F5));
    ushort pc = Pc();
    Wait(dbg.ToggleBreakpointAtForTest(0xBB00));
    Wait(dbg.SetBlockForTest(CapriceForever.Core.Host.CpcMachine.UpperRomBlock(7)));
    Wait(dbg.ToggleBreakpointAtForTest(0xC006));
    Wait(dbg.SetBlockForTest(0));
    Wait(dbg.ToggleBreakpointAtForTest(0x4000));        // the view elsewhere (and a 3rd breakpoint)
    Wait(dbg.ToggleBreakpointAtForTest(0x4000));        // removed
    Avalonia.Controls.ListBox bpList = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().ElementAt(1);
    foreach (int n in new[] { 1, 0 })
    {
        // a real double click on the line n of the list
        Control item = bpList.ContainerFromIndex(n);
        Point p = item.TranslatePoint(new Point(30, item.Bounds.Height / 2), dbg) ?? default;
        dbg.MouseDown(p, MouseButton.Left);
        dbg.MouseUp(p, MouseButton.Left);
        dbg.MouseDown(p, MouseButton.Left, RawInputModifiers.None);
        dbg.MouseUp(p, MouseButton.Left);
        for (int i = 0; i < 50; i++)
            Pump(20);
        int line = dbg.SelectedLineForTest;
        Console.WriteLine($"Double-clic sur {(bpList.ItemsSource as System.Collections.IList)?[n]} : vue {dbg.MemoryLabelForTest}, ligne choisie {(line >= 0 ? dbg.DasmTextForTest[line] : "-")}, PC &{Pc():X4} (avant &{pc:X4})");
        if (n == 1)
            dbg.CaptureRenderedFrame()?.Save(bpShowShot);
    }
    // "Follow PC" checked again (a real click): the view goes back to the PC
    Avalonia.Controls.CheckBox follow = dbg.FollowPcForTest;
    Point fp = follow.TranslatePoint(new Point(8, follow.Bounds.Height / 2), dbg) ?? default;
    dbg.MouseDown(fp, MouseButton.Left);
    dbg.MouseUp(fp, MouseButton.Left);
    for (int i = 0; i < 50; i++)
        Pump(20);
    string pcLine = dbg.DasmTextForTest.FirstOrDefault(l => l.Contains($"{Pc():X4}  ")) ?? "-";
    Console.WriteLine($"Suivre le PC recoché ({follow.IsChecked}) : vue {dbg.MemoryLabelForTest}, ligne du PC {pcLine.Trim()}");
    dbg.CaptureRenderedFrame()?.Save(bpShowShot.Replace(".png", "_pc.png"));
    Wait(dbg.RunCommand(Key.F5));
}

// Débogueur Z80: step out (Shift+F8) (DBGSTEPOUT: the capture): after the step into of a CALL, runs until the return
// (the next instruction after the CALL, with the SP of before the CALL), 3 times, after some step over in the procedure
if (Environment.GetEnvironmentVariable("DBGSTEPOUT") is string stepOutShot)
{
    Pump(2500);
    DebuggerWindow dbg = window.OpenDebugger();
    Pump(800);
    void Wait(Task t)
    {
        while (!t.IsCompleted)
            Pump(20);
        Pump(100);
    }
    (ushort Pc, ushort Sp, byte Op) State()
    {
        Task<(ushort, ushort, byte)> t = window.Runner.InvokeAsync(m => (m.GetZ80State().PC, m.GetZ80State().SP, m.PeekZ80(m.GetZ80State().PC)));
        while (!t.IsCompleted)
            Pump(10);
        return t.Result;
    }
    // step into up to a CALL, then into it; returns the address after the CALL and the SP before it
    (ushort Ret, ushort Sp) EnterCall()
    {
        for (int i = 0; i < 3000; i++)
        {
            (ushort pc, ushort sp, byte op) = State();
            if (op == 0xCD)
            {
                Wait(dbg.RunCommand(Key.F7));
                return ((ushort)(pc + 3), sp);
            }
            Wait(dbg.RunCommand(Key.F7));
        }
        return (0, 0);
    }
    Wait(dbg.RunCommand(Key.F5));
    for (int round = 0; round < 3; round++)
    {
        (ushort ret, ushort sp) = EnterCall();
        // rounds 2 and 3: a few step over inside the procedure first (its PUSH, its CALL run at once)
        int over = 0;
        for (; over < round * 3 && (State().Op & 0xC7) != 0xC0 && State().Op != 0xC9; over++)
            Wait(dbg.RunCommand(Key.F8));
        string running = $"{over} pas par-dessus, SP &{State().Sp:X4}";
        Wait(dbg.RunCommand(Key.F8, KeyModifiers.Shift));
        (ushort pc, ushort spNow, _) = State();
        Console.WriteLine($"Pas sortant : {running} -> pause {window.Runner.Paused}, PC &{pc:X4} (attendu &{ret:X4}), SP &{spNow:X4} (attendu &{sp:X4}) ; {dbg.StatusForTest}");
    }
    dbg.CaptureRenderedFrame()?.Save(stepOutShot);
    // step outs one after the other up to the main loop (no return there): F5 stops it
    for (int i = 0; i < 6; i++)
    {
        Task t = dbg.RunCommand(Key.F8, KeyModifiers.Shift);
        for (int w = 0; w < 50 && !t.IsCompleted; w++)
            Pump(20);
        if (!t.IsCompleted)
        {
            string during = dbg.StatusForTest;
            Wait(dbg.RunCommand(Key.F7));          // ignored while it runs
            Wait(dbg.RunCommand(Key.F5));
            Wait(t);
            Console.WriteLine($"Pas sortant long : {during} -> F5 : {dbg.StatusForTest}, pause {window.Runner.Paused}");
            break;
        }
        Console.WriteLine($"Pas sortant suivant : {dbg.StatusForTest}");
    }
    Wait(dbg.RunCommand(Key.F5));
}

if (Environment.GetEnvironmentVariable("CRTCADJ") is string adjShot)
{
    HardwareWindow w = window.OpenHardware(CapriceForever.Core.Host.HardwareComponent.Crtc);
    Pump(800);
    void A(int r, int d)
    {
        Task t = w.AdjustAsync(r, d);
        while (!t.IsCompleted)
            Pump(20);
    }
    for (int i = 0; i < 8; i++)
        A(1, -1);       // 32 characters wide
    A(2, -2);                                     // picture moved
    A(12, -1);
    A(12, +1);
    for (int i = 0; i < 300; i++)
        A(4, +1);       // wraps on 7 bits
    Task<uint[]> regs = window.Runner.InvokeAsync(m => Enumerable.Range(0, 16).Select(i => m.NativeCPCRegister(i)).ToArray());
    Pump(1500);
    while (!regs.IsCompleted)
        Pump(20);
    Console.WriteLine("CRTC : " + string.Join(" ", regs.Result.Select(v => v.ToString("X2"))));
    w.CaptureRenderedFrame()?.Save(adjShot);
    window.CaptureRenderedFrame()?.Save(adjShot.Replace(".png", "_ecran.png"));
}

if (Environment.GetEnvironmentVariable("SNRTEST") is string snrPath)
{
    // recording: a BASIC program typed then run, then the session is played again
    Task t = window.StartSnrRecording(snrPath);
    while (!t.IsCompleted)
        Pump(10);
    window.Runner.Post(m => m.AutoType("10 MODE 1:FOR i=1 TO 200:PRINT i;:NEXT\rrun\r"));
    Pump(9000);
    window.CaptureRenderedFrame()?.Save(snrPath.Replace(".snr", "_rec.png"));
    window.SetPaused(true);
    Pump(200);
    Task<string> h1 = window.Runner.InvokeAsync(m =>
    {
        byte[] b = new byte[65536];
        for (int i = 0; i < 65536; i++)
            b[i] = m.PeekZ80((ushort)i);
        return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(b))[..12] + $" ({m.SnrFrames} images)";
    });
    while (!h1.IsCompleted)
        Pump(5);
    Task s1 = window.StopSnr();
    while (!s1.IsCompleted)
        Pump(10);
    Console.WriteLine("Enregistrement : " + h1.Result + ", fichier " + new System.IO.FileInfo(snrPath).Length + " octets");
    window.SetPaused(false);
    Task<bool> p = window.PlaySnr(snrPath);
    while (!p.IsCompleted)
        Pump(10);
    Console.WriteLine("Lecture lancée : " + p.Result);
    string endHash = null;
    Task<int> sub = window.Runner.InvokeAsync(m =>
    {
        m.SnrPlaybackEnded += () =>
        {
            byte[] b = new byte[65536];
            for (int i = 0; i < 65536; i++)
                b[i] = m.PeekZ80((ushort)i);
            endHash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(b))[..12] + $" ({m.SnrFrames} images)";
        };
        return 0;
    });
    while (!sub.IsCompleted)
        Pump(5);
    Pump(400);
    window.CaptureRenderedFrame()?.Save(snrPath.Replace(".snr", "_play.png"));
    // until the end of the session
    for (int i = 0; i < 300; i++)
    {
        Pump(50);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsPlayingSnr);
        while (!q.IsCompleted)
            Pump(5);
        if (!q.Result)
            break;
    }
    window.SetPaused(true);
    Pump(100);
    Task<string> h2 = window.Runner.InvokeAsync(m =>
    {
        byte[] b = new byte[65536];
        for (int i = 0; i < 65536; i++)
            b[i] = m.PeekZ80((ushort)i);
        return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(b))[..12] + $" ({m.SnrFrames} images)";
    });
    while (!h2.IsCompleted)
        Pump(5);
    Console.WriteLine("Fin de la lecture : " + endHash);
    window.CaptureRenderedFrame()?.Save(snrPath.Replace(".snr", "_fin.png"));
}

if (Environment.GetEnvironmentVariable("SNR2TEST") is string snr2Path)
{
    // recording: a BASIC program typed then run, then the session is played again
    Task t = window.StartSnr2Recording(snr2Path);
    while (!t.IsCompleted)
        Pump(10);
    window.Runner.Post(m => m.AutoType("10 MODE 1:FOR i=1 TO 200:PRINT i;:NEXT\rrun\r"));
    Pump(9000);
    window.CaptureRenderedFrame()?.Save(snr2Path.Replace(".snr2", "_rec.png"));
    window.SetPaused(true);
    Pump(200);
    Task<string> h1 = window.Runner.InvokeAsync(m =>
    {
        byte[] b = new byte[65536];
        for (int i = 0; i < 65536; i++)
            b[i] = m.PeekZ80((ushort)i);
        return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(b))[..12] + $" ({m.SnrFrames} images)";
    });
    while (!h1.IsCompleted)
        Pump(5);
    Task s1 = window.StopSnr();
    while (!s1.IsCompleted)
        Pump(10);
    Console.WriteLine("Enregistrement : " + h1.Result + ", fichier " + new System.IO.FileInfo(snr2Path).Length + " octets");
    window.SetPaused(false);
    Task<bool> p = window.PlaySnr2(snr2Path);
    while (!p.IsCompleted)
        Pump(10);
    Console.WriteLine("Lecture lancée : " + p.Result);
    string endHash = null;
    Task<int> sub = window.Runner.InvokeAsync(m =>
    {
        m.SnrPlaybackEnded += () =>
        {
            byte[] b = new byte[65536];
            for (int i = 0; i < 65536; i++)
                b[i] = m.PeekZ80((ushort)i);
            endHash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(b))[..12] + $" ({m.SnrFrames} images)";
        };
        return 0;
    });
    while (!sub.IsCompleted)
        Pump(5);
    Pump(400);
    window.CaptureRenderedFrame()?.Save(snr2Path.Replace(".snr2", "_play.png"));
    // until the end of the session
    for (int i = 0; i < 300; i++)
    {
        Pump(50);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsPlayingSnr2);
        while (!q.IsCompleted)
            Pump(5);
        if (!q.Result)
            break;
    }
    window.SetPaused(true);
    Pump(100);
    Task<string> h2 = window.Runner.InvokeAsync(m =>
    {
        byte[] b = new byte[65536];
        for (int i = 0; i < 65536; i++)
            b[i] = m.PeekZ80((ushort)i);
        return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(b))[..12] + $" ({m.SnrFrames} images)";
    });
    while (!h2.IsCompleted)
        Pump(5);
    Console.WriteLine("Fin de la lecture : " + endHash);
    window.CaptureRenderedFrame()?.Save(snr2Path.Replace(".snr2", "_fin.png"));
}

if (Environment.GetEnvironmentVariable("RECORD") is string recordPath)
{
    if (Environment.GetEnvironmentVariable("MIX_SPEAKER") is string mix)
    {
        MixerWindow mw = window.OpenMixer();
        Pump(500);
        mw.SetForTest(0, int.Parse(mix));
        Pump(200);
        mw.CaptureRenderedFrame()?.Save(recordPath.Replace(".wav", "_mixage.png"));
    }
    window.Runner.Muted = true;          // the recording keeps the sound even when muted
    Task t = window.StartRecording(recordPath, int.Parse(Environment.GetEnvironmentVariable("RECORD_RATE") ?? "0"));
    while (!t.IsCompleted)
        Pump(10);
    window.Runner.Post(m => m.AutoType("sound 1,200,300,15\r"));
    Pump(6000);
    window.CaptureRenderedFrame()?.Save(recordPath.Replace(".wav", ".png"));
    t = window.StopRecording();
    while (!t.IsCompleted)
        Pump(10);
    Console.WriteLine("Enregistrement : " + new System.IO.FileInfo(recordPath).Length + " octets");
}

if (Environment.GetEnvironmentVariable("VIDEO") is string videoPath)
{
    // video: 4 s at normal speed with a sound, 3 s in turbo (images and sound in CPC time), 3 s normal
    Task t = window.StartVideo(videoPath);
    while (!t.IsCompleted)
        Pump(10);
    window.Runner.Post(m => m.AutoType("sound 1,200,300,15:for i=1 to 400:print i;:next\r"));
    Pump(4000);
    window.Runner.Turbo = true;
    Pump(3000);
    window.Runner.Turbo = false;
    Pump(3000);
    window.CaptureRenderedFrame()?.Save(videoPath + ".png");
    VideoRecorder v = window.Runner.Video;
    Console.WriteLine($"Vidéo : {v?.Duration} enregistrées");
    t = window.StopVideo();
    while (!t.IsCompleted)
        Pump(10);
    Console.WriteLine("Fichier : " + new System.IO.FileInfo(videoPath).Length + " octets, erreur : " + (v?.Error?.Message ?? "aucune"));
}

if (Environment.GetEnvironmentVariable("PLACEMENT") is string placement)
{
    // 1: the windows are moved and resized, then closed; 2: they come back at the same place
    Pump(300);
    if (placement == "1")
    {
        window.Position = new PixelPoint(120, 60);
        window.Width = 900;
        window.Height = 700;
        DiskWindow d = window.OpenDiskViewer();
        Pump(300);
        d.Position = new PixelPoint(400, 220);
        d.Width = 650;
        d.Height = 600;
        Pump(300);
        PokeWindow p = window.OpenPoke();
        Pump(300);
        p.Position = new PixelPoint(30, 500);
        Pump(300);
        p.Close();
        Pump(200);
    }
    else
    {
        DiskWindow d = window.OpenDiskViewer();
        Pump(300);
        PokeWindow p = window.OpenPoke();
        Pump(300);
        Console.WriteLine($"Principale {window.Position} {window.Width}x{window.Height} ; Disquette {d.Position} {d.Width}x{d.Height} ; Poke {p.Position}");
    }
}

if (Environment.GetEnvironmentVariable("SPEED") == "1")
{
    foreach (int pct in new[] { 50, 150, 200, 375, 100 })
    {
        window.SetSpeed(pct);
        Pump(3500);
        Console.WriteLine($"Vitesse {pct} % : mesurée {window.Runner.Speed * 100:F0} %");
    }
}

if (Environment.GetEnvironmentVariable("MEDIA") is string mediaStep)
{
    // 1: a disk in A and a tape inserted, then the emulator is closed; 2: they are back at the start
    if (mediaStep == "1")
    {
        Task t = window.OpenAndRun(Environment.GetEnvironmentVariable("MEDIA_DSK"));
        while (!t.IsCompleted)
            Pump(10);
        t = window.OpenAndRun(Environment.GetEnvironmentVariable("MEDIA_CDT"));
        while (!t.IsCompleted)
            Pump(10);
        Pump(500);
        window.Close();
        Pump(1500);
        return;
    }
    Pump(1500);
    Task<string> q = window.Runner.InvokeAsync(m => $"A: {m.GetDiskName(CapriceForever.Core.Host.DiskDrive.A)}, B: {m.GetDiskName(CapriceForever.Core.Host.DiskDrive.B)}, cassette : {m.IsTapeInserted}");
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine("Au démarrage : " + q.Result);
}

if (Environment.GetEnvironmentVariable("DRIVESOUND") == "1")
{
    for (int i = 0; i < 2; i++)
    {
        window.ToggleDriveSoundForTest();
        Pump(300);
        Task<float> q = window.Runner.InvokeAsync(m => m.GetVolume(CapriceForever.Core.Host.SoundSource.Drive));
        while (!q.IsCompleted)
            Pump(5);
        Console.WriteLine($"Son du lecteur : volume {q.Result}");
    }
}

if (Environment.GetEnvironmentVariable("DISKLED") is string ledShot)
{
    // Gunfright: the status bar while the disk is read
    Task t = window.OpenAndRun(Environment.GetEnvironmentVariable("DISKLED_DSK"));
    while (!t.IsCompleted)
        Pump(10);
    for (int i = 0; i < 400; i++)
    {
        Pump(25);
        if (window.Runner.DiskLed != 0)
        {
            Pump(100);
            window.CaptureRenderedFrame()?.Save(ledShot);
            Console.WriteLine("Voyant : " + window.Runner.DiskLed);
            break;
        }
    }
}

if (Environment.GetEnvironmentVariable("PROFILESMENU") is string profilesRoms)
{
    // Machine > Modèle / Profils > Profils de Caprice Forever (dossier Settings, à côté du dossier Roms): the sub-menu
    // opened keeps its profiles; a CPC+ profile of the folder is chosen
    Pump(1500);
    window.SettingsForTest.RomsDirectory = profilesRoms;
    MenuItem models = window.FindControl<MenuItem>("ModelsMenu");
    models.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.SubmenuOpenedEvent, models));
    MenuItem sub = models.Items.OfType<MenuItem>().LastOrDefault(i => i.Items.Count > 0);
    Console.WriteLine($"Sous-menu : {sub?.Header} ({sub?.Items.Count} profils)");
    sub?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.SubmenuOpenedEvent, sub));
    sub = models.Items.OfType<MenuItem>().LastOrDefault(i => i.Items.Count > 0);
    Console.WriteLine($"Après ouverture : {sub?.Items.Count} profils : " + string.Join(", ", sub?.Items.OfType<MenuItem>().Select(i => $"{i.Header}{(i.IsEnabled ? "" : " (grisé)")}") ?? []));
    MenuItem plus = sub?.Items.OfType<MenuItem>().FirstOrDefault(i => i.Header?.ToString() == "6128 PLUS FR");
    plus?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
    Pump(6000);
    Console.WriteLine($"Machine : {window.ProfileForTest?.Name} plus={window.ProfileForTest?.IsPlus}");
    window.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("PROFILESMENU_SHOT") ?? "/tmp/profiles.png");
}

if (Environment.GetEnvironmentVariable("BIGFOLDER") is string bigFolder)
{
    // Insérer un répertoire with more than 178 KB: the question (ROMDOS D10 or nothing), then from the command line
    Pump(1500);
    string answer = Environment.GetEnvironmentVariable("BIGFOLDER_ANSWER") ?? "0";
    Task t = window.InsertFolderForTest(0, bigFolder);
    Pump(800);
    Window question = window.OwnedWindows.LastOrDefault();
    question?.CaptureRenderedFrame()?.Save(bigFolder + "_question.png");
    Button choice = question?.GetVisualDescendants().OfType<Button>().ElementAtOrDefault(int.Parse(answer));
    Console.WriteLine($"Question : {question?.Title} -> {choice?.Content}");
    choice?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    for (int i = 0; i < 300 && !t.IsCompleted; i++)
        Pump(10);
    Pump(500);
    Console.WriteLine($"Menu : {window.StatusMediaForTest}");
    Task<string> fsInfo = window.Runner.InvokeAsync(m =>
    {
        if (!m.IsDiskInserted(DiskDrive.A))
            return "pas de disquette";
        AmsdosFileSystem fs = m.OpenFileSystem(DiskDrive.A);
        return fs == null ? "illisible" : $"{fs.Format}, {fs.Files.Count} fichiers, {fs.FreeKB} Ko libres";
    });
    while (!fsInfo.IsCompleted)
        Pump(5);
    Console.WriteLine("Lecteur A : " + fsInfo.Result);
    Task r = window.RunFolder(bigFolder);
    for (int i = 0; i < 300 && !r.IsCompleted; i++)
        Pump(10);
    Pump(500);
    fsInfo = window.Runner.InvokeAsync(m =>
    {
        AmsdosFileSystem fs = m.OpenFileSystem(DiskDrive.A);
        return fs == null ? "illisible" : $"{fs.Format}, {fs.Files.Count} fichiers, {fs.FreeKB} Ko libres";
    });
    while (!fsInfo.IsCompleted)
        Pump(5);
    Console.WriteLine($"Ligne de commande : {window.StatusMediaForTest} / {fsInfo.Result} / fenêtres {window.OwnedWindows.Count}");
}

if (Environment.GetEnvironmentVariable("SYMBIFACE2") is string sf2Root)
{
    // Symbiface II (its own machine, a 6128 from the BASIC): the disk is the folder SYMBIFACE2 (emptied, one file put
    // in), the CPC reads the MBR and the file through the IDE, writes a sector of the file (back in the folder of the
    // PC), writes the ROM 6 through the window &FD17 (saved in the file of the ROMs), hides and shows the ROMs of the
    // board (&FD11, ROM 5 seen), reads the clock and uses the RAM C4
    string sf2Disk = Path.Combine(sf2Root, "disk"), sf2Roms = Path.Combine(sf2Root, "roms.bin");
    if (Directory.Exists(sf2Disk))
        Directory.Delete(sf2Disk, true);
    Directory.CreateDirectory(sf2Disk);
    File.WriteAllText(Path.Combine(sf2Disk, "HELLO.TXT"), "Bonjour du PC");
    File.Delete(sf2Roms);
    MachineProfile sf2Profile = MachineProfile.BuiltIn.First(p => p.Name == "CPC 6128 UK").Clone();
    sf2Profile.Symbiface2 = true;
    sf2Profile.Symbiface2Folder = sf2Disk;
    sf2Profile.Symbiface2RomFile = sf2Roms;
    sf2Profile.Symbiface2RomSlots = 1 << 5;
    List<string> sf2Warnings = [];
    using CpcMachine sf2 = new(sf2Profile.CreateSettings(null, sf2Warnings));
    sf2.Start();
    void Sf2Frames(int n)
    {
        for (int i = 0; i < n; i++)
            sf2.RunFrame();
    }
    void Sf2Type(string text)
    {
        sf2.TypeText(text.Replace("\n", "\r"));
        Sf2Frames(20 + text.Length * 3);
    }
    Sf2Frames(150);
    // the data of HELLO.TXT: cluster 3 of the 512 MB disk (the root folder in cluster 2)
    uint sf2Total = 1015 * 16 * 63, sf2Fat = (sf2Total - 2048 - 32 + 1024) / 1025, sf2Lba = 2048 + 32 + 2 * sf2Fat + 8;
    string Lba(uint l) => $"OUT &FD0E,&E0:OUT &FD0D,{(l >> 16) & 255}:OUT &FD0C,{(l >> 8) & 255}:OUT &FD0B,{l & 255}:OUT &FD0A,1";
    Sf2Type("10 " + Lba(0) + ":OUT &FD0F,&20\n15 IF (INP(&FD0F) AND 8)=0 THEN 15\n20 FOR I=0 TO 511:POKE &5000+I,INP(&FD08):NEXT\n"
        + "30 " + Lba(sf2Lba) + ":OUT &FD0F,&20\n35 IF (INP(&FD0F) AND 8)=0 THEN 35\n40 FOR I=0 TO 511:POKE &5200+I,INP(&FD08):NEXT\n"
        + "50 " + Lba(sf2Lba) + ":OUT &FD0F,&30\n55 IF (INP(&FD0F) AND 8)=0 THEN 55\n60 A$=\"ECRIT PAR LE CPC\":FOR I=0 TO 511:C=0:IF I<LEN(A$) THEN C=ASC(MID$(A$,I+1,1))\n65 OUT &FD08,C:NEXT\n"
        + "70 OUT &DF00,6:X=INP(&FD17):POKE &4000,1:POKE &4001,7:FOR I=3 TO 15:POKE &4000+I,I:NEXT:OUT &FD17,0:OUT &DF00,0\n"
        + "80 OUT &FD15,9:POKE &5400,INP(&FD14)\n"
        + "90 OUT &7F00,&C4:POKE &4000,123:OUT &7F00,&C0\nRUN\n");
    Sf2Frames(1500);
    byte Peek(ushort a) => sf2.PeekBlock(0, a);
    string read = new(Enumerable.Range(0, 13).Select(i => (char)Peek((ushort)(0x5200 + i))).ToArray());
    Console.WriteLine($"Symbiface II : MBR {Peek(0x51FE):X2} {Peek(0x51FF):X2} (partition {Peek(0x5000 + 450):X2}), lu par le CPC \"{read}\", "
        + $"année {Peek(0x5400):X2}, RAM C4 {sf2.PeekBlock(1, 0)}");
    Sf2Frames(100);
    sf2.SaveSymbiface2RomsIfModified();
    byte[] sf2Saved = File.Exists(sf2Roms) ? File.ReadAllBytes(sf2Roms) : new byte[6 * 16384 + 4];
    Console.WriteLine($"Symbiface II : HELLO.TXT sur le PC \"{File.ReadAllText(Path.Combine(sf2Disk, "HELLO.TXT"))}\", "
        + $"ROM 6 enregistrée {sf2Saved[6 * 16384]:X2} {sf2Saved[6 * 16384 + 1]:X2} {sf2Saved[6 * 16384 + 3]:X2}");
    unsafe
    {
        bool seen = sf2.NativeCPC->memmap_ROM[5] != null;
        Sf2Type("OUT &FD11,0\n");
        bool hidden = sf2.NativeCPC->memmap_ROM[5] == null;
        Sf2Type("X=INP(&FD11)\n");
        Console.WriteLine($"Symbiface II : ROM 5 vue {seen}, cachée par OUT &FD11 {hidden}, revue par INP &FD11 {sf2.NativeCPC->memmap_ROM[5] != null}");
    }
}

if (Environment.GetEnvironmentVariable("RSF3") is string rsf3Root)
{
    // RSF3 (its own machine, a 6128 from the BASIC): USB stick and SD card in RSF3 (emptied; RSF3_ROM, a ROM of the CPC,
    // put in ROM 5 of the ROM table, e.g. the SF3-RSX of SOS: its |VER and |ROMS shown in RSF3/rsf3.png); the CPC reads
    // the echo, the clock, the MBR of the stick (F51), a file of the stick (F47,10 + F48), writes a byte of ROM 5 (F62,7,
    // written back into the ROM table), uses the 2 MB of RAM (block 1 seen again at &7Axx), connects to a TCP server of the
    // PC (F90) and gets its answer
    string rsf3Usb = Path.Combine(rsf3Root, "usb"), rsf3Sd = Path.Combine(rsf3Root, "sd"), rsf3Bank = Path.Combine(rsf3Sd, "CPC", "ROMTABLE", "BANK000");
    foreach (string d in new[] { rsf3Usb, rsf3Sd })
        if (Directory.Exists(d))
            Directory.Delete(d, true);
    Directory.CreateDirectory(rsf3Usb);
    Directory.CreateDirectory(rsf3Bank);
    File.WriteAllText(Path.Combine(rsf3Usb, "HELLO.TXT"), "Bonjour de la cle USB");
    string rsf3Rom = Environment.GetEnvironmentVariable("RSF3_ROM");
    byte[] rom5 = rsf3Rom != null ? File.ReadAllBytes(rsf3Rom) : [.. Enumerable.Repeat((byte)0xFF, 16384)];
    if (rsf3Rom == null)
        rom5[0] = 0xFF;
    File.WriteAllBytes(Path.Combine(rsf3Bank, "ROM005.BIN"), rom5);
    MachineProfile rsf3Profile = MachineProfile.BuiltIn.First(p => p.Name == "CPC 6128 UK").Clone();
    rsf3Profile.Rsf3 = true;
    rsf3Profile.Rsf3UsbFolder = rsf3Usb;
    rsf3Profile.Rsf3SdFolder = rsf3Sd;
    rsf3Profile.Rsf3Network = true;
    using CpcMachine rsf3 = new(rsf3Profile.CreateSettings(null, []));
    rsf3.Start();
    void Rsf3Frames(int n)
    {
        for (int i = 0; i < n; i++)
            rsf3.RunFrame();
    }
    void Rsf3Type(string text, int extra)
    {
        rsf3.TypeText(text.Replace("\n", "\r"));
        Rsf3Frames(30 + text.Length * 3 + extra);
    }
    Rsf3Frames(200);
    if (rsf3Rom != null)
    {
        Rsf3Type("MODE 2:|VER\n|ROMS\n", 300);
        unsafe
        {
            CapriceForever.Core.Imaging.PngWriter.Save(Path.Combine(rsf3Root, "rsf3.png"), rsf3.ScreenBits, CpcMachine.ScreenWidth, CpcMachine.ScreenHeight, rsf3.ScreenBytesRow);
        }
    }
    System.Net.Sockets.TcpListener echo = new(System.Net.IPAddress.Loopback, 0);
    echo.Start();
    int echoPort = ((System.Net.IPEndPoint)echo.LocalEndpoint).Port;
    new Thread(() =>
    {
        using System.Net.Sockets.TcpClient c = echo.AcceptTcpClient();
        System.Net.Sockets.NetworkStream st = c.GetStream();
        byte[] b = new byte[64];
        int n = st.Read(b);
        st.Write(System.Text.Encoding.ASCII.GetBytes("ECHO:" + System.Text.Encoding.ASCII.GetString(b, 0, n)));
        Thread.Sleep(3000);
    }) { IsBackground = true }.Start();
    Rsf3Type(string.Join("\n",
        "10 OUT &FD4F,234:POKE &9000,INP(&FD4F)",
        "20 OUT &FD41,104:POKE &9001,INP(&FD42):POKE &9002,INP(&FD42):POKE &9003,INP(&FD42)",
        "30 OUT &FD41,1:OUT &FD43,0:OUT &FD43,0:OUT &FD43,0:OUT &FD43,0:OUT &FD43,1:OUT &FD41,51:POKE &9004,INP(&FD41)",
        "35 FOR I=0 TO 511:POKE &9100+I,INP(&FD43):NEXT:POKE &9005,INP(&FD43)",
        "40 OUT &FD41,0:OUT &FD42,10:OUT &FD42,1:A$=\"HELLO.TXT\":FOR I=1 TO LEN(A$):OUT &FD42,ASC(MID$(A$,I,1)):NEXT:OUT &FD41,47",
        "45 POKE &9006,INP(&FD41):OUT &FD41,48:N=INP(&FD42)*256+INP(&FD42):POKE &9007,N:FOR I=0 TO N-1:POKE &9300+I,INP(&FD42):NEXT",
        "50 OUT &FD41,0:OUT &FD42,7:OUT &FD42,5:OUT &FD42,&3F:OUT &FD42,&FF:OUT &FD42,&5A:OUT &FD41,62:POKE &9008,INP(&FD41)",
        "60 OUT &7E00,&C4:POKE &4000,77:OUT &7F00,&C4:POKE &4000,11:OUT &7A00,&C4:POKE &9009,PEEK(&4000):OUT &7F00,&C0",
        "70 OUT &FD41,7:OUT &FD49,13:OUT &FD41,90:S=INP(&FD49)",
        $"75 OUT &FD41,7:OUT &FD49,5:OUT &FD49,127:OUT &FD49,0:OUT &FD49,0:OUT &FD49,1:OUT &FD49,{echoPort >> 8}:OUT &FD49,{echoPort & 255}:OUT &FD49,S:OUT &FD41,90",
        "80 W=INP(&FD4E):IF W=1 THEN 80 ELSE POKE &900B,W:POKE &900C,S",
        "85 OUT &FD41,7:OUT &FD49,8:OUT &FD49,S:OUT &FD49,72:OUT &FD49,73:OUT &FD41,90",
        "RUN", ""), 2000);
    // the answer of the server comes in real time (the emulation runs faster here): read after a moment
    Thread.Sleep(500);
    Rsf3Type(string.Join("\n",
        "OUT &FD41,7:OUT &FD49,18:OUT &FD49,S:OUT &FD41,90:N=INP(&FD49)*256+INP(&FD49):POKE &900A,N",
        "FOR I=0 TO N-1:POKE &9400+I,INP(&FD45+S):NEXT:OUT &FD41,7:OUT &FD49,10:OUT &FD49,S:OUT &FD41,90", ""), 300);
    byte Rp(int a) => rsf3.PeekBlock(0, (ushort)a);
    string Rs(int at, int n) => new(Enumerable.Range(0, n).Select(i => (char)Rp(at + i)).ToArray());
    Console.WriteLine($"RSF3 : écho {Rp(0x9000)}, date {Rp(0x9001):X2}/{Rp(0x9002):X2}/{Rp(0x9003):X2}, F51 {Rp(0x9004)} MBR {Rp(0x9100 + 510):X2} {Rp(0x9100 + 511):X2} fin {Rp(0x9005):X2}");
    Console.WriteLine($"RSF3 : fichier \"{Rs(0x9300, Rp(0x9007))}\" (état {Rp(0x9006)}), F62,7 {Rp(0x9008)}, RAM bloc 1 en &7Axx {Rp(0x9009)}, réseau \"{Rs(0x9400, Rp(0x900A))}\" (canal {Rp(0x900C)}, Wi-Fi {Rp(0x900B)})");
    Rsf3Frames(80);
    byte[] saved = File.ReadAllBytes(Path.Combine(rsf3Bank, "ROM005.BIN"));
    Console.WriteLine($"RSF3 : ROM005.BIN [&3FFF] = {saved[0x3FFF]:X2}");
}

if (Environment.GetEnvironmentVariable("RAR") is string rarFile)
{
    // a .rar archive (RAR=archive): its files listed and read as those of a .zip, then entered as a folder by the M4
    // (|CD on a copy in a card RAR_M4, emptied): its folders, a file read, a change refused (read only)
    IReadOnlyList<(string Name, long Size)> rarList = MediaArchive.List(rarFile);
    byte[] rarFirst = MediaArchive.Read(MediaArchive.Combine(rarFile, rarList[0].Name));
    Console.WriteLine($"RAR : {rarList.Count} fichiers ({string.Join(", ", rarList.Select(e => e.Name))}), {rarList[0].Name} lu : {rarFirst.Length} octets");
    string m4Card = Environment.GetEnvironmentVariable("RAR_M4") ?? Path.Combine(Path.GetTempPath(), "rar_m4");
    if (Directory.Exists(m4Card))
        Directory.Delete(m4Card, true);
    Directory.CreateDirectory(m4Card);
    File.Copy(rarFile, Path.Combine(m4Card, "GAMES.RAR"));
    M4SdCard m4 = new(m4Card);
    bool entered = m4.ChangeDirectory("GAMES.RAR");
    m4.SetDirectoryArguments("");
    List<string> names = [];
    for (byte[] e = m4.ReadDirectory(null); e != null && e.Length > 0 && e[0] != 0; e = m4.ReadDirectory(null))
        names.Add(System.Text.Encoding.Latin1.GetString(e).Replace("\0", "").Trim());
    Console.WriteLine($"RAR M4 : |CD {entered} {m4.CurrentPath}, CAT : {string.Join(" | ", names)}, |ERA : {m4.Erase("X")}");
    m4.Dispose();
}

if (Environment.GetEnvironmentVariable("TYPEDCHARS") is string typedShot)
{
    // Entrées > Utiliser la redéfinition des touches du clavier: the key left of the right SHIFT of a French PC
    // keyboard (PhysicalKey.Slash, "!"), with the redefinition (positional: the / of the CPC) then without ("!"),
    // and the / * - + of the numeric keypad (their sign, with or without it)
    Pump(3000);
    window.Runner.Post(m => m.AutoType(m.AutoTypeStartBasic));     // a CPC+: BASIC from its menu
    Pump(3000);
    void Key(PhysicalKey k, string symbol, KeyModifiers mods = KeyModifiers.None)
    {
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, PhysicalKey = k, KeySymbol = symbol, KeyModifiers = mods, Source = window });
        Pump(120);
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, PhysicalKey = k, KeySymbol = symbol, KeyModifiers = mods, Source = window });
        Pump(120);
    }
    MethodInfo toggle = typeof(MainWindow).GetMethod("OnUseKeyboardMapping", BindingFlags.NonPublic | BindingFlags.Instance);
    Key(PhysicalKey.Slash, "!");
    Key(PhysicalKey.Digit1, "&");
    Key(PhysicalKey.NumPadAdd, "+");                 // with the redefinition too: its sign
    toggle.Invoke(window, new object[] { null, null });
    Key(PhysicalKey.Space, " ");
    Key(PhysicalKey.Slash, "!");
    Key(PhysicalKey.Digit1, "&");
    Key(PhysicalKey.Q, "a");
    Key(PhysicalKey.Semicolon, "M");
    Key(PhysicalKey.Digit2, "\u00E9");
    // the / * - + of the numeric keypad (no CPC key at their place): their sign
    Key(PhysicalKey.NumPadDivide, "/");
    Key(PhysicalKey.NumPadMultiply, "*");
    Key(PhysicalKey.NumPadSubtract, "-");
    Key(PhysicalKey.NumPadAdd, "+");
    Pump(500);
    window.CaptureRenderedFrame()?.Save(typedShot);
    toggle.Invoke(window, new object[] { null, null });
    Console.WriteLine("Redéfinition remise : " + window.FindControl<MenuItem>("UseKeyboardMappingItem").IsChecked);
}

if (Environment.GetEnvironmentVariable("ROMDOSD10") is string d10Disk)
{
    // a new ROMDOS D10 disk (read by ParaDOS) in drive A, a file written on it, then Outils > Fichiers
    Task<string> t = window.NewDisk(d10Disk, CapriceForever.Core.Disk.BlankDiskFormat.RomdosD10, CapriceForever.Core.Host.DiskDrive.A);
    while (!t.IsCompleted)
        Pump(10);
    Task<string> w = window.Runner.InvokeAsync(m =>
    {
        CapriceForever.Core.Disk.AmsdosFileSystem fs = m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A);
        fs.Write(0, "BIG", "BIN", new byte[50000]);
        fs.Write(0, "HELLO", "BAS", System.Text.Encoding.ASCII.GetBytes("10 PRINT\r\n\u001A"));
        return $"{fs.Format}, {fs.Files.Count} fichiers, {fs.FreeKB} Ko libres";
    });
    while (!w.IsCompleted)
        Pump(5);
    Console.WriteLine($"D10 ({new System.IO.FileInfo(d10Disk).Length} octets) : {w.Result}");
    FilesWindow fw = window.OpenFiles();
    Pump(1000);
    fw.SelectFile(0);
    Pump(400);
    Console.WriteLine("Fichiers : " + string.Join(" | ", fw.FileLines));
    fw.CaptureRenderedFrame()?.Save(d10Disk + "_fichiers.png");
    // a click on a sector of the map: the window Disquette opens on it (column 5: track 2, side 1; line 3: ID + 3)
    fw.ClickSectorForTest(5, 3);
    Pump(1500);
    Console.WriteLine($"Disquette : {window.OpenDiskViewer().TrackLineForTest} / {window.OpenDiskViewer().SectorLinesForTest.ElementAtOrDefault(window.OpenDiskViewer().SectorLineForTest)}");
    fw.ClickSectorForTest(0, 8);
    Pump(800);
    Console.WriteLine($"Disquette : {window.OpenDiskViewer().TrackLineForTest} / {window.OpenDiskViewer().SectorLinesForTest.ElementAtOrDefault(window.OpenDiskViewer().SectorLineForTest)}");
    MethodInfo ask = typeof(CapriceForever.Desktop.Views.MainWindow).GetMethod("AskNewDiskFormat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    ask.Invoke(window, new object[] { CapriceForever.Core.Host.DiskDrive.B });
    Pump(500);
    window.OwnedWindows.Last().CaptureRenderedFrame()?.Save(d10Disk + "_format.png");
}

if (Environment.GetEnvironmentVariable("NEWDISK") is string newDisk)
{
    // a new SYSTEM disk, put into the first empty drive
    Task<int> e1 = window.Runner.InvokeAsync(m =>
    {
        m.EjectDisk(CapriceForever.Core.Host.DiskDrive.A);
        m.EjectDisk(CapriceForever.Core.Host.DiskDrive.B);
        return 0;
    });
    while (!e1.IsCompleted)
        Pump(5);
    Task<string> t = window.NewDisk(newDisk, CapriceForever.Core.Disk.BlankDiskFormat.System, CapriceForever.Core.Host.DiskDrive.A);
    while (!t.IsCompleted)
        Pump(10);
    Task<string> q = window.Runner.InvokeAsync(m => $"{m.GetDiskName(CapriceForever.Core.Host.DiskDrive.A)} : {m.GetDiskInfo(CapriceForever.Core.Host.DiskDrive.A)?.Format}");
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine($"Nouvelle disquette ({new System.IO.FileInfo(newDisk).Length} octets) dans A: {q.Result}");
    // the popup of the format, for a look
    MethodInfo ask = typeof(CapriceForever.Desktop.Views.MainWindow).GetMethod("AskNewDiskFormat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    ask.Invoke(window, new object[] { CapriceForever.Core.Host.DiskDrive.B });
    Pump(500);
    Window popup = window.OwnedWindows.Last();
    popup.CaptureRenderedFrame()?.Save(newDisk + ".png");
    popup.Close();
    Pump(100);
}

if (Environment.GetEnvironmentVariable("SWAP") is string swapDsk)
{
    // Gunfright in A, B empty, a byte changed (disk modified); swap, then swap again
    Task t = window.OpenAndRun(swapDsk);
    while (!t.IsCompleted)
        Pump(10);
    Task<int> e = window.Runner.InvokeAsync(m =>
    {
        m.EjectDisk(CapriceForever.Core.Host.DiskDrive.B);
        m.WriteDiskSectorByte(CapriceForever.Core.Host.DiskDrive.A, 0, 0, 0, 1, (byte)'Z');
        return 0;
    });
    while (!e.IsCompleted)
        Pump(5);
    string State()
    {
        Task<string> q = window.Runner.InvokeAsync(m => $"A=[{m.GetDiskName(CapriceForever.Core.Host.DiskDrive.A)} modifiée {m.IsDiskModified(CapriceForever.Core.Host.DiskDrive.A)}] B=[{m.GetDiskName(CapriceForever.Core.Host.DiskDrive.B)} modifiée {m.IsDiskModified(CapriceForever.Core.Host.DiskDrive.B)} octet {(m.IsDiskInserted(CapriceForever.Core.Host.DiskDrive.B) ? (char)m.ReadDiskSector(CapriceForever.Core.Host.DiskDrive.B, 0, 0, 0)[1] : '-')}]");
        while (!q.IsCompleted)
            Pump(5);
        return q.Result;
    }
    Console.WriteLine("Avant : " + State());
    Task s1 = window.SwapDisks();
    while (!s1.IsCompleted)
        Pump(10);
    Console.WriteLine("Inversées : " + State());
    s1 = window.SwapDisks();
    while (!s1.IsCompleted)
        Pump(10);
    Console.WriteLine("Encore : " + State());
}

if (Environment.GetEnvironmentVariable("MACHMENU") is string machShot)
{
    // Machine menu, French: is the last header (no shortcut) cut?
    CapriceForever.Core.Localization.Lang.Load("fr");
    Pump(300);
    MenuItem menu = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.MenuItem>().First(x => x.Header is string h && h.Contains("Machine"));
    menu.Open();
    Pump(600);
    foreach (MenuItem it in menu.Items.OfType<Avalonia.Controls.MenuItem>())
    {
        List<TextBlock> tbs = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(it).OfType<Avalonia.Controls.TextBlock>().ToList();
        foreach (TextBlock tb in tbs)
            Console.WriteLine($"{it.Header} | '{tb.Text}' desired {tb.DesiredSize.Width:0.0} bounds {tb.Bounds.Width:0.0} item {it.Bounds.Width:0.0}");
        foreach (ContentPresenter cp in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(it).OfType<Avalonia.Controls.Presenters.ContentPresenter>())
            Console.WriteLine($"   presenter {cp.Name} margin {cp.Margin} bounds {cp.Bounds.Width:0.0}");
    }
    {
        MenuItem last = menu.Items.OfType<Avalonia.Controls.MenuItem>().Last();
        TextBlock probe = new() { Text = (string)last.Header };
        TextBlock tb0 = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(last).OfType<Avalonia.Controls.TextBlock>().First();
        probe.FontSize = tb0.FontSize;
        probe.FontFamily = tb0.FontFamily;
        probe.Measure(Avalonia.Size.Infinity);
        Console.WriteLine($"natural width {probe.DesiredSize.Width:0.0}");
        Avalonia.Visual v = last;
        while (v != null)
        {
            if (v is Avalonia.Layout.Layoutable l && !double.IsInfinity(l.MaxWidth))
                Console.WriteLine($"  MaxWidth {l.MaxWidth} on {l.GetType().Name} {l.Name}");
            v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v);
        }
    }
    window.CaptureRenderedFrame()?.Save(machShot);
    menu.Close();
}

if (Environment.GetEnvironmentVariable("HACKER") is string hackerShot)
{
    // Le Hacker: a program in memory, the red button (End), the Hacker shows; the memory is kept; F5: BASIC
    MachineProfile ph = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    ph.Hacker = true;
    ph.HackerROM = Environment.GetEnvironmentVariable("HACKER_ROM");
    Task<bool> aph = window.ApplyProfile(ph);
    while (!aph.IsCompleted)
        Pump(10);
    Pump(2500);
    window.Runner.Post(m => m.AutoType("10 PRINT \"HACKER TEST\"\rPOKE &4000,&AB:POKE &4001,&CD\r"));
    for (int i = 0; i < 100; i++)
    {
        Pump(200);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsAutoTyping);
        while (!q.IsCompleted)
            Pump(5);
        if (!q.Result)
            break;
    }
    Pump(1000);
    window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
    window.KeyRelease(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
    Pump(3000);
    Task<(bool HackerOn, byte, byte, byte)> r = window.Runner.InvokeAsync(m => (m.HackerOn, m.PeekRam(0x4000), m.PeekRam(0x4001), m.PeekRam(0x170)));
    while (!r.IsCompleted)
        Pump(5);
    Console.WriteLine($"Hacker : actif {r.Result.Item1}, &4000 = &{r.Result.Item2:X2} &{r.Result.Item3:X2}, programme BASIC &170 = &{r.Result.Item4:X2}");
    window.CaptureRenderedFrame()?.Save(hackerShot);
    // its BASIC command: the BASIC of the CPC (ROM 1, empty), with the program still there
    window.Runner.Post(m => m.AutoType("BASIC\r"));
    for (int i = 0; i < 50; i++)
    {
        Pump(200);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsAutoTyping);
        while (!q.IsCompleted)
            Pump(5);
        if (!q.Result)
            break;
    }
    Pump(2500);
    window.Runner.Post(m => m.AutoType("LIST\r"));
    for (int i = 0; i < 50; i++)
    {
        Pump(200);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsAutoTyping);
        while (!q.IsCompleted)
            Pump(5);
        if (!q.Result)
            break;
    }
    Pump(1000);
    window.CaptureRenderedFrame()?.Save(hackerShot.Replace(".png", "_basic.png"));
    window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
    window.KeyRelease(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
    Pump(3000);
    Task<bool> r2 = window.Runner.InvokeAsync(m => m.HackerOn);
    while (!r2.IsCompleted)
        Pump(5);
    Console.WriteLine($"Après F5 : actif {r2.Result}");
    window.CaptureRenderedFrame()?.Save(hackerShot.Replace(".png", "_f5.png"));
}

if (Environment.GetEnvironmentVariable("NETPLAY") is string netRole)
{
    // a network game between two processes of this test (NETPLAY=host and NETPLAY=guest, same NETPLAY_PORT):
    // Double Dragon, the host at the joystick (keyboard as joystick: arrows, Ctrl), the guest with A Q O P SPACE
    int port = int.Parse(Environment.GetEnvironmentVariable("NETPLAY_PORT") ?? "16129");
    string netShot = Environment.GetEnvironmentVariable("NETPLAY_SHOT") ?? "/tmp/net.png";
    bool host = netRole == "host";
    void Key1(Key k, PhysicalKey pk, int ms = 120)
    {
        window.KeyPress(k, RawInputModifiers.None, pk, null);
        Pump(ms);
        window.KeyRelease(k, RawInputModifiers.None, pk, null);
    }
    long Frame() => window.NetLinkForTest?.Frame ?? -1;
    void At(long frame)
    {
        while (Frame() < frame && window.InNetGame)
            Pump(20);
    }
    if (host)
    {
        MachineProfile pn = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name == "CPC 6128 FR").Clone();
        Task<bool> apn = window.ApplyProfile(pn);
        while (!apn.IsCompleted)
            Pump(10);
        Pump(2500);
        Task<int> ins = window.Runner.InvokeAsync(m =>
        {
            m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("NETPLAY_DSK")), "doubdrae.dsk");
            return 0;
        });
        while (!ins.IsCompleted)
            Pump(5);
        Pump(500);
        Console.WriteLine("Hôte : en attente...");
        Task h = window.HostNetGameForTest(port);
        while (!h.IsCompleted)
            Pump(10);
    }
    else
    {
        Pump(3000);
        Task j = window.JoinNetGameForTest("127.0.0.1", port);
        while (!j.IsCompleted)
            Pump(10);
    }
    Console.WriteLine($"{netRole} : en jeu avec {window.NetLinkForTest?.PeerAddress}");
    Random rnd = new(host ? 1 : 2);
    if (host)
    {
        At(10);
        window.Runner.Post(m => m.AutoType("run\"double\"\r"));
        foreach ((int f, char k) in new[] { (1150, ' '), (1250, ' '), (1350, 'n'), (1450, 'n'), (1550, '1'), (2650, ' ') })
        {
            At(f);
            if (k == ' ')
                Key1(Key.Space, PhysicalKey.Space);
            else if (k == 'n')
                Key1(Key.N, PhysicalKey.N);
            else
                Key1(Key.D1, PhysicalKey.Digit1);
        }
        At(3400);
        window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        window.KeyRelease(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        (Key, PhysicalKey)[] dirs = [(Key.Up, PhysicalKey.ArrowUp), (Key.Down, PhysicalKey.ArrowDown), (Key.Left, PhysicalKey.ArrowLeft), (Key.Right, PhysicalKey.ArrowRight), (Key.LeftCtrl, PhysicalKey.ControlLeft)];
        bool fast = false;
        while (Frame() < 5000 && window.InNetGame)
        {
            (Key k, PhysicalKey pk) = dirs[rnd.Next(dirs.Length)];
            Key1(k, pk, 160);
            // the speed of the host goes to the guest
            if (!fast && Frame() >= 4500)
            {
                window.SetSpeed(150);
                fast = true;
            }
        }
        window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        window.KeyRelease(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
        // F9 (maximum speed) refused; a restart of the machine (as a cartridge or a snapshot): sent again to the guest
        window.KeyPress(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null);
        window.KeyRelease(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null);
        Pump(300);
        Console.WriteLine($"host : F9 -> turbo {window.Runner.Turbo}, fenêtres {window.OwnedWindows.Count}");
        foreach (Window w in window.OwnedWindows.ToList())
            w.Close();
        Pump(200);
        Task<bool> ap = window.ApplyProfile(window.ProfileForTest.Clone());
        while (!ap.IsCompleted)
            Pump(10);
        Console.WriteLine($"host : machine relancée, renvoyée ({ap.Result})");
    }
    else
    {
        At(3400);
        Key1(Key.D2, PhysicalKey.Digit2);
        // the keys A Q O P of a French keyboard: the places Q A O P of a PC keyboard (QWERTY names)
        (Key, PhysicalKey)[] keys = [(Key.Q, PhysicalKey.Q), (Key.A, PhysicalKey.A), (Key.O, PhysicalKey.O), (Key.P, PhysicalKey.P), (Key.Space, PhysicalKey.Space)];
        while (Frame() < 4990 && window.InNetGame)
        {
            (Key k, PhysicalKey pk) = keys[rnd.Next(keys.Length)];
            Key1(k, pk, 140);
        }
        Console.WriteLine($"guest : vitesse {window.Runner.SpeedFactor * 100:F0} %");
    }
    // the machine of the host again: the frames count from 0
    while (Frame() > 1000 && window.InNetGame)
        Pump(20);
    Console.WriteLine($"{netRole} : nouvelle partie à l'image {Frame()}");
    At(800);
    Task<ulong> hh = window.Runner.InvokeAsync(m => m.StateHash());
    while (!hh.IsCompleted)
        Pump(5);
    Console.WriteLine($"{netRole} : image {Frame()}, désynchronisé à {window.NetLinkForTest?.DesyncFrame}, empreinte {hh.Result:X16}");
    window.CaptureRenderedFrame()?.Save(netShot);
    if (host)
    {
        Pump(3000);
        window.LeaveNetGame();
        Pump(500);
    }
    else
    {
        for (int i = 0; i < 300 && window.InNetGame; i++)
            Pump(50);
        Console.WriteLine($"guest : partie finie {!window.InNetGame}, vitesse {window.Runner.SpeedFactor * 100:F0} %");
    }
}

if (Environment.GetEnvironmentVariable("NETREMAP") is string netRemapShot)
{
    // Réseau > Remapper les touches envoyées: the joystick of the second player of Double Dragon (French CPC)
    MachineProfile pn = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name == "CPC 6128 FR").Clone();
    Task<bool> apn = window.ApplyProfile(pn);
    while (!apn.IsCompleted)
        Pump(10);
    Pump(1500);
    List<NetKeyRemap> before = window.SettingsForTest.NetRemap;
    window.SettingsForTest.NetRemap = null;
    CapriceForever.Desktop.Views.NetRemapWindow remapDlg = null;
    Task open = window.OpenNetRemap(d => remapDlg = d);
    while (remapDlg == null)
        Pump(20);
    Pump(500);
    remapDlg.CaptureRenderedFrame()?.Save(netRemapShot.Replace(".png", "_vide.png"));
    byte M(int line, int bit) => (byte)(line << 4 | bit);
    remapDlg.PressForTest(0, false, M(8, 3));   // A
    remapDlg.PressForTest(1, false, M(8, 5));   // Q
    remapDlg.PressForTest(2, false, M(4, 2));   // O
    remapDlg.PressForTest(3, false, M(3, 3));   // P
    remapDlg.PressForTest(4, false, M(5, 7));   // ESPACE
    remapDlg.AddRowForTest();
    remapDlg.PressForTest(6, true, M(2, 2));    // RETURN -> 2
    remapDlg.PressForTest(6, false, M(8, 1));
    // a real click on the box of fire 2, then SPACE: it goes to the box (and does not click a button)
    Button toFire2 = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(remapDlg).OfType<Avalonia.Controls.Button>()
        .Where(b => Avalonia.Controls.Grid.GetColumn(b) == 2 && Avalonia.Controls.Grid.GetRow(b) == 5).First();
    toFire2.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    Pump(200);
    Console.WriteLine($"Case tir 2 : {toFire2.Content}");
    remapDlg.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
    remapDlg.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
    Pump(300);
    Console.WriteLine($"Case tir 2 : {toFire2.Content}, fenêtre ouverte {remapDlg.IsVisible}");
    // a gamepad seen by the machine while a box waits (here a key pressed on the CPC: line 6 = joystick 1)
    remapDlg.AddRowForTest();
    Button from8 = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(remapDlg).OfType<Avalonia.Controls.Button>()
        .First(b => Avalonia.Controls.Grid.GetColumn(b) == 0 && Avalonia.Controls.Grid.GetRow(b) == 7);
    from8.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    Pump(300);
    window.Runner.Post(m => m.PressMatrixKey(6 << 4 | 0));
    Pump(400);
    window.Runner.Post(m => m.ReleaseMatrixKey(6 << 4 | 0));
    Console.WriteLine($"Manette vue : {from8.Content}");
    remapDlg.CaptureRenderedFrame()?.Save(netRemapShot);
    remapDlg.OkForTest();
    while (!open.IsCompleted)
        Pump(20);
    List<NetKeyRemap> saved = window.SettingsForTest.NetRemap;
    Console.WriteLine("Remappage : " + string.Join(", ", saved.Select(l => $"{l.From:X2}>{(l.To < 0 ? "-" : l.To.ToString("X2"))}")));
    // in the machine: the up of the joystick is sent as A
    Task<int> t = window.Runner.InvokeAsync(m =>
    {
        m.SetNetRemap(CapriceForever.Desktop.Views.NetRemapWindow.Active(saved));
        return 0;
    });
    while (!t.IsCompleted)
        Pump(5);
    window.SettingsForTest.NetRemap = before;
}

if (Environment.GetEnvironmentVariable("THEME") is string themeDir)
{
    // Fichier > Préférences > Thème: the colours change at once, a theme saved in Themes, chosen again, kept
    Directory.CreateDirectory(themeDir);
    string beforeTheme = window.SettingsForTest.Theme;
    ThemeColours beforeColours = window.SettingsForTest.ThemeColors;
    typeof(MainWindow).GetMethod("OnPreferences", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
        .Invoke(window, new object[] { null, null });
    Pump(800);
    PreferencesWindow prefs = window.OwnedWindows.OfType<CapriceForever.Desktop.Views.PreferencesWindow>().Last();
    prefs.CaptureRenderedFrame()?.Save(Path.Combine(themeDir, "1_defaut.png"));
    // a theme "Bleu CPC": the colours of the CPC at power-on
    prefs.SetColourForTest("Background", Avalonia.Media.Color.Parse("#000080"));
    prefs.SetColourForTest("Controls", Avalonia.Media.Color.Parse("#0000FF"));
    prefs.SetColourForTest("Text", Avalonia.Media.Color.Parse("#FFFF80"));
    prefs.SetColourForTest("Accent", Avalonia.Media.Color.Parse("#00FFFF"));
    Pump(500);
    prefs.CaptureRenderedFrame()?.Save(Path.Combine(themeDir, "2_bleu.png"));
    window.CaptureRenderedFrame()?.Save(Path.Combine(themeDir, "2_bleu_main.png"));
    prefs.SaveThemeForTest("Bleu CPC");
    Console.WriteLine($"Enregistrer : {prefs.ThemeStatusForTest}, fichier {File.Exists(Path.Combine(AppTheme.Folder, "Bleu CPC.ini"))}");
    prefs.SaveThemeForTest("defaut");
    Console.WriteLine($"Enregistrer sous Defaut : {prefs.ThemeStatusForTest}");
    // the colour picker
    ColorPickWindow pick = new("Fond", Avalonia.Media.Color.Parse("#000080"));
    _ = pick.ShowDialog(prefs);
    Pump(500);
    pick.CaptureRenderedFrame()?.Save(Path.Combine(themeDir, "3_couleur.png"));
    pick.Close();
    Pump(200);
    // back to Defaut, then Bleu CPC chosen again (read from its file)
    prefs.ChooseThemeForTest("Defaut");
    Pump(400);
    prefs.CaptureRenderedFrame()?.Save(Path.Combine(themeDir, "4_retour_defaut.png"));
    prefs.ChooseThemeForTest("Bleu CPC");
    Pump(400);
    // "Couleur accent" for the menus and the text, then unticked for the text (the accent colour kept)
    prefs.SetSystemForTest("Controls", true);
    prefs.SetSystemForTest("Text", true);
    Pump(1500);
    prefs.CaptureRenderedFrame()?.Save(Path.Combine(themeDir, "4b_systeme.png"));
    Console.WriteLine($"Courant : menus {AppTheme.Current.Effective("Controls")}, texte {AppTheme.Current.Effective("Text")}, fenêtre {prefs.Background} {(prefs.Background as Avalonia.Media.ISolidColorBrush)?.Color}, texte fenêtre {(prefs.Foreground as Avalonia.Media.ISolidColorBrush)?.Color}");
    prefs.SetSystemForTest("Text", false);
    Pump(300);
    prefs.SaveThemeForTest("Bleu CPC");
    Console.WriteLine("Fichier Bleu CPC.ini : " + string.Join(" | ", File.ReadAllLines(Path.Combine(AppTheme.Folder, "Bleu CPC.ini")).Where(l => l.Contains('=') && !l.StartsWith(";"))));
    prefs.OkForTest();
    Pump(500);
    AppSettings st = window.SettingsForTest;
    Console.WriteLine($"Préférences : thème {st.Theme}, fond {st.ThemeColors?.Background}, menus {st.ThemeColors?.Controls}, texte {st.ThemeColors?.Text}, accent {st.ThemeColors?.Accent}");
    Console.WriteLine("Thèmes : " + string.Join(", ", AppTheme.List()));
    // a menu open with the theme
    MenuItem fileMenu = (Avalonia.Controls.MenuItem)Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Menu>(window, "MainMenu").Items[0];
    fileMenu.IsSubMenuOpen = true;
    Pump(300);
    window.CaptureRenderedFrame()?.Save(Path.Combine(themeDir, "5_menu.png"));
    fileMenu.IsSubMenuOpen = false;
    // back as before
    st.Theme = beforeTheme;
    st.ThemeColors = beforeColours;
    AppTheme.FromSettings(st).Apply();
    File.Delete(Path.Combine(AppTheme.Folder, "Bleu CPC.ini"));
}

if (Environment.GetEnvironmentVariable("UPDATE") is string updateDir)
{
    // Aide > Vérifier les mises à jour (Updater.cs)
    string[] assets = ["CapriceForever-1.6-win-x64.zip", "CapriceForever-1.6-win-arm64.zip", "CapriceForever-1.6-linux-x64.tar.gz",
        "CapriceForever-1.6-linux-arm64.tar.gz", "CapriceForever-1.6-android.apk", "CapriceForever-1.6-macos-arm64.zip", "CapriceForever-1.6-ios.ipa"];
    foreach ((string sys, string arch) in new[] { ("win", "x64"), ("win", "arm"), ("linux", "x64"), ("linux", "arm") })
        Console.WriteLine($"Paquet {sys}-{arch} : {Updater.ChooseAsset(assets, sys, arch)}");
    Console.WriteLine($"Versions : v1.5 = 1.5.0 {Updater.ParseVersion("v1.5") == Updater.ParseVersion("1.5.0")}, v1.10 > v1.9 {Updater.ParseVersion("v1.10") > Updater.ParseVersion("v1.9")}, en cours {Updater.CurrentVersion}");
    // an installation into a copy of the program: a package with a folder, a new file, a changed file
    if (Directory.Exists(updateDir))
        Directory.Delete(updateDir, true);
    string app = Path.Combine(updateDir, "app"), pkg = Path.Combine(updateDir, "pkg", "CapriceForever-9.9-linux-x64");
    Directory.CreateDirectory(app);
    Directory.CreateDirectory(Path.Combine(app, "Snap"));
    File.WriteAllText(Path.Combine(app, "CapriceForever"), "old program");
    if (!OperatingSystem.IsWindows())
        File.SetUnixFileMode(Path.Combine(app, "CapriceForever"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    File.WriteAllText(Path.Combine(app, "lib.so"), "old lib");
    File.WriteAllText(Path.Combine(app, "Snap", "mine.sna"), "user file");
    Directory.CreateDirectory(Path.Combine(pkg, "languages"));
    File.WriteAllText(Path.Combine(pkg, "CapriceForever"), "new program");
    File.WriteAllText(Path.Combine(pkg, "lib.so"), "new lib");
    File.WriteAllText(Path.Combine(pkg, "languages", "fr.ini"), "new language");
    string tgz = Path.Combine(updateDir, "CapriceForever-9.9-linux-x64.tar.gz");
    using (FileStream fs = File.Create(tgz))
    using (GZipStream gz = new(fs, System.IO.Compression.CompressionLevel.Fastest))
        System.Formats.Tar.TarFile.CreateFromDirectory(Path.Combine(updateDir, "pkg"), gz, false);
    string root = Updater.Extract(tgz, "CapriceForever");
    int n = Updater.Install(root, app);
    string Read(string f) => File.Exists(Path.Combine(app, f)) ? File.ReadAllText(Path.Combine(app, f)) : "(absent)";
    Console.WriteLine($"Installés : {n} ; programme \"{Read("CapriceForever")}\" exécutable {OperatingSystem.IsWindows() || (File.GetUnixFileMode(Path.Combine(app, "CapriceForever")) & UnixFileMode.UserExecute) != 0}, lib \"{Read("lib.so")}\", langue \"{Read("languages/fr.ini")}\", snapshot de l'utilisateur \"{Read("Snap/mine.sna")}\"");
    Console.WriteLine("Anciens : " + string.Join(", ", Directory.GetFiles(app, "*.old-update*", SearchOption.AllDirectories).Select(Path.GetFileName)));
    Updater.DeleteOldFiles(app);
    Console.WriteLine("Après nettoyage : " + string.Join(", ", Directory.GetFiles(app, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(app, f))));
    // an error in the middle (a folder where a file must go): all back as before
    File.WriteAllText(Path.Combine(root, "lib.so"), "newer lib");
    Directory.CreateDirectory(Path.Combine(root, "zz"));
    File.WriteAllText(Path.Combine(root, "zz", "f"), "x");
    Directory.CreateDirectory(Path.Combine(app, "zz", "f"));
    try
    {
        Updater.Install(root, app);
        Console.WriteLine("Erreur attendue : non");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Erreur : {ex.GetType().Name} ; lib \"{Read("lib.so")}\", anciens {Directory.GetFiles(app, "*.old-update*", SearchOption.AllDirectories).Length}");
    }
    // the real search on GitHub
    try
    {
        Task<Updater.Release> t = Updater.FindLatestAsync(CancellationToken.None);
        while (!t.IsCompleted)
            Pump(50);
        Updater.Release r = t.Result;
        Console.WriteLine($"GitHub : {r.Tag} ({r.Version}), page {r.PageUrl}, paquet {r.AssetName} {r.AssetUrl}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"GitHub : {ex.GetBaseException().GetType().Name} {ex.GetBaseException().Message}");
    }
    // CAPRICEFOREVER_UPDATE_TEST (a local server in place of GitHub) and UPDATE_APP (a copy of the program):
    // search, download, installation
    if (Environment.GetEnvironmentVariable("UPDATE_APP") is string updateApp)
    {
        Task<Updater.Release> t = Updater.FindLatestAsync(CancellationToken.None);
        while (!t.IsCompleted)
            Pump(20);
        Updater.Release r = t.Result;
        Console.WriteLine($"Serveur : {r.Tag} ({r.Version} > {Updater.CurrentVersion} : {r.Version > Updater.CurrentVersion}), paquet {r.AssetName}");
        long seen = 0;
        Task<string> d = Updater.DownloadAsync(r, new Progress<(long Done, long Total)>(p => seen = p.Done), CancellationToken.None);
        while (!d.IsCompleted)
            Pump(20);
        Pump(100);
        Console.WriteLine($"Téléchargé : {new FileInfo(d.Result).Length / 1024} Ko (progression {seen / 1024} Ko)");
        string newRoot = Updater.Extract(d.Result, "CapriceForever");
        int count = Updater.Install(newRoot, updateApp);
        Updater.DeleteDownload(d.Result);
        Console.WriteLine($"Installés : {count}, marqueur {File.Exists(Path.Combine(updateApp, "NOUVELLE_VERSION.txt"))}, anciens {Directory.GetFiles(updateApp, "*.old-update*", SearchOption.AllDirectories).Length}, téléchargement effacé {!Directory.Exists(Path.GetDirectoryName(d.Result))}");
    }

    // the item of the menu, and the search from the menu (its answer)
    window.CheckUpdatesForTest();
    Task tu = window.CheckUpdates();
    for (int i = 0; i < 400 && window.OwnedWindows.Count == 0; i++)
        Pump(25);
    for (int i = 0; i < 600 && window.OwnedWindows.Count > 0 && window.OwnedWindows.Last().Title == CapriceForever.Core.Localization.Lang.T("Update.Title") && window.OwnedWindows.Last().Content is Avalonia.Controls.StackPanel sp && sp.Children.OfType<Avalonia.Controls.ProgressBar>().Any(); i++)
        Pump(50);
    Pump(500);
    if (window.OwnedWindows.Count > 0)
        window.OwnedWindows.Last().CaptureRenderedFrame()?.Save(Path.Combine(updateDir, "reponse.png"));
    foreach (Window w in window.OwnedWindows.ToList())
        w.Close();
    Pump(300);
}

if (Environment.GetEnvironmentVariable("STATUSBAR") is string sbDir)
{
    // Affichage > Voir la barre d'état: hidden, then shown again (kept in the settings)
    Directory.CreateDirectory(sbDir);
    MethodInfo onStatus = typeof(MainWindow).GetMethod("OnShowStatusBar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    Border bar = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Border>(window, "StatusBar");
    Pump(1500);
    onStatus.Invoke(window, new object[] { null, null });
    Pump(500);
    Console.WriteLine($"Cachée : visible {bar.IsVisible}, réglage {window.SettingsForTest.ShowStatusBar}");
    window.CaptureRenderedFrame()?.Save(Path.Combine(sbDir, "1_sans_barre.png"));
    onStatus.Invoke(window, new object[] { null, null });
    Pump(500);
    Console.WriteLine($"Remise : visible {bar.IsVisible}, réglage {window.SettingsForTest.ShowStatusBar}");
}

if (Environment.GetEnvironmentVariable("SOUNDCLICK") != null)
{
    // a click on "Actif" / "Coupé" in the status bar (OpenAL Soft with ALSOFT_DRIVERS=null: a sound output exists)
    TextBlock audio = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.TextBlock>(window, "StatusAudio");
    Pump(1500);
    Avalonia.Point Centre() => audio.TranslatePoint(new Avalonia.Point(audio.Bounds.Width / 2, audio.Bounds.Height / 2), window) ?? default;
    for (int i = 0; i < 3; i++)
    {
        Console.WriteLine($"Avant le clic {i + 1} : « {audio.Text} », coupé {window.SettingsForTest.Muted}");
        window.MouseDown(Centre(), Avalonia.Input.MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(Centre(), Avalonia.Input.MouseButton.Left, RawInputModifiers.None);
        Pump(400);
    }
    Console.WriteLine($"Après : « {audio.Text} », coupé {window.SettingsForTest.Muted}, infobulle « {Avalonia.Controls.ToolTip.GetTip(audio)} »");
    // right button: Son > Mixage (the sound unchanged)
    window.MouseDown(Centre(), Avalonia.Input.MouseButton.Right, RawInputModifiers.None);
    window.MouseUp(Centre(), Avalonia.Input.MouseButton.Right, RawInputModifiers.None);
    Pump(800);
    Window mixer = window.OwnedWindows.LastOrDefault();
    Console.WriteLine($"Clic droit : fenêtre « {mixer?.Title} », coupé {window.SettingsForTest.Muted}");
    mixer?.Close();
    // a click on the speed: the menu of Machine > Vitesse, 150 % chosen in it
    TextBlock speed = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.TextBlock>(window, "StatusSpeed");
    Point sc = speed.TranslatePoint(new Avalonia.Point(speed.Bounds.Width / 2, speed.Bounds.Height / 2), window) ?? default;
    window.MouseDown(sc, Avalonia.Input.MouseButton.Left, RawInputModifiers.None);
    window.MouseUp(sc, Avalonia.Input.MouseButton.Left, RawInputModifiers.None);
    Pump(600);
    ContextMenu spMenu = window.StatusSpeedMenuForTest;
    Console.WriteLine($"Menu vitesse : ouvert {spMenu?.IsOpen}, " + string.Join(" | ", spMenu.Items.Select(x => x is Avalonia.Controls.MenuItem mi ? $"{mi.Header}{(mi.IsChecked ? " *" : "")}" : "---")));
    window.CaptureRenderedFrame()?.Save("/tmp/menu_vitesse.png");
    MenuItem item150 = spMenu.Items.OfType<Avalonia.Controls.MenuItem>().First(mi => (mi.Header as string) == "150 %");
    item150.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
    spMenu.Close();
    Pump(500);
    Console.WriteLine($"Après 150 % : réglage {window.SettingsForTest.SpeedPercent}, barre « {speed.Text} »");
    window.SetSpeed(100);
    // Power: a reset (F5). Something typed first, gone after the reset
    Task<int> typed = window.Runner.InvokeAsync(m =>
    {
        m.AutoType("print \"avant le reset\"\n");
        return 0;
    });
    while (!typed.IsCompleted)
        Pump(5);
    Pump(4000);
    window.CaptureRenderedFrame()?.Save("/tmp/power_1_avant.png");
    Button power = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(window, "PowerButton");
    Point pc = power.TranslatePoint(new Avalonia.Point(power.Bounds.Width / 2, power.Bounds.Height / 2), window) ?? default;
    window.MouseDown(pc, Avalonia.Input.MouseButton.Left, RawInputModifiers.None);
    window.MouseUp(pc, Avalonia.Input.MouseButton.Left, RawInputModifiers.None);
    Pump(2500);
    window.CaptureRenderedFrame()?.Save("/tmp/power_2_apres.png");
    Console.WriteLine($"Power : bouton à x={pc.X:F0}, « {audio.Text} » à x={Centre().X:F0}, infobulle « {Avalonia.Controls.ToolTip.GetTip(power)} »");
}

if (Environment.GetEnvironmentVariable("CATALOG") is string catDir)
{
    // Disquettes > Lecteur B > Insérer, cataloguer et lancer: the list of the files, then |B and RUN"FILE typed
    Directory.CreateDirectory(catDir);
    Pump(3000);                                         // the BASIC prompt
    int catDrive = Environment.GetEnvironmentVariable("CATALOG_DRIVE") == "A" ? 0 : 1;
    Task t = window.InsertCatalogRunForTest(catDrive, Environment.GetEnvironmentVariable("CATALOG_DSK"));
    for (int i = 0; i < 400 && window.CatalogDialogForTest == null && !t.IsCompleted; i++)
        Pump(10);
    Window dlg = window.CatalogDialogForTest;
    if (dlg == null)
    {
        // a disk started by |CPM: no list, |CPM typed (drive A) or a message (drive B)
        Console.WriteLine("Pas de liste (disquette |CPM)");
        Pump(1500);
        window.CaptureRenderedFrame()?.Save(Path.Combine(catDir, $"cpm_{(catDrive == 0 ? "A" : "B")}_1.png"));
        foreach (Window w in window.OwnedWindows)
        {
            Console.WriteLine("Fenêtre : " + w.Title);
            w.CaptureRenderedFrame()?.Save(Path.Combine(catDir, $"cpm_{(catDrive == 0 ? "A" : "B")}_message.png"));
        }
        Pump(12000);
        window.CaptureRenderedFrame()?.Save(Path.Combine(catDir, $"cpm_{(catDrive == 0 ? "A" : "B")}_2.png"));
        return;
    }
    Pump(500);
    ListBox lb = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.ListBox>().First();
    Console.WriteLine($"Fenêtre « {dlg.Title} », sélection {lb.SelectedIndex} :");
    foreach (object it in lb.Items)
        Console.WriteLine("  " + it);
    dlg.CaptureRenderedFrame()?.Save(Path.Combine(catDir, "1_liste.png"));
    // format and track of the catalogue: SYSTEM (track 2), then track 5, then back to DATA (track 0)
    ComboBox fmt = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.ComboBox>().First();
    NumericUpDown trk = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.NumericUpDown>().First();
    fmt.SelectedIndex = 1;
    Pump(500);
    Console.WriteLine($"SYSTEM : piste {trk.Value}, {lb.ItemCount} fichiers, Lancer {(okOf(dlg).IsEnabled ? "actif" : "inactif")}");
    dlg.CaptureRenderedFrame()?.Save(Path.Combine(catDir, "1b_system.png"));
    fmt.SelectedIndex = 0;
    Pump(500);
    trk.Value = 5;
    Pump(500);
    Console.WriteLine($"DATA piste 5 : {lb.ItemCount} fichiers");
    trk.Value = 0;
    Pump(500);
    Console.WriteLine($"DATA piste 0 : {lb.ItemCount} fichiers, sélection {lb.SelectedIndex}");
    static Avalonia.Controls.Button okOf(Avalonia.Controls.Window w) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Button>().First(b => b.IsDefault);
    Button okButton = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Avalonia.Controls.Button>().First(b => b.IsDefault);
    okButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    while (!t.IsCompleted)
        Pump(5);
    Pump(4000);
    window.CaptureRenderedFrame()?.Save(Path.Combine(catDir, "2_tape.png"));
    Pump(15000);
    window.CaptureRenderedFrame()?.Save(Path.Combine(catDir, "3_lance.png"));
}

if (Environment.GetEnvironmentVariable("RECENT") is string recentDir)
{
    // fichiers récents: 12 disks in A (10 kept, the last one first), one of an archive, a disk in B, a missing file
    Directory.CreateDirectory(recentDir);
    byte[] blank = CapriceForever.Core.Disk.BlankDisk.Create(CapriceForever.Core.Disk.BlankDiskFormat.Data);
    for (int i = 1; i <= 12; i++)
        File.WriteAllBytes(Path.Combine(recentDir, $"jeu_{i:00}.dsk"), blank);
    string zip = Path.Combine(recentDir, "archive.zip");
    File.Delete(zip);
    using (ZipArchive z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
    using (Stream w = z.CreateEntry("dans_zip.dsk").Open())
        w.Write(blank);
    void Run(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
        Pump(100);
    }
    for (int i = 1; i <= 12; i++)
        Run(window.OpenAndRun(Path.Combine(recentDir, $"jeu_{i:00}.dsk")));
    Run(window.OpenAndRun(zip));
    Console.WriteLine("Lecteur A : " + string.Join(", ", window.RecentForTest(0).Select(Path.GetFileName)));
    window.OpenRecentForTest(0, 5);
    Pump(500);
    Console.WriteLine("Après clic sur le 6e : " + string.Join(", ", window.RecentForTest(0).Select(Path.GetFileName)) + " ; inséré : " + Path.GetFileName(window.DiskPathForTest(0)));
    File.Delete(Path.Combine(recentDir, "jeu_12.dsk"));
    int idx = window.RecentForTest(0).ToList().FindIndex(f => f.EndsWith("jeu_12.dsk"));
    window.OpenRecentForTest(0, idx);
    Pump(500);
    Console.WriteLine("Après fichier disparu : " + window.RecentForTest(0).Count + " fichiers");
    Console.WriteLine("Menu A :\n  " + string.Join("\n  ", window.RecentMenuForTest(0)));
    Console.WriteLine("Menu B : " + string.Join(" | ", window.RecentMenuForTest(1)));
    Console.WriteLine("Menu cassette : " + string.Join(" | ", window.RecentMenuForTest(2)));
    System.Text.Json.JsonDocument saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(CapriceForever.Desktop.AppSettings.Folder, "settings.json")));
    Console.WriteLine("settings.json RecentDiskA : " + saved.RootElement.GetProperty("RecentDiskA").GetArrayLength() + " fichiers");
}

if (Environment.GetEnvironmentVariable("REWIND") is string rewindDir)
{
    // retour arrière: PageUp held (pause, back slowly then faster), PageDown (forward again), Pause (resume)
    Directory.CreateDirectory(rewindDir);
    Task<int> ins = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, File.ReadAllBytes(Environment.GetEnvironmentVariable("REWIND_DSK")), "dd.dsk");
        m.AutoType("run\"double\"\r");
        return 0;
    });
    while (!ins.IsCompleted)
        Pump(5);
    Pump(30000);                     // the game: loading, title, text that scrolls
    window.CaptureRenderedFrame()?.Save(Path.Combine(rewindDir, "1_avant.png"));
    Task<int> back0 = window.Runner.InvokeAsync(m => m.RewindFramesBack);
    while (!back0.IsCompleted)
        Pump(5);
    Console.WriteLine($"Gardé : {back0.Result} images ({back0.Result / 50.0:F1} s), {window.StatusSpeedForTest}");
    window.KeyPress(Key.PageUp, RawInputModifiers.None, PhysicalKey.PageUp, null);
    for (int i = 1; i <= 8; i++)
    {
        Pump(500);
        Console.WriteLine($"  {i * 0.5:F1} s : pause {window.Runner.Paused}, {window.StatusSpeedForTest}");
        if (i == 4)
            window.CaptureRenderedFrame()?.Save(Path.Combine(rewindDir, "2_recul.png"));
    }
    window.KeyRelease(Key.PageUp, RawInputModifiers.None, PhysicalKey.PageUp, null);
    Pump(400);
    window.CaptureRenderedFrame()?.Save(Path.Combine(rewindDir, "3_arret.png"));
    Console.WriteLine($"Relâché : {window.StatusSpeedForTest}");
    window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null);
    Pump(1500);
    window.KeyRelease(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null);
    Pump(300);
    Console.WriteLine($"Réavancé : {window.StatusSpeedForTest}");
    Task<(int RewindFramesBack, int RewindFramesForward)> fw = window.Runner.InvokeAsync(m => (m.RewindFramesBack, m.RewindFramesForward));
    while (!fw.IsCompleted)
        Pump(5);
    window.KeyPress(Key.Pause, RawInputModifiers.None, PhysicalKey.Pause, null);
    window.KeyRelease(Key.Pause, RawInputModifiers.None, PhysicalKey.Pause, null);
    Pump(2000);
    Task<(int RewindFramesBack, int RewindFramesForward)> after = window.Runner.InvokeAsync(m => (m.RewindFramesBack, m.RewindFramesForward));
    while (!after.IsCompleted)
        Pump(5);
    Console.WriteLine($"Avant reprise : {fw.Result.Item1} en arrière / {fw.Result.Item2} en avant ; repris : pause {window.Runner.Paused}, {after.Result.Item1} en arrière / {after.Result.Item2} en avant, {window.StatusSpeedForTest}");
    window.CaptureRenderedFrame()?.Save(Path.Combine(rewindDir, "4_repris.png"));
    // the buttons of the status bar, and the machine settings
    SettingsWindow settingsWin = new(window.ProfileForTest.Clone(), null);
    settingsWin.Show();
    Pump(600);
    ScrollViewer sv = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(settingsWin).OfType<Avalonia.Controls.ScrollViewer>().First();
    TextBlock rewindTitle = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(settingsWin).OfType<Avalonia.Controls.TextBlock>().First(t => t.Text == CapriceForever.Core.Localization.Lang.T("Settings.Rewind"));
    sv.Offset = new Avalonia.Vector(0, Math.Max(0, rewindTitle.TranslatePoint(new Avalonia.Point(0, 0), (Avalonia.Visual)sv.Content)?.Y ?? 0) - 20);
    Pump(400);
    settingsWin.CaptureRenderedFrame()?.Save(Path.Combine(rewindDir, "5_parametres.png"));
    settingsWin.Close();
}

if (Environment.GetEnvironmentVariable("NETDIALOG") is string netDialogShot)
{
    // the two boxes of the Réseau menu
    foreach ((string name, string file) in new[] { ("OnNetHost", "_creer"), ("OnNetJoin", "_rejoindre") })
    {
        typeof(MainWindow).GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(window, new object[] { null, null });
        Pump(600);
        Window dlg = window.OwnedWindows.Last();
        dlg.CaptureRenderedFrame()?.Save(netDialogShot.Replace(".png", file + ".png"));
        dlg.Close();
        Pump(300);
    }
}

if (Environment.GetEnvironmentVariable("DISKMENU") is string diskMenuShot)
{
    Task<int> e = window.Runner.InvokeAsync(m =>
    {
        m.SetDiskWriteProtected(CapriceForever.Core.Host.DiskDrive.A, true);
        return 0;
    });
    while (!e.IsCompleted)
        Pump(5);
    MenuItem menu = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.MenuItem>().First(x => x.Name == "DisksMenu");
    menu.Open();
    Pump(600);
    // DISKMENU_SUB=A or B: the sub-menu of the drive open too
    if (Environment.GetEnvironmentVariable("DISKMENU_SUB") is string sub)
    {
        string header = CapriceForever.Core.Localization.Lang.T(sub == "B" ? "Menu.DriveB" : "Menu.Drive");
        menu.Items.OfType<Avalonia.Controls.MenuItem>().First(x => (x.Header as string) == header).Open();
        Pump(600);
    }
    window.CaptureRenderedFrame()?.Save(diskMenuShot);
    menu.Close();
}

if (Environment.GetEnvironmentVariable("WPCLICK") is string wpDsk)
{
    // a real click on Disquettes > Lecteur A > Protégée en écriture (RaiseClick of the menu item, with its own toggling)
    Task t = window.OpenAndRun(wpDsk);
    while (!t.IsCompleted)
        Pump(10);
    MenuItem disks = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.MenuItem>().First(x => x.Name == "DisksMenu");
    disks.Open();
    Pump(300);
    MenuItem driveA = disks.Items.OfType<Avalonia.Controls.MenuItem>().First(x => (x.Header as string) == CapriceForever.Core.Localization.Lang.T("Menu.Drive"));
    driveA.Open();
    Pump(300);
    MenuItem item = driveA.Items.OfType<Avalonia.Controls.MenuItem>().First(x => x.Name == "WriteProtectAItem");
    for (int i = 0; i < 2; i++)
    {
        if (i > 0)
        {
            disks.Open();
            Pump(200);
            driveA.Open();
            Pump(300);
        }
        typeof(Avalonia.Controls.MenuItem).GetInterfaceMap(typeof(Avalonia.Controls.MenuItem).GetInterfaces().First(x => x.Name == "IMenuItem"))
            .TargetMethods.First(x => x.Name.EndsWith("RaiseClick")).Invoke(item, null);
        Pump(300);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsDiskWriteProtected(CapriceForever.Core.Host.DiskDrive.A));
        while (!q.IsCompleted)
            Pump(5);
        Console.WriteLine($"Clic {i + 1} : protégée {q.Result}, case {item.IsChecked}");
    }
    disks.Open();
    Pump(200);
    driveA.Open();
    Pump(300);
    window.CaptureRenderedFrame()?.Save("/tmp/wp.png");
}

// Outils > Désassembler un binaire (DISASM: the capture; DISASM_DSK: a disk): a binary file of drive A, the same file
// with its AMSDOS header as a file of the computer, a file of the computer without header (start address given)
if (Environment.GetEnvironmentVariable("DISASM") is string disasmShot)
{
    Task<int> ins = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("DISASM_DSK")), "disque.dsk");
        return 0;
    });
    while (!ins.IsCompleted)
        Pump(5);
    DisassemblerWindow dw = window.OpenDisassembler();
    Pump(600);
    void WaitTask(Task t)
    {
        while (!t.IsCompleted)
            Pump(10);
        Pump(200);
    }
    WaitTask(dw.ShowCatalogueForTest(CapriceForever.Core.Host.DiskDrive.A));
    Console.WriteLine("CAT : " + string.Join(" | ", dw.CatalogueForTest));
    Console.WriteLine("État : " + dw.StatusForTest);
    int bin = dw.CatalogueForTest.ToList().FindIndex(l => l.Contains(" BIN "));
    WaitTask(dw.LoadDiskFileForTest(Math.Max(0, bin)));
    string[] diskLines = dw.TextForTest.Split('\n');
    Console.WriteLine("Disquette :\n  " + string.Join("\n  ", diskLines.Take(8)) + $"\n  ... {diskLines.Length} lignes ; {dw.StatusForTest}");
    dw.CaptureRenderedFrame()?.Save(disasmShot);
    // the same file with its header, as a file of the computer
    string catLine = dw.CatalogueForTest[Math.Max(0, bin)];
    string name = catLine[..8].Trim(), ext = catLine[9..12].Trim();
    Task<byte[]> withHeader = window.Runner.InvokeAsync(m =>
    {
        CapriceForever.Core.Disk.AmsdosFileSystem fs = m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A, m.DetectAmsdosFormat(CapriceForever.Core.Host.DiskDrive.A));
        return fs.ReadFile(fs.Files.First(f => f.Name == name && f.Extension == ext), true);
    });
    while (!withHeader.IsCompleted)
        Pump(5);
    dw.LoadComputerFileForTest(name + "." + ext, withHeader.Result);
    Pump(200);
    string[] pcLines = dw.TextForTest.Split('\n');
    Console.WriteLine($"Ordinateur avec en-tête ({withHeader.Result.Length} octets) : {pcLines[0]} ; mêmes instructions que la disquette : {pcLines.Skip(1).SequenceEqual(diskLines.Skip(1).Select(l => l.Replace("A: ", "")))} / {pcLines.Skip(3).SequenceEqual(diskLines.Skip(3))}");
    // without header: from 0, then from &8000
    dw.LoadComputerFileForTest("brut.bin", [0x21, 0x00, 0xC0, 0x11, 0x01, 0xC0, 0x01, 0xFF, 0x3F, 0xED, 0xB0, 0xC9, 0xCD]);
    Pump(200);
    Console.WriteLine("Sans en-tête :\n  " + dw.TextForTest.Replace("\n", "\n  "));
    dw.SetOriginForTest("&8000");
    Pump(200);
    Console.WriteLine("Début &8000 :\n  " + dw.TextForTest.Replace("\n", "\n  "));
}

// Status bar: "*" after the name of a disk modified, right click on it: Éjecter (DISKSTAR: the capture; DISKSTAR_DSK: a disk)
if (Environment.GetEnvironmentVariable("DISKSTAR") is string starShot)
{
    Pump(1500);
    string dsk = Path.Combine(Path.GetTempPath(), "etoile.dsk");
    File.Copy(Environment.GetEnvironmentVariable("DISKSTAR_DSK"), dsk, true);
    Task insert = window.InsertDisks([dsk]);
    while (!insert.IsCompleted)
        Pump(10);
    Pump(1200);
    Console.WriteLine($"Insérée : {window.StatusMediaForTest}");
    Task<int> write = window.Runner.InvokeAsync(m =>
    {
        m.SetDiskWriteProtected(CapriceForever.Core.Host.DiskDrive.A, false);
        m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A, m.DetectAmsdosFormat(CapriceForever.Core.Host.DiskDrive.A)).Write(0, "ETOILE", "BIN", new byte[300]);
        return 0;
    });
    while (!write.IsCompleted)
        Pump(10);
    Pump(1500);
    Console.WriteLine($"Modifiée : {window.StatusMediaForTest}{(write.IsFaulted ? " ; " + write.Exception.InnerException.Message : "")}");
    window.CaptureRenderedFrame()?.Save(starShot);
    TextBlock media = window.FindControl<TextBlock>("StatusMedia");
    string RightClick(int answer)
    {
        Point p = media.TranslatePoint(new Point(6, media.Bounds.Height / 2), window) ?? default;
        int before = window.OwnedWindows.Count;
        window.MouseDown(p, MouseButton.Right);
        window.MouseUp(p, MouseButton.Right);
        for (int i = 0; i < 40 && window.OwnedWindows.Count == before; i++)
            Pump(20);
        Pump(300);
        if (window.OwnedWindows.Count == before)
            return "pas de question";
        Window dlg = window.OwnedWindows.Last();
        List<Button> buttons = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Button>().ToList();
        string q = $"{dlg.Title} [{string.Join(" | ", buttons.Select(b => b.Content))}]";
        dlg.CaptureRenderedFrame()?.Save(starShot.Replace(".png", "_question.png"));
        buttons[answer].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Pump(800);
        return q;
    }
    Console.WriteLine($"Clic droit, Annuler : {RightClick(2)} -> {window.StatusMediaForTest}");
    Console.WriteLine($"Clic droit, Ne pas enregistrer : {RightClick(1)} -> « {window.StatusMediaForTest} »");
    Task<bool> inserted = window.Runner.InvokeAsync(m => m.IsDiskInserted(CapriceForever.Core.Host.DiskDrive.A));
    while (!inserted.IsCompleted)
        Pump(10);
    Console.WriteLine($"Disquette dans A : {inserted.Result}");
    // a disk not modified: ejected at once
    insert = window.InsertDisks([dsk]);
    while (!insert.IsCompleted)
        Pump(10);
    Pump(1200);
    Console.WriteLine($"Non modifiée : {window.StatusMediaForTest} ; clic droit : {RightClick(1)} -> « {window.StatusMediaForTest} »");
}

// Cartridges that switch their content (CARTSWITCH=.xpr / .cro, CARTSWITCH_MS, CARTSWITCH_SHOT): inserted, run, then the
// results their program wrote at &9000 (the diagnostic CRO of CPCSyntaxError: A5 00 00 00 01 00 when it passes)
if (Environment.GetEnvironmentVariable("CARTSWITCH") is string switchCart)
{
    Pump(1500);
    Task t = window.InsertCartridgeForTest(switchCart);
    while (!t.IsCompleted)
        Pump(20);
    Pump(int.Parse(Environment.GetEnvironmentVariable("CARTSWITCH_MS") ?? "3000"));
    Task<(string, int, int, byte[])> r = window.Runner.InvokeAsync(m => (m.CartridgeImage?.Format, m.CartridgeImage?.Count ?? 0,
        m.CartridgeImage?.Current ?? -1, Enumerable.Range(0, 8).Select(i => m.PeekRam(0x9000 + i)).ToArray()));
    while (!r.IsCompleted)
        Pump(10);
    Console.WriteLine($"Cartouche {r.Result.Item1} : {r.Result.Item2} blocs/groupes, actif {r.Result.Item3}, &9000 : {Convert.ToHexString(r.Result.Item4)}");
    if (Environment.GetEnvironmentVariable("CARTSWITCH_SHOT") is string switchShot)
        window.CaptureRenderedFrame()?.Save(switchShot);
}

// Importer .asm (ASMIMPORT): a source (org, a label used before it is defined, equ, an expression, db with a text, dw,
// ds, run, a comment line) assembled and written; a source with an error writes nothing; an area exported by the
// debugger imported again gives the same bytes
// The Dobbertin HD20 (HD20): a blank image made, a sector marked in the file, the 6128 with the HD20; a program of
// the CPC reads that sector through the SASI ports (&FBE0-&FBE2), writes it into another one, and reads the statuses
if (Environment.GetEnvironmentVariable("HD20") is not null)
{
    Pump(1500);
    System.IO.Directory.CreateDirectory("/tmp/cart");
    string img = "/tmp/cart/hd20.img";
    Hd20Drive.Create(img);
    using (System.IO.FileStream f = new(img, System.IO.FileMode.Open))
    {
        f.Position = 107L * 512;
        f.Write([.. Enumerable.Range(0, 512).Select(i => (byte)(i * 3 + 1))]);
    }
    MachineProfile ph = MachineProfile.BuiltIn[3].Clone();
    ph.Hd20 = true;
    ph.Hd20File = img;
    Task<bool> applied = window.ApplyProfile(ph);
    while (!applied.IsCompleted)
        Pump(20);
    Pump(3000);
    string code = string.Join("\n",
        "        org &4000",
        "        ld bc,&fbe2",
        "        out (c),a",
        "        ld hl,cmdr",
        "        call sendcmd",
        "w1:     ld bc,&fbe1",
        "        in a,(c)",
        "        cp &0b",
        "        jr nz,w1",
        "        ld hl,&5000",
        "        ld de,512",
        "        ld bc,&fbe0",
        "rd:     in a,(c)",
        "        ld (hl),a",
        "        inc hl",
        "        dec de",
        "        ld a,d",
        "        or e",
        "        jr nz,rd",
        "        in a,(c)",
        "        ld (&5200),a",
        "        ld bc,&fbe2",
        "        out (c),a",
        "        ld hl,cmdw",
        "        call sendcmd",
        "        ld bc,&fbe1",
        "        in a,(c)",
        "        ld (&5204),a",
        "        ld hl,&5000",
        "        ld de,512",
        "        ld bc,&fbe0",
        "wr:     ld a,(hl)",
        "        out (c),a",
        "        inc hl",
        "        dec de",
        "        ld a,d",
        "        or e",
        "        jr nz,wr",
        "        in a,(c)",
        "        ld (&5201),a",
        "        ld bc,&fbe2",
        "        in a,(c)",
        "        ld (&5202),a",
        "        ld bc,&fbe1",
        "        in a,(c)",
        "        ld (&5203),a",
        "        ret",
        "sendcmd: ld bc,&fbe0",
        "        ld e,6",
        "sc:     ld a,(hl)",
        "        out (c),a",
        "        inc hl",
        "        dec e",
        "        jr nz,sc",
        "        ret",
        "cmdr:   db 8,2,5,1,1,0",
        "cmdw:   db &0a,0,0,2,1,0");
    CapriceForever.Core.Debug.AsmImportResult asm = CapriceForever.Core.Debug.AsmImport.Assemble(code);
    Console.WriteLine($"HD20 : programme {asm.ByteCount} octets, {asm.Errors.Count} erreur(s), HD20 présent {window.Runner.HasHd20}");
    window.Runner.Post(m =>
    {
        foreach ((ushort address, byte[] bytes) in asm.Chunks)
            for (int i = 0; i < bytes.Length; i++)
                m.PokeBlock(0, (ushort)(address + i), bytes[i]);
    });
    Pump(300);
    window.Runner.Post(m => m.AutoType("CALL &4000\n"));
    Pump(2500);
    Task<byte[]> res = window.Runner.InvokeAsync(m => Enumerable.Range(0, 0x205).Select(i => m.PeekBlock(0, (ushort)(0x5000 + i))).ToArray());
    while (!res.IsCompleted)
        Pump(10);
    byte[] want = [.. Enumerable.Range(0, 512).Select(i => (byte)(i * 3 + 1))];
    byte[] fileBack = new byte[512];
    using (System.IO.FileStream f = new(img, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
    {
        f.Position = 136L * 512;
        f.ReadExactly(fileBack);
    }
    Console.WriteLine($"HD20 : secteur lu identique {res.Result.Take(512).SequenceEqual(want)}, état lecture &{res.Result[0x200]:X2}, phase avant écriture &{res.Result[0x204]:X2}, état écriture &{res.Result[0x201]:X2}, présence &{res.Result[0x202]:X2}, bus &{res.Result[0x203]:X2}, secteur écrit dans le fichier {fileBack.SequenceEqual(want)}");
    // a Symbiface 3 without HD20 ticked: the image HD20\HD20_01.IMG of its USB stick (names in any case)
    System.IO.Directory.CreateDirectory("/tmp/cart/rsf3usb/hd20");
    System.IO.File.Copy(img, "/tmp/cart/rsf3usb/hd20/Hd20_01.img", true);
    MachineProfile pr = MachineProfile.BuiltIn[3].Clone();
    pr.Rsf3 = true;
    pr.Rsf3UsbFolder = "/tmp/cart/rsf3usb";
    pr.Rsf3SdFolder = "/tmp/cart/rsf3sd";
    System.Collections.Generic.List<string> warn = [];
    CpcSettings rs = pr.CreateSettings(null, warn);
    pr.Rsf3 = false;
    pr.Hd20 = true;
    pr.Hd20File = "/tmp/cart/absent.img";
    System.Collections.Generic.List<string> warn2 = [];
    CpcSettings rs2 = pr.CreateSettings(null, warn2);
    SettingsWindow sw = new(ph, null);
    sw.Show();
    Pump(800);
    sw.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(c => Equals(c.Content, CapriceForever.Core.Localization.Lang.T("Settings.Hd20")))?.BringIntoView();
    Pump(500);
    sw.CaptureRenderedFrame()?.Save("/tmp/cart/settings_hd20.png");
    sw.Close();
    Console.WriteLine($"HD20 du Symbiface 3 : {rs.Hd20Path} ; image absente : {rs2.Hd20Path ?? "(aucune)"}, avertissement « {warn2.LastOrDefault()} »");
}

// Selection, copy and paste in the window Mémoire (CLIPBOARD)
if (Environment.GetEnvironmentVariable("CLIPBOARD") is not null)
{
    Pump(2500);
    MemoryWindow cw = window.OpenMemory();
    Pump(500);
    window.Runner.Post(m =>
    {
        for (int i = 0; i < 4; i++)
            m.PokeBlock(0, (ushort)(0x4000 + i), (byte)(0xC0 + i));
    });
    Task smc = cw.ShowMemory(0x4000, "test");
    while (!smc.IsCompleted)
        Pump(10);
    cw.SelectForTest(0x4000, 4);
    Task<string> cp = cw.CopyForTest();
    while (!cp.IsCompleted)
        Pump(10);
    Console.WriteLine($"Copier : {cp.Result} -> \"{cw.LastCopiedForTest}\"");
    cw.SelectForTest(0x4010, 3);
    Task<string> ps = cw.PasteForTest("11 22 33 44 55");
    while (!ps.IsCompleted)
        Pump(10);
    cw.SelectForTest(0x4020, 1);
    Task<string> ps2 = cw.PasteForTest("AABBCC\n&DD,0xEE");
    while (!ps2.IsCompleted)
        Pump(10);
    Task<string> ps3 = cw.PasteForTest("12 ZZ");
    while (!ps3.IsCompleted)
        Pump(10);
    Task<byte[]> rd = window.Runner.InvokeAsync(m => Enumerable.Range(0, 0x30).Select(i => m.PeekBlock(0, (ushort)(0x4000 + i))).ToArray());
    while (!rd.IsCompleted)
        Pump(10);
    Console.WriteLine($"Coller (sélection de 3) : {ps.Result} -> {string.Join(" ", rd.Result.Skip(0x10).Take(5).Select(b => b.ToString("X2")))}");
    Console.WriteLine($"Coller (curseur) : {ps2.Result} -> {string.Join(" ", rd.Result.Skip(0x20).Take(6).Select(b => b.ToString("X2")))}");
    Console.WriteLine($"Coller (invalide) : {ps3.Result}");
    cw.SelectForTest(0x4030, 1);
    Task<string> pt = cw.PasteForTest("Hello\r\nCPC!", true);
    while (!pt.IsCompleted)
        Pump(10);
    window.Runner.Post(m => m.PokeBlock(0, 0x4039, 0xC1));
    cw.SelectForTest(0x4030, 10);
    Task<string> ct = cw.CopyForTest(true);
    while (!ct.IsCompleted)
        Pump(10);
    Task<string> pt2 = cw.PasteForTest("é€", true);
    while (!pt2.IsCompleted)
        Pump(10);
    Console.WriteLine($"Coller le texte : {pt.Result} ; Copier le texte : {ct.Result} -> \"{cw.LastCopiedForTest}\" ; invalide : {pt2.Result}");
    cw.SelectForTest(0x4003, 0x1B);
    Pump(600);
    cw.CaptureRenderedFrame()?.Save("/tmp/cart/memory_selection.png");
    cw.Close();
}

// Import / export of a binary file in the window Mémoire (BINARY): a file with an AMSDOS header (its load address
// proposed), written without its header into the RAM, then the RAM from 64 KB exported with a header and read again
if (Environment.GetEnvironmentVariable("BINARY") is not null)
{
    Pump(2500);
    MemoryWindow bw = window.OpenMemory();
    Pump(500);
    byte[] payload = [.. Enumerable.Range(0, 300).Select(i => (byte)(i * 7 + 3))];
    byte[] file = [.. CapriceForever.Core.Disk.AmsdosHeader.CreateBinary("TEST", "BIN", payload.Length, 0x4123, 0x4200), .. payload, .. new byte[84]];
    CapriceForever.Core.Disk.AmsdosHeader fh = CapriceForever.Core.Disk.AmsdosHeader.Read(file);
    BinaryTransferWindow dlg = new(false, "test.bin", file.Length, fh, ["0 - 64", "64 - 128", "ROM 0"], [0, 1, CpcMachine.UpperRomBlock(0)], CpcMachine.UpperRomBlock(0), 0xC000);
    Console.WriteLine($"Dialogue import : en-tête {fh?.Name} chargement &{fh?.Load:X4}, début proposé {dlg.StateForTest.Start}, mémoire {dlg.StateForTest.MemoryIndex}");
    dlg.Show();
    Pump(600);
    dlg.CaptureRenderedFrame()?.Save("/tmp/cart/binary_import.png");
    dlg.Close();
    BinaryTransferWindow dlgE = new(true, "export.bin", 0, null, ["0 - 64", "64 - 128"], [0, 1], 1, 0x8000, true);
    dlgE.Show();
    Pump(600);
    dlgE.CaptureRenderedFrame()?.Save("/tmp/cart/binary_export.png");
    dlgE.Close();
    Task<string> ib = bw.ImportBinaryForTest(file, 0, 0x4123, false);
    while (!ib.IsCompleted)
        Pump(10);
    Task<byte[]> rb = window.Runner.InvokeAsync(m => Enumerable.Range(0, 302).Select(i => m.PeekBlock(0, (ushort)(0x4122 + i))).ToArray());
    while (!rb.IsCompleted)
        Pump(10);
    Console.WriteLine($"Import : {ib.Result} ; identique {rb.Result.Skip(1).Take(300).SequenceEqual(payload)}, avant/après &{rb.Result[0]:X2} &{rb.Result[301]:X2}");
    Task<string> ib2 = bw.ImportBinaryForTest(payload, 1, 0x8000, false);
    while (!ib2.IsCompleted)
        Pump(10);
    Task<string> eb = bw.ExportBinaryForTest("/tmp/cart/export.bin", 1, 0x8000, (ushort)(0x8000 + 299), true, 0x8010);
    while (!eb.IsCompleted)
        Pump(10);
    byte[] back = System.IO.File.ReadAllBytes("/tmp/cart/export.bin");
    CapriceForever.Core.Disk.AmsdosHeader bh = CapriceForever.Core.Disk.AmsdosHeader.Read(back);
    Console.WriteLine($"Export : {eb.Result} ; taille {back.Length}, en-tête {bh?.Name} type {bh?.Type} &{bh?.Load:X4} {bh?.Length} exec &{bh?.Entry:X4}, identique {back.Skip(128).SequenceEqual(payload)}");
    Task<string> eb2 = bw.ExportBinaryForTest("/tmp/cart/export2.bin", 1, 0x8000, 0x8009, false, 0);
    while (!eb2.IsCompleted)
        Pump(10);
    Console.WriteLine($"Export sans en-tête : {eb2.Result} ; taille {System.IO.File.ReadAllBytes("/tmp/cart/export2.bin").Length}");
    bw.Close();
}

if (Environment.GetEnvironmentVariable("ASMIMPORT") is not null)
{
    Pump(2500);
    DebuggerWindow ai = window.OpenDebugger();
    Pump(500);
    if (!window.Runner.Paused)
    {
        Task p5 = ai.RunCommand(Key.F5);
        while (!p5.IsCompleted)
            Pump(10);
    }
    string src = string.Join("\n",
        "; a test",
        "screen  equ &C000",
        "        org &9000",
        "        run start",
        "; the start: jumps over the data",
        "start:  ld hl,message",
        "        ld bc,screen+80*2",
        "        jr suite",
        "message db \"HELLO\",0",
        "table:  dw start,table",
        "        ds 3,&AA",
        "suite   ld a,(ix+2)",
        "        call &BB5A",
        "        ret");
    Task<string> imp = ai.ImportSourceForTest(src);
    while (!imp.IsCompleted)
        Pump(10);
    CapriceForever.Core.Debug.AsmImportResult okResult = CapriceForever.Core.Debug.AsmImport.Assemble(src);
    if (okResult.Errors.Count > 0)
        Console.WriteLine("  " + string.Join(" | ", okResult.Errors.Select(e => $"{e.Line} {e.Text} -> {e.Message}")));
    Task<string> bytes = window.Runner.InvokeAsync(m => string.Join(" ", Enumerable.Range(0, 32).Select(i => m.PeekBlock(0, (ushort)(0x9000 + i)).ToString("X2"))));
    while (!bytes.IsCompleted)
        Pump(10);
    ushort? startLabel = CapriceForever.Core.Debug.DebugAnnotations.Session.FindLabel("suite");
    Console.WriteLine($"Import : {imp.Result}\n  &9000 : {bytes.Result}\n  label suite = &{startLabel:X4}, commentaire start : {CapriceForever.Core.Debug.DebugAnnotations.Session.Get(0, 0x9000)?.Comment}");
    Task<string> bad = ai.ImportSourceForTest("        org &9100\n        jp nulle_part\n        ld a,\n");
    while (!bad.IsCompleted)
        Pump(10);
    CapriceForever.Core.Debug.AsmImportResult badResult = CapriceForever.Core.Debug.AsmImport.Assemble("        org &9100\n        jp nulle_part\n        ld a,\n");
    Console.WriteLine($"Erreurs : {bad.Result} ; " + string.Join(" | ", badResult.Errors.Select(e => $"{e.Line} {e.Text} -> {e.Message}")));
    CapriceForever.Core.Debug.AsmImportResult various = CapriceForever.Core.Debug.AsmImport.Assemble(string.Join("\n",
        "off = 4", " org &9200", " ld a,-1", " jr $", " rst &38", " im 1", " bit 3,(ix+off)", " ld (ix-2),a", " out (c),a",
        " ex af,af'", " ld a,'Z'", " ld hl,(fin)", " ld de,fin-&9200 ; comment", " djnz $-2", "fin: dw (1<<8)|%101"));
    Console.WriteLine("Divers : " + (various.Errors.Count > 0 ? string.Join(" | ", various.Errors.Select(e => $"{e.Line} {e.Text} -> {e.Message}"))
        : string.Join(" ", various.Chunks.SelectMany(c => c.Bytes).Select(x => x.ToString("X2")))));
    // round trip: the jumpblock of the firmware exported, then imported again at its place
    Task<string> exported = ai.AsmForTest(0xBB00, 0xBB5F, 0xBB00);
    while (!exported.IsCompleted)
        Pump(10);
    Task<byte[]> beforeBytes = window.Runner.InvokeAsync(m => Enumerable.Range(0, 0x60).Select(i => m.PeekBlock(0, (ushort)(0xBB00 + i))).ToArray());
    while (!beforeBytes.IsCompleted)
        Pump(10);
    CapriceForever.Core.Debug.AsmImportResult again = CapriceForever.Core.Debug.AsmImport.Assemble(exported.Result);
    byte[] reassembled = new byte[0x60];
    foreach ((ushort at, byte[] b) in again.Chunks)
        for (int i = 0; i < b.Length; i++)
            if (at + i - 0xBB00 is int k && k >= 0 && k < 0x60)
                reassembled[k] = b[i];
    Console.WriteLine($"Aller-retour export/import : {again.Errors.Count} erreur(s){(again.Errors.Count > 0 ? " (" + again.Errors[0].Line + " " + again.Errors[0].Text + " -> " + again.Errors[0].Message + ")" : "")}, {again.ByteCount} octets, identiques {reassembled.SequenceEqual(beforeBytes.Result)}");
}

// The assembler while the CPC runs (LIVEASM): "Suivre PC" unticked, an instruction typed at &4000 is written at once
if (Environment.GetEnvironmentVariable("LIVEASM") is not null)
{
    Pump(2500);
    DebuggerWindow la = window.OpenDebugger();
    Pump(500);
    if (window.Runner.Paused)
        window.SetPaused(false);
    Pump(300);
    Task<string> typed = la.AssembleForTest(0x4000, "ld a,#12");
    while (!typed.IsCompleted)
        Pump(10);
    Pump(300);
    Task<(byte, byte)> written = window.Runner.InvokeAsync(m => (m.PeekBlock(0, 0x4000), m.PeekBlock(0, 0x4001)));
    while (!written.IsCompleted)
        Pump(10);
    Console.WriteLine($"Assembleur en marche : {typed.Result} ; &4000 = &{written.Result.Item1:X2} &{written.Result.Item2:X2} ; CPC en marche {!window.Runner.Paused}");
}

// Outils > Nouveau débogueur Z80 (NEWDBG=capture): the first one is the debugger itself (no debugger open), the next
// ones views without the controls; a view shows the RAM from 64 KB while the CPC runs, the debugger the memory seen
if (Environment.GetEnvironmentVariable("NEWDBG") is string newDbgShot)
{
    Pump(2500);
    window.OpenDebugger().Close();                   // no debugger open (it may come back with the windows of before)
    Pump(300);
    DebuggerWindow first = window.OpenNewDebugger();
    Pump(500);
    DebuggerWindow view1 = window.OpenNewDebugger();
    DebuggerWindow view2 = window.OpenNewDebugger();
    Pump(800);
    _ = view1.SetBlockForTest(1);                    // the CPC runs: the view refreshes without end, no wait
    Pump(1500);
    Console.WriteLine($"Nouveau débogueur : 1er vue {first.IsView} ({first.Title}), puis {view1.Title} / {view2.Title} ; vues {window.DebuggerViews.Count}");
    Console.WriteLine($"Vue 1 : {view1.MemoryLabelForTest}, CPC en marche {!window.Runner.Paused} ; débogueur : {first.MemoryLabelForTest}");
    view1.CaptureRenderedFrame()?.Save(newDbgShot);
    view2.Close();
    Pump(300);
    Console.WriteLine($"Vue 2 fermée : vues {window.DebuggerViews.Count}");
}

// Outils > Modifications (MODLIST=capture): bytes of the RAM (one, a range, an extension), of a ROM, of a disk changed;
// the lists Mémoire and Support; a double-click opens Mémoire at the address, Disquette at the sector
if (Environment.GetEnvironmentVariable("MODLIST") is string modShot)
{
    Pump(2500);
    Task<int> prep = window.Runner.InvokeAsync(m =>
    {
        m.PokeBlock(0, 0x4000, (byte)(m.PeekBlock(0, 0x4000) ^ 0xFF));
        for (int i = 0; i < 4; i++)
            m.PokeBlock(0, (ushort)(0x5000 + i), (byte)(0x41 + i));
        if (m.RamBlocks > 1)
            m.PokeBlock(1, 0x1234, 0x99);
        m.PokeBlock(CpcMachine.UpperRomBlock(0), 0xC006, (byte)(m.PeekBlock(CpcMachine.UpperRomBlock(0), 0xC006) ^ 0x01));
        m.InsertDisk(DiskDrive.B, CapriceForever.Core.Disk.BlankDisk.Create(CapriceForever.Core.Disk.BlankDiskFormat.Data), "blank.dsk");
        m.WriteDiskSectorByte(DiskDrive.B, 2, 0, 1, 0x10, 0x55);
        m.WriteDiskSectorByte(DiskDrive.B, 2, 0, 1, 0x11, 0x56);
        m.WriteDiskSectorByte(DiskDrive.B, 3, 0, 0, 0x05, 0x01);
        return 0;
    });
    while (!prep.IsCompleted)
        Pump(10);
    ModificationsWindow mods = window.OpenModifications();
    Pump(800);
    Console.WriteLine("Modifications, Mémoire :\n  " + string.Join("\n  ", mods.LinesForTest));
    Task om = mods.OpenForTest(0);
    while (!om.IsCompleted)
        Pump(10);
    Pump(500);
    Console.WriteLine($"Double-clic : Mémoire {window.MemoryWindowOpen?.StateForTest.Label}, encadré &{window.MemoryWindowOpen?.StateForTest.Highlight:X4}");
    mods.ShowKind(1);
    Pump(1200);
    Console.WriteLine("Modifications, Support :\n  " + string.Join("\n  ", mods.LinesForTest));
    mods.CaptureRenderedFrame()?.Save(modShot);
    // Annuler la ligne: the second byte of the disk, then the range of the RAM
    Task<string> rv = mods.RevertForTest(1);
    while (!rv.IsCompleted)
        Pump(10);
    Pump(800);
    Console.WriteLine($"Annuler : {rv.Result} ; Support : {mods.LinesForTest.Count} ligne(s)");
    Task od2 = mods.OpenForTest(0);
    while (!od2.IsCompleted)
        Pump(10);
    Pump(1000);
    DiskWindow dw = window.OpenDiskViewer();
    Console.WriteLine($"Double-clic : Disquette {dw.TrackLineForTest} / secteur {dw.SectorLineForTest}");
    mods.ShowKind(0);
    Pump(1200);
    rv = mods.RevertForTest(1);
    while (!rv.IsCompleted)
        Pump(10);
    Pump(800);
    Task<(byte, byte)> ramBack = window.Runner.InvokeAsync(m => (m.PeekBlock(0, 0x5000), m.PeekBlock(0, 0x5003)));
    while (!ramBack.IsCompleted)
        Pump(10);
    Console.WriteLine($"Annuler : {rv.Result} ; Mémoire : {mods.LinesForTest.Count} ligne(s), &5000 = &{ramBack.Result.Item1:X2}, &5003 = &{ramBack.Result.Item2:X2}");
}

// The ROMs changed (ROMEDIT=capture): a 6128 with a blank ROM in 5 (Réglages de la machine), started ("|EMPTY"
// answers nothing), a byte of it changed (modified, listed to be saved), put back; the assembler of the debugger in
// the memory seen by the Z80 writes into the ROM mapped there
if (Environment.GetEnvironmentVariable("ROMEDIT") is string romEditShot)
{
    Pump(1500);
    Task<byte[]> forgetCart = window.Runner.InvokeAsync(m => m.SaveCartridgeFile());
    while (!forgetCart.IsCompleted)
        Pump(10);
    MachineProfile p6128 = MachineProfile.BuiltIn[3].Clone();
    p6128.UpperROMs[5] = MachineProfile.DefaultBlankRom;
    Task<bool> applied = window.ApplyProfile(p6128);
    while (!applied.IsCompleted)
        Pump(20);
    Pump(3000);
    window.Runner.Post(m => m.AutoType("|EMPTY\n"));
    Pump(2500);
    Task<(string, bool, int, int, int)> rom = window.Runner.InvokeAsync(m =>
    {
        string name = m.DebugRoms().FirstOrDefault(r => r.Block == CpcMachine.UpperRomBlock(5)).Name;
        m.PokeBlock(CpcMachine.UpperRomBlock(5), 0xC100, 0xC9);
        bool modified = m.IsModifiedAt(CpcMachine.UpperRomBlock(5), 0xC100);
        int listed = m.ModifiedRoms().Count;
        m.PokeBlock(CpcMachine.UpperRomBlock(5), 0xC100, 0x00);
        return (name, modified, listed, m.ModifiedRoms().Count, m.WriteTargetBlock(0, 0xC000));
    });
    while (!rom.IsCompleted)
        Pump(10);
    Console.WriteLine($"ROM vide : « {rom.Result.Item1} », modifiée {rom.Result.Item2}, à enregistrer {rom.Result.Item3}, remise {rom.Result.Item4} ; assembleur en &C000 -> bloc {rom.Result.Item5} (ROM 0 = {CpcMachine.UpperRomBlock(0)})");
    window.CaptureRenderedFrame()?.Save(romEditShot);
}

// The bytes modified (MODIFIED): a byte of the RAM written by the window Mémoire (in the "modified" colour there and in
// the debugger), put back (no longer); a byte of a disk changed (the disk modified, the sector shows it), put back
// (the disk no longer modified)
if (Environment.GetEnvironmentVariable("MODIFIED") is not null)
{
    Pump(2500);
    MemoryWindow mw = window.OpenMemory();
    Pump(500);
    Task<byte> before = window.Runner.InvokeAsync(m => m.PeekBlock(0, 0x4000));
    while (!before.IsCompleted)
        Pump(10);
    byte old = before.Result;
    window.Runner.Post(m => m.PokeBlock(0, 0x4000, (byte)(old ^ 0xFF)));
    Task go = mw.ShowMemory(0x4000, "test");
    while (!go.IsCompleted)
        Pump(10);
    Pump(800);
    Task<(bool, bool)> mod1 = window.Runner.InvokeAsync(m => (m.IsModifiedAt(0, 0x4000), m.IsModifiedAt(0, 0x4001)));
    while (!mod1.IsCompleted)
        Pump(10);
    Console.WriteLine($"Mémoire : &4000 modifié {mod1.Result.Item1}, &4001 {mod1.Result.Item2}, affiché en couleur {mw.ModifiedShownForTest(0)} / {mw.ModifiedShownForTest(1)}");
    mw.CaptureRenderedFrame()?.Save("/tmp/cart/modified_memory.png");
    // the shortcut Désassembler: the debugger on the ROM shown here (paused), from its first line
    Task sbk = mw.SetBlockForTest(CpcMachine.UpperRomBlock(0));
    while (!sbk.IsCompleted)
        Pump(10);
    Task odb = mw.OpenInDebuggerForTest();
    while (!odb.IsCompleted)
        Pump(20);
    Pump(500);
    DebuggerWindow sd = window.OpenDebugger();
    Console.WriteLine($"Désassembler (Mémoire) : {mw.StateForTest.Label} -> débogueur {sd.MemoryLabelForTest}, pause {window.Runner.Paused}, 1re ligne {sd.DasmTextForTest.FirstOrDefault()?.Trim()}");
    sd.Close();
    window.SetPaused(false);
    sbk = mw.SetBlockForTest(0);
    while (!sbk.IsCompleted)
        Pump(10);
    go = mw.ShowMemory(0x4000, "test");
    while (!go.IsCompleted)
        Pump(10);
    // the debugger: the line at &4000
    DebuggerWindow md = window.OpenDebugger();
    Pump(500);
    Task f5 = md.RunCommand(Key.F5);
    while (!f5.IsCompleted)
        Pump(10);
    Task gd = md.ShowAddressForTest(0x4000);
    while (!gd.IsCompleted)
        Pump(10);
    Pump(500);
    Console.WriteLine($"Débogueur : lignes modifiées {string.Join(",", md.ModifiedLinesForTest.Select(a => $"&{a:X4}"))} ; 1re ligne {md.DasmTextForTest.FirstOrDefault()?.Trim()}");
    md.CaptureRenderedFrame()?.Save("/tmp/cart/modified_debugger.png");
    window.Runner.Post(m => m.PokeBlock(0, 0x4000, old));
    Pump(1500);
    gd = md.ShowAddressForTest(0x4000);
    while (!gd.IsCompleted)
        Pump(10);
    Task<bool> mod2 = window.Runner.InvokeAsync(m => m.IsModifiedAt(0, 0x4000));
    while (!mod2.IsCompleted)
        Pump(10);
    Console.WriteLine($"Remis : &4000 modifié {mod2.Result}, affiché en couleur {mw.ModifiedShownForTest(0)}, débogueur {md.ModifiedLinesForTest.Count} ligne(s)");
    f5 = md.RunCommand(Key.F5);
    while (!f5.IsCompleted)
        Pump(10);
    // a disk: a byte changed, then put back
    Task<(bool, bool, bool, bool)> disk = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(DiskDrive.B, CapriceForever.Core.Disk.BlankDisk.Create(CapriceForever.Core.Disk.BlankDiskFormat.Data), "blank.dsk");
        bool fresh = m.IsDiskModified(DiskDrive.B);
        m.WriteDiskSectorByte(DiskDrive.B, 0, 0, 0, 5, 0x42);
        bool changed = m.IsDiskModified(DiskDrive.B);
        byte[] original = m.ReadDiskSectorOriginal(DiskDrive.B, 0, 0, 0);
        bool differs = original != null && original[5] != 0x42;
        m.WriteDiskSectorByte(DiskDrive.B, 0, 0, 0, 5, original[5]);
        return (fresh, changed, differs, m.IsDiskModified(DiskDrive.B));
    });
    while (!disk.IsCompleted)
        Pump(10);
    Console.WriteLine($"Disquette : neuve modifiée {disk.Result.Item1}, après un octet {disk.Result.Item2} (l'original diffère {disk.Result.Item3}), remise {disk.Result.Item4}");
}

// Cartouche > Explorer (CARTEXPLORE=.xpr made by the test, CARTEXPLORE_SHOT): the banks listed, a byte changed in a bank
// seen (the Z80 reads it, a "*" in the status bar) and in one not seen, a search, the debugger (pages of the
// cartridge in its list), the graphics explorer (source Cartouche), the file with the changes, a snapshot with the
// cartridge (CART, CFCR) loaded again
if (Environment.GetEnvironmentVariable("CARTEXPLORE") is string explorePath)
{
    Pump(1500);
    Task t = window.InsertCartridgeForTest(explorePath);
    while (!t.IsCompleted)
        Pump(20);
    Pump(2500);
    CartridgeWindow cw = window.OpenCartridgeExplorer();
    Pump(800);
    (string summary, string[] banks, int bank, ushort cbase, string cinfo) = cw.StateForTest;
    Console.WriteLine($"Explorateur : {summary} ; {banks.Length} banques ; [0] {banks[0]} ; [8] {banks[8]} ; base &{cbase:X4}");
    cw.TypeForTest(0x1000, 0x77);                    // bank 0: seen in page 0 (&0000)
    Task st = cw.ShowBankForTest(8, 0x1000);
    while (!st.IsCompleted)
        Pump(10);
    cw.TypeForTest(0x1001, 0x99);                    // bank 8: block 2, not seen
    Pump(1200);
    Task<(byte, byte, bool, byte, byte)> live = window.Runner.InvokeAsync(m => (m.PeekBlock(CpcMachine.CartridgeBlock(0), 0x1000),
        m.ReadCartridgeBank(8)[0x1001], m.CartridgeModified, m.PeekBlock(CpcMachine.LowerRomBlock, 0x1000), m.ReadCartridgeBank(8)[0x1000]));
    while (!live.IsCompleted)
        Pump(10);
    Console.WriteLine($"En direct : page 0 &1000 = &{live.Result.Item1:X2}, ROM basse &1000 = &{live.Result.Item4:X2}, banque 8 &1001 = &{live.Result.Item2:X2} (&1000 = &{live.Result.Item5:X2}), modifiée {live.Result.Item3}");
    Console.WriteLine($"Barre d'état : « {window.StatusMediaForTest} » (étoile {window.CartridgeModifiedForTest}) ; {cw.StateForTest.Summary}");
    Task<string> found = cw.SearchForTest("99", hex: true);
    while (!found.IsCompleted)
        Pump(10);
    Console.WriteLine($"Recherche : {found.Result} ; {cw.StateForTest.Info}");
    // debugger: the pages of the cartridge in the list, disassembled
    Task<(string[], string)> dbgRoms = window.Runner.InvokeAsync(m => (m.DebugRoms().Where(r => CpcMachine.CartridgePageOfBlock(r.Block) >= 0).Select(r => r.Name).Take(3).ToArray(),
        string.Join(" / ", m.Disassemble(0, 4, CpcMachine.CartridgeBlock(0)).Select(l => l.Text))));
    while (!dbgRoms.IsCompleted)
        Pump(10);
    Console.WriteLine($"Débogueur : {string.Join(" | ", dbgRoms.Result.Item1)} ; page 0 : {dbgRoms.Result.Item2}");
    // the shortcuts: the debugger on the page of the bank shown (bank 8: page 8, &C000), the graphics explorer on it
    Task sb = cw.ShowBankForTest(8, 0x0100);
    while (!sb.IsCompleted)
        Pump(10);
    Task od = cw.OpenInDebuggerForTest();
    while (!od.IsCompleted)
        Pump(20);
    Pump(800);
    DebuggerWindow cdbg = window.OpenDebugger();
    Console.WriteLine($"Désassembler : {cw.StatusForTest} ; débogueur {cdbg.MemoryLabelForTest}, pause {window.Runner.Paused}, 1re ligne {cdbg.DasmTextForTest.FirstOrDefault()?.Trim()}");
    Task og = cw.OpenInGraphicsExplorerForTest();
    while (!og.IsCompleted)
        Pump(20);
    Pump(1000);
    GraphicsExplorerWindow gx = window.OpenGraphicsExplorer();
    Console.WriteLine($"Graphismes : {cw.StatusForTest} ; explorateur graphique {gx.SourceStateForTest.Length} octets, {gx.SourceStateForTest.Info}, bloc {gx.BlockStateForTest.Block}");
    cdbg.Close();
    window.SetPaused(false);                         // the CPC runs again
    // the file with the changes, the snapshot with the cartridge
    Task<(byte[], byte[])> files = window.Runner.InvokeAsync(m => (m.CartridgeFileBytes(), m.SaveSnapshot()));
    while (!files.IsCompleted)
        Pump(10);
    // the bytes put back to their values: no longer modified (no "*")
    Task<(bool, bool)> back = window.Runner.InvokeAsync(m =>
    {
        bool before = m.CartridgeModified;
        m.PokeCartridge(0, 0x1000, 0x40);
        m.PokeCartridge(8, 0x1001, 0x00);
        bool after = m.CartridgeModified;
        m.PokeCartridge(0, 0x1000, 0x77);
        m.PokeCartridge(8, 0x1001, 0x99);
        return (before, after);
    });
    while (!back.IsCompleted)
        Pump(10);
    Console.WriteLine($"Remises à leur valeur : modifiée avant {back.Result.Item1}, après {back.Result.Item2}");
    CartridgeImage again = CartridgeImage.Load(files.Result.Item1);
    Console.WriteLine($"Fichier : {files.Result.Item1.Length} octets, banque 0 &1000 = &{again.Banks[0][0x1000]:X2}, banque 8 &1001 = &{again.Banks[8][0x1001]:X2}");
    CartridgeImage inSnapshot = SnapshotCartridge.Read(files.Result.Item2, out string snaName, out int snaCurrent, out bool snaModified);
    Console.WriteLine($"Snapshot : {files.Result.Item2.Length} octets, cartouche {inSnapshot?.Format} « {Path.GetFileName(snaName)} » bloc {snaCurrent} modifiée {snaModified}, banque 8 &1001 = &{inSnapshot?.Banks[8][0x1001]:X2}");
    cw.Close();
    gx.Close();
    // the snapshot again (the changes forgotten first: no question): its cartridge comes back changed (the "*")
    Task<byte[]> forget = window.Runner.InvokeAsync(m => m.SaveCartridgeFile());
    while (!forget.IsCompleted)
        Pump(10);
    Task<bool> snaLoad = window.LoadSnapshotDataForTest(files.Result.Item2, "/tmp/cart/test.sna");
    while (!snaLoad.IsCompleted)
        Pump(20);
    Pump(2500);
    Task<(string, bool, byte)> after = window.Runner.InvokeAsync(m => (m.CartridgePath, m.CartridgeModified, m.PeekRam(0x9000)));
    while (!after.IsCompleted)
        Pump(10);
    Console.WriteLine($"Snapshot rechargé ({snaLoad.Result}) : {Path.GetFileName(after.Result.Item1)}, modifiée {after.Result.Item2}, &9000 = &{after.Result.Item3:X2} ; « {window.StatusMediaForTest} »");
    if (Environment.GetEnvironmentVariable("CARTEXPLORE_SHOT") is string exploreShot)
    {
        CartridgeWindow cw2 = window.OpenCartridgeExplorer();
        Pump(1000);
        cw2.CaptureRenderedFrame()?.Save(exploreShot);
    }
}

// Cartouche > Éjecter (CARTEJECT: a .cpr which is not a system one): inserted, then ejected (back to the system cartridge)
if (Environment.GetEnvironmentVariable("CARTEJECT") is string cartPath)
{
    Pump(1500);
    Console.WriteLine($"Avant : {window.StatusMediaForTest} ; Éjecter actif {window.EjectCartridgeEnabledForTest}");
    Task t = window.InsertCartridgeForTest(cartPath);
    while (!t.IsCompleted)
        Pump(20);
    Pump(1500);
    Console.WriteLine($"Insérée : {window.StatusMediaForTest} ; Éjecter actif {window.EjectCartridgeEnabledForTest}");
    t = window.EjectCartridgeForTest();
    while (!t.IsCompleted)
        Pump(20);
    Pump(2500);
    Console.WriteLine($"Éjectée : {window.StatusMediaForTest} ; Éjecter actif {window.EjectCartridgeEnabledForTest}");
    window.CaptureRenderedFrame()?.Save("/tmp/ut3/carteject.png");
}

if (Environment.GetEnvironmentVariable("FILES") is string filesShot)
{
    Task<int> ins = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("FILES_DSK")), "gunfright.dsk");
        return 0;
    });
    while (!ins.IsCompleted)
        Pump(5);
    FilesWindow fw = window.OpenFiles();
    Pump(800);
    fw.SelectFile(1);
    Pump(400);
    Console.WriteLine("Fichiers : " + string.Join(" | ", fw.FileLines));
    fw.CaptureRenderedFrame()?.Save(filesShot);
    MethodInfo askName = typeof(CapriceForever.Desktop.Views.FilesWindow).GetMethod("AskName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    askName.Invoke(fw, new object[] { "Importer jeu.bin", "JEU", "BIN", 0, null, null, true });
    Pump(500);
    Window nameDlg = fw.OwnedWindows.Last();
    nameDlg.CaptureRenderedFrame()?.Save(filesShot.Replace(".png", "_nom.png"));
    nameDlg.Close();
    Pump(100);
    fw.SetDirectoryTrack(5);
    Pump(800);
    fw.CaptureRenderedFrame()?.Save(filesShot.Replace(".png", "_piste5.png"));
}

// Outils > Fichiers: files dropped on the window (FILESDROP: the files, separated by |): imported on a new disk of
// drive A, the dialog box of the name of each one validated
if (Environment.GetEnvironmentVariable("FILESDROP") is string dropFiles)
{
    Task<int> blank = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, CapriceForever.Core.Disk.BlankDisk.Create(CapriceForever.Core.Disk.BlankDiskFormat.Data), "vierge.dsk");
        return 0;
    });
    while (!blank.IsCompleted)
        Pump(5);
    FilesWindow fw = window.OpenFiles();
    Pump(800);
    Avalonia.Input.DataTransfer transfer = new();
    foreach (string f in dropFiles.Split('|'))
        transfer.Add(Avalonia.Input.DataTransferItem.CreateFile((IStorageFile)Activator.CreateInstance(
            typeof(IStorageFile).Assembly.GetType("Avalonia.Platform.Storage.FileIO.BclStorageFile"), new FileInfo(f))));   // a file of the PC, as a drop gives
    fw.RaiseEvent(new Avalonia.Input.DragEventArgs(Avalonia.Input.DragDrop.DropEvent, transfer, fw, new Point(200, 200), Avalonia.Input.KeyModifiers.None));
    for (int n = 0; n < dropFiles.Split('|').Length; n++)
    {
        Window dlg = null;
        for (int i = 0; i < 300 && dlg == null; i++)
        {
            Pump(10);
            dlg = fw.OwnedWindows.LastOrDefault();
        }
        if (dlg == null)
            break;
        Console.WriteLine("Fenêtre : " + dlg.Title);
        Button okButton = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dlg).OfType<Button>().First(b => b.IsDefault);
        okButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        for (int i = 0; i < 300 && fw.OwnedWindows.Contains(dlg); i++)
            Pump(10);
    }
    Pump(1500);
    Console.WriteLine("Fichiers déposés : " + string.Join(" | ", fw.FileLines));
    fw.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("FILESDROP_SHOT") ?? "/tmp/filesdrop.png");
}

// Outils > Explorateur graphique, the colours (GFXPAL: the image; GFXPAL_IN: a .PAL file to read)
if (Environment.GetEnvironmentVariable("GFXPAL") is string gfxPalShot)
{
    GraphicsExplorerWindow gp = window.OpenGraphicsExplorer();
    Pump(1200);
    string Pal() => $"{(gp.PaletteForTest.Own ? "choisies" : "CPC")} hw [{string.Join(",", gp.PaletteForTest.Hw.Take(4))}] bord {gp.PaletteForTest.Border} rgb1 {gp.PaletteForTest.Pens[1]:X6}";
    Console.WriteLine("Ouverture : " + Pal());
    gp.SetOwnInkForTest(1, 0x0C);         // bright red
    gp.SetOwnInkForTest(0, 0x16);         // green
    Pump(500);
    Console.WriteLine("Stylos changés : " + Pal());
    gp.SavePalForTest("/tmp/test_out.pal");
    byte[] f = File.ReadAllBytes("/tmp/test_out.pal");
    Console.WriteLine($"PAL : {f.Length} octets, mode {f[128]}, stylo0 &{f[131]:X2} x12 {f.Skip(131).Take(12).All(b => b == f[131])}, stylo1 &{f[143]:X2}, bord &{f[128 + 195]:X2}");
    gp.CaptureRenderedFrame()?.Save(gfxPalShot);
    gp.UseCpcColoursForTest();
    Pump(800);
    Console.WriteLine("Couleurs du CPC : " + Pal());
    gp.LoadPalForTest("/tmp/test_out.pal");
    Pump(800);
    Console.WriteLine("Rechargé : " + Pal() + " | " + gp.InfoForTest);
    if (Environment.GetEnvironmentVariable("GFXPAL_IN") is string palIn)
    {
        gp.LoadPalForTest(palIn);
        Pump(800);
        Console.WriteLine("Fichier PAL : " + Pal() + " | " + gp.InfoForTest);
        gp.CaptureRenderedFrame()?.Save(gfxPalShot.Replace(".png", "_in.png"));
    }
}

// Outils > Explorateur graphique, source "Fichier de disquette" (GFXDISK: the image; GFXDISK_A, GFXDISK_B: the disks)
if (Environment.GetEnvironmentVariable("GFXDISK") is string gfxDiskShot)
{
    Task<int> ins = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("GFXDISK_A")), "a.dsk");
        if (Environment.GetEnvironmentVariable("GFXDISK_B") is string b)
            m.InsertDisk(CapriceForever.Core.Host.DiskDrive.B, System.IO.File.ReadAllBytes(b), "b.dsk");
        return 0;
    });
    while (!ins.IsCompleted)
        Pump(5);
    GraphicsExplorerWindow ge = window.OpenGraphicsExplorer();
    Pump(1000);
    ge.SetSourceForTest(1);
    Pump(800);
    (string[] Files, int Selected, int Length, string Info) s1 = ge.SourceStateForTest;
    Console.WriteLine($"A : {string.Join(" | ", s1.Files)} ; choisi {s1.Selected}, {s1.Length} octets, {s1.Info}");
    int pick = Array.FindIndex(s1.Files, f => f.Contains(Environment.GetEnvironmentVariable("GFXDISK_FILE") ?? "~"));
    if (pick >= 0)
    {
        ge.SelectFileForTest(pick);
        Pump(800);
    }
    ge.SetOptionsForTest(1, 0, 0);
    ge.SetSizesForTest(2, 4, 16, 16, 8);
    Pump(800);
    s1 = ge.SourceStateForTest;
    Console.WriteLine($"Fichier {s1.Selected} : {s1.Length} octets, {s1.Info} ; haut-gauche {ge.TopLeftForTest}, blocs {string.Join(",", ge.BlockStateForTest.Items)} acces actif {ge.BlockStateForTest.AccessEnabled}, octets &{ge.DataForTest[0]:X2} &{ge.DataForTest[1]:X2}");
    ge.CaptureRenderedFrame()?.Save(gfxDiskShot);
    ge.SetDriveForTest(1);
    Pump(800);
    s1 = ge.SourceStateForTest;
    Console.WriteLine($"B : {string.Join(" | ", s1.Files.Take(8))} ({s1.Files.Length}) ; choisi {s1.Selected}, {s1.Length} octets, {s1.Info}");
    if (Environment.GetEnvironmentVariable("GFXDISK_PC") is string pcFile)
    {
        foreach (string f in pcFile.Split('|'))
        {
            ge.SetSourceForTest(2);
            Pump(300);
            Task lp = ge.LoadPcFileForTest(f);
            while (!lp.IsCompleted)
                Pump(5);
            Pump(800);
            s1 = ge.SourceStateForTest;
            Console.WriteLine($"PC {System.IO.Path.GetFileName(f)} : {s1.Length} octets, {s1.Info} ; blocs {ge.BlockStateForTest.Items.Length}, octets &{ge.DataForTest[0]:X2} &{ge.DataForTest[1]:X2}");
        }
        ge.CaptureRenderedFrame()?.Save(gfxDiskShot.Replace(".png", "_pc.png"));
    }
    foreach (int drv in new[] { 0, 1 })
    {
        ge.SetSourceForTest(3);
        ge.SetDriveForTest(drv);
        Pump(1000);
        s1 = ge.SourceStateForTest;
        ge.ClickTileForTest(1, 2);
        ge.ShowCursorForTest(0, 0, 0, 0);
        Pump(300);
        Console.WriteLine($"Disquette {drv} : {s1.Length} octets, {s1.Info} ; blocs {ge.BlockStateForTest.Items.Length} | {ge.InfoForTest}");
        if (drv == 0)
            ge.CaptureRenderedFrame()?.Save(gfxDiskShot.Replace(".png", "_disk.png"));
    }
    ge.SetSourceForTest(0);
    Pump(800);
    s1 = ge.SourceStateForTest;
    Console.WriteLine($"RAM : {s1.Length} ; haut-gauche &{ge.TopLeftForTest:X4} acces actif {ge.BlockStateForTest.AccessEnabled}");
}

if (Environment.GetEnvironmentVariable("GFX") is string gfxShot)
{
    MachineProfile prof = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    Task<bool> apg = window.ApplyProfile(prof);
    while (!apg.IsCompleted)
        Pump(10);
    Pump(2500);
    window.Runner.Post(m => m.AutoType("mode 1:ink 0,0:ink 1,24:ink 2,6:ink 3,18:pen 2:?\"CAPRICE FOREVER\"\rfor i=1 to 30:pen 1+(i mod 3):?\"Explorateur \";:next\r"));
    for (int i = 0; i < 100; i++)
    {
        Pump(200);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsAutoTyping);
        while (!q.IsCompleted)
            Pump(5);
        if (!q.Result)
            break;
    }
    Pump(1500);
    GraphicsExplorerWindow gx = window.OpenGraphicsExplorer();
    Pump(1000);
    gx.SetOptionsForTest(0, 1, 0);            // screen addressing: 40 x 25 from &C000
    gx.SetSizesForTest(1, 2, 8, 40, 25);
    Pump(800);
    gx.ClickTileForTest(1, 0);
    gx.ShowCursorForTest(1, 0, 1, 3);
    Pump(400);
    Console.WriteLine($"Ecran : haut-gauche &{gx.TopLeftForTest:X4}, tuile &{gx.SelectedTileForTest:X4}, {gx.LayoutForTest} | {gx.InfoForTest}");
    Task<(byte, byte)> peek = window.Runner.InvokeAsync(m => (m.PeekRam(0xC002), m.PeekRam(0xC003 + 3 * 0x800)));
    while (!peek.IsCompleted)
        Pump(5);
    short[] d = gx.DataForTest;
    Console.WriteLine($"Octets tuile 1 : ligne0 &{d[16]:X2} (RAM &{peek.Result.Item1:X2}), ligne3 x1 &{d[16 + 3 * 2 + 1]:X2} (RAM &{peek.Result.Item2:X2})");
    (uint[] Pixels, int Width, int Height) img = gx.ImageForTest();
    Console.WriteLine($"Image : {img.Width} x {img.Height}");
    gx.CaptureRenderedFrame()?.Save(gfxShot);
    // linear, mode 2, 1 x 8 tiles from &C000, zoom 3
    gx.SetOptionsForTest(3, 0, 2);
    gx.SetSizesForTest(3, 1, 8, 20, 10);
    gx.SetTopLeftForTest(0xC000);
    Pump(800);
    gx.ClickTileForTest(2, 1);
    Pump(300);
    Console.WriteLine($"Lineaire : tuile &{gx.SelectedTileForTest:X4} | {gx.InfoForTest}");
    gx.CaptureRenderedFrame()?.Save(gfxShot.Replace(".png", "_lineaire.png"));
    gx.StepForTest(0x50, true);
    Pump(400);
    Console.WriteLine($"Pas +80 : &{gx.TopLeftForTest:X4}");
    gx.StepForTest(0x10, false);
    Pump(400);
    Console.WriteLine($"Pas -16 : &{gx.TopLeftForTest:X4}");
    gx.SetOptionsForTest(0, 1, 0);
    gx.SetSizesForTest(1, 2, 8, 40, 25);
    gx.SetLinesForTest(false);
    Pump(800);
    gx.ShowCursorForTest(1, 0, 1, 3);
    Console.WriteLine($"Sans lignes : {gx.InfoForTest}");
    gx.CaptureRenderedFrame()?.Save(gfxShot.Replace(".png", "_sans_lignes.png"));
    // tile editor on the "C" of CAPRICE (tile 0, 0)
    gx.SetLinesForTest(true);
    Pump(300);
    gx.ClickTileForTest(0, 0);
    TileEditorWindow ed = gx.OpenEditorForTest(out Func<byte[], Task> applyTile);
    ed.Show(gx);
    Pump(600);
    ed.SetToolForTest(CapriceForever.Desktop.Views.TileEditorWindow.Tool.Pencil);
    ed.ChoosePenForTest(3, false);
    ed.PressForTest(0, 7, false);
    for (int x = 1; x < 8; x++)
        ed.DragForTest(x, 7, false);
    ed.SetToolForTest(CapriceForever.Desktop.Views.TileEditorWindow.Tool.Fill);
    ed.ChoosePenForTest(1, true);
    ed.PressForTest(7, 0, true);
    Console.WriteLine($"Editeur apres remplissage : {string.Join(" ", ed.DataForTest.Select(b => b.ToString("X2")))}");
    ed.UndoForTest();
    Console.WriteLine($"Editeur apres defaire : {string.Join(" ", ed.DataForTest.Select(b => b.ToString("X2")))}");
    ed.SetToolForTest(CapriceForever.Desktop.Views.TileEditorWindow.Tool.Pipette);
    ed.PressForTest(1, 0, true);
    Console.WriteLine($"Pipette : stylos {ed.PensForTest}");
    Task inkTask = ed.SetInkForTest(0, 4);          // pen 0 in blue (hardware 4)
    while (!inkTask.IsCompleted)
        Pump(5);
    Console.WriteLine($"Stylo 0 : {ed.PenColoursForTest[0]:X6}");
    Pump(400);
    ed.CaptureRenderedFrame()?.Save(gfxShot.Replace(".png", "_editeur.png"));
    byte[] bytes = (byte[])ed.DataForTest.Clone();
    ed.Close();
    Task ap2 = applyTile(bytes);
    while (!ap2.IsCompleted)
        Pump(5);
    Pump(500);
    Task<(byte, byte)> line7 = window.Runner.InvokeAsync(m => (m.PeekRam(0xC000 + 7 * 0x800), m.PeekRam(0xC001 + 7 * 0x800)));
    while (!line7.IsCompleted)
        Pump(5);
    Console.WriteLine($"RAM ligne 7 de la tuile : &{line7.Result.Item1:X2} &{line7.Result.Item2:X2} | {gx.InfoForTest}");
    gx.CaptureRenderedFrame()?.Save(gfxShot.Replace(".png", "_apres.png"));
}

if (Environment.GetEnvironmentVariable("MAPPER") is string mapShot)
{
    // decoders on data in memory
    string Dec(byte[] mem, CapriceForever.Core.Host.MapIndexing ix, bool rx = false, bool ry = false, int w = 8, int h = 1)
        => string.Join(",", CapriceForever.Core.Host.MapDecoder.Decode(a => mem[a], mem.Length - 1, 0, w, h, rx, ry, 16, ix).Tiles);
    Console.WriteLine("Octets : " + Dec([1, 2, 3, 4, 5, 6, 7, 8], CapriceForever.Core.Host.MapIndexing.LinearBytes));
    Console.WriteLine("Octets inverse X : " + Dec([1, 2, 3, 4, 5, 6, 7, 8], CapriceForever.Core.Host.MapIndexing.LinearBytes, true));
    Console.WriteLine("Octets inverse Y (4x2) : " + Dec([1, 2, 3, 4, 5, 6, 7, 8], CapriceForever.Core.Host.MapIndexing.LinearBytes, false, true, 4, 2));
    Console.WriteLine("RL0 : " + Dec([1, 0, 5, 2, 3, 4, 5, 6], CapriceForever.Core.Host.MapIndexing.CompressedRL0));
    Console.WriteLine("Mots : " + Dec([0, 1, 0, 2, 1, 3, 0, 4, 0, 5, 0, 6, 0, 7, 0, 8], CapriceForever.Core.Host.MapIndexing.WordsBigEndian));
    Console.WriteLine("Compr+lin : " + Dec([0x83, 1, 2, 3, 0x05, 9, 0, 0], CapriceForever.Core.Host.MapIndexing.CompressedLinear));

    MachineProfile profm = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    Task<bool> apm = window.ApplyProfile(profm);
    while (!apm.IsCompleted)
        Pump(10);
    Pump(2000);
    // 4 tiles of 2 x 8 bytes at &4000 (mode 1): empty, a brick, a diamond, a full block; a map of 24 x 12 at &5000
    Task<int> setup = window.Runner.InvokeAsync(m =>
    {
        GraphicsMemory mem = CapriceForever.Core.Host.GraphicsMemory.Ram;
        string[] brick = ["33333333", "21111111", "21111111", "22222222", "33333333", "11112111", "11112111", "22222222"];
        string[] diamond = ["00033000", "00322300", "03211230", "32111123", "32111123", "03211230", "00322300", "00033000"];
        string[] full = ["11111111", "13333331", "13222231", "13211231", "13211231", "13222231", "13333331", "11111111"];
        string[][] tiles = [null, brick, diamond, full];
        for (int t = 1; t < 4; t++)
            for (int y = 0; y < 8; y++)
                for (int bx = 0; bx < 2; bx++)
                {
                    byte d = 0;
                    for (int p = 0; p < 4; p++)
                        d = CapriceForever.Core.Host.CpcMachine.EncodePixel(d, 1, p, tiles[t][y][bx * 4 + p] - '0');
                    m.WriteGraphics(mem, 0x4000 + t * 16 + y * 2 + bx, d);
                }
        for (int i = 0; i < 16; i++)
            m.WriteGraphics(mem, 0x4000 + i, 0);
        for (int y = 0; y < 12; y++)
            for (int x = 0; x < 24; x++)
            {
                int t = y == 0 || y == 11 || x == 0 || x == 23 ? 1 : (x + y) % 5 == 0 ? 2 : (x * y) % 7 == 3 ? 3 : 0;
                m.WriteGraphics(mem, 0x5000 + y * 24 + x, (byte)t);
            }
        m.SetInk(0, 0x14);
        m.SetInk(1, 0x0E);
        m.SetInk(2, 0x1C);
        m.SetInk(3, 0x0A);
        return 0;
    });
    while (!setup.IsCompleted)
        Pump(5);
    GraphicsExplorerWindow gm = window.OpenGraphicsExplorer();
    Pump(800);
    gm.SetOptionsForTest(2, 0, 2);                 // mode 1, linear, whole RAM
    gm.SetSizesForTest(2, 2, 8, 16, 6);
    gm.SetTopLeftForTest(0x4000);
    Pump(600);
    gm.ClickTileForTest(0, 0);                      // the tiles start at &4000
    gm.SetMapForTest(0x4000, 4, 0x5000, 24, 12, CapriceForever.Core.Host.MapIndexing.LinearBytes, false, false);
    Pump(200);
    Console.WriteLine($"Champs : {gm.MapFieldsForTest}");
    gm.SetPreviewForTest(true);
    Pump(900);
    gm.SelectCellForTest(5, 0);
    Pump(200);
    Console.WriteLine($"Apercu : {string.Join("", gm.MapTilesForTest.Take(24))} | {gm.InfoForTest}");
    (uint[] Pixels, int Width, int Height) img = gm.ImageForTest();
    Console.WriteLine($"Image de la carte : {img.Width} x {img.Height}");
    gm.CaptureRenderedFrame()?.Save(mapShot);
    gm.SetPreviewForTest(false);
    Pump(600);
    gm.CaptureRenderedFrame()?.Save(mapShot.Replace(".png", "_tuiles.png"));
}

if (Environment.GetEnvironmentVariable("BLOCKS") is string blockShot)
{
    MachineProfile p6128 = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    Task<bool> apb = window.ApplyProfile(p6128);
    while (!apb.IsCompleted)
        Pump(10);
    Pump(2000);
    // a pattern at &4000 of the second block of 64 KB (bank 5 of the 6128), not seen by the Z80
    Task<(int RamBlocks, byte, byte)> wr = window.Runner.InvokeAsync(m =>
    {
        for (int i = 0; i < 0x800; i++)
            m.WriteGraphics(CapriceForever.Core.Host.GraphicsMemory.Ram, 0x4000 + i, (byte)(i % 3 == 0 ? 0xFF : i % 3 == 1 ? 0xF0 : 0x0F), 1);
        return (m.RamBlocks, m.PeekZ80(0x4000), m.ReadGraphics(CapriceForever.Core.Host.GraphicsMemory.Ram, 0x4000, 1));
    });
    while (!wr.IsCompleted)
        Pump(5);
    Console.WriteLine($"6128 : blocs {wr.Result.Item1}, Z80 &4000 = &{wr.Result.Item2:X2}, bloc 1 &4000 = &{wr.Result.Item3:X2}");
    GraphicsExplorerWindow gb = window.OpenGraphicsExplorer();
    Pump(800);
    gb.SetOptionsForTest(2, 0, 0);
    gb.SetSizesForTest(2, 2, 8, 16, 6);
    gb.SetTopLeftForTest(0x4000);
    Pump(500);
    Console.WriteLine($"Explorateur avant : {string.Join(",", gb.BlockStateForTest.Items)} bloc {gb.BlockStateForTest.Block}, octet0 &{gb.DataForTest[0]:X2}");
    gb.SetBlockForTest(1);
    Pump(700);
    (int Block, string[] Items, bool AccessEnabled, int Access) st = gb.BlockStateForTest;
    Console.WriteLine($"Explorateur bloc 1 : acces {st.Access} actif {st.AccessEnabled}, octets &{gb.DataForTest[0]:X2} &{gb.DataForTest[1]:X2} &{gb.DataForTest[2]:X2}");
    gb.CaptureRenderedFrame()?.Save(blockShot);

    // debugger: paused, block 1, assemble at &4000 of block 1
    window.SetPaused(true);
    Pump(300);
    DebuggerWindow dbg = window.OpenDebugger();
    Pump(800);
    Task setb = dbg.SetBlockForTest(1);
    while (!setb.IsCompleted)
        Pump(5);
    Pump(300);
    Console.WriteLine($"Debogueur en pause : {dbg.BlockStateForTest.Block}/{dbg.BlockStateForTest.Blocks} [{string.Join(",", dbg.BlockStateForTest.Items)}] actif {dbg.BlockStateForTest.Enabled} | {dbg.MemoryLabelForTest}");
    Task<string> asm = dbg.AssembleForTest(0x4000, "ld a,#2a");
    while (!asm.IsCompleted)
        Pump(5);
    Pump(300);
    Task<(byte, byte, byte)> chk = window.Runner.InvokeAsync(m => (m.ReadGraphics(CapriceForever.Core.Host.GraphicsMemory.Ram, 0x4000, 1), m.ReadGraphics(CapriceForever.Core.Host.GraphicsMemory.Ram, 0x4001, 1), m.PeekZ80(0x4000)));
    while (!chk.IsCompleted)
        Pump(5);
    Console.WriteLine($"Assemble dans le bloc 1 : {asm.Result} | RAM bloc 1 &{chk.Result.Item1:X2} &{chk.Result.Item2:X2}, Z80 &{chk.Result.Item3:X2} | 1re ligne {dbg.LinesForTest[0].Address:X4} {dbg.LinesForTest[0].Text}");
    dbg.CaptureRenderedFrame()?.Save(blockShot.Replace(".png", "_debogueur.png"));
    window.SetPaused(false);
    Pump(900);
    Console.WriteLine($"Debogueur en marche : bloc {dbg.BlockStateForTest.Block} actif {dbg.BlockStateForTest.Enabled} | {dbg.MemoryLabelForTest}");
    // 464: a single block
    MachineProfile p464b = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 464 UK")).Clone();
    Task<bool> ap4 = window.ApplyProfile(p464b);
    while (!ap4.IsCompleted)
        Pump(10);
    Pump(1500);
    gb.SetTopLeftForTest(0x4010);
    Pump(800);
    Console.WriteLine($"464 : explorateur [{string.Join(",", gb.BlockStateForTest.Items)}] bloc {gb.BlockStateForTest.Block}, debogueur [{string.Join(",", dbg.BlockStateForTest.Items)}]");
}

if (Environment.GetEnvironmentVariable("ACTIONREPLAY") is string arShot)
{
    MachineProfile par = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    Task<bool> apar = window.ApplyProfile(par);
    while (!apar.IsCompleted)
        Pump(10);
    Pump(2000);
    void Type(string t)
    {
        window.Runner.Post(m => m.AutoType(t));
        for (int i = 0; i < 100; i++)
        {
            Pump(150);
            Task<bool> q = window.Runner.InvokeAsync(m => m.IsAutoTyping);
            while (!q.IsCompleted)
                Pump(5);
            if (!q.Result)
                break;
        }
        Pump(400);
    }
    Type("poke &9000,5\r");
    ActionReplayWindow ar = window.OpenActionReplay();
    Pump(800);
    void Wait(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    Wait(ar.ResetForTest());
    Console.WriteLine($"Depart : {ar.CountForTest}");
    Type("poke &9000,4\r");
    Wait(ar.FilterForTest(CapriceForever.Core.Cheats.ActionReplayFilter.Lower));
    Console.WriteLine($"Plus petit : {ar.CountForTest}");
    Pump(500);
    Wait(ar.FilterForTest(CapriceForever.Core.Cheats.ActionReplayFilter.Equal));
    Console.WriteLine($"Egal : {ar.CountForTest}");
    Type("poke &9000,3\r");
    Wait(ar.FilterForTest(CapriceForever.Core.Cheats.ActionReplayFilter.Lower));
    Console.WriteLine($"Plus petit : {ar.CountForTest}");
    Wait(ar.FilterForTest(CapriceForever.Core.Cheats.ActionReplayFilter.Equal, 3));
    Console.WriteLine($"Egal a 3 : {ar.CountForTest} -> {string.Join(" | ", ar.ShownForTest)}");
    int idx = Array.FindIndex(ar.ShownForTest, x => x.StartsWith("&9000"));
    ar.SelectForTest(Math.Max(0, idx));
    Task<bool> bpt = ar.BreakpointForTest();
    Wait(bpt);
    Console.WriteLine($"Point d'arret : {bpt.Result} | {ar.StatusForTest}");
    ar.Activate();
    Wait(ar.PokeForTest(9));
    Task<byte> pk = window.Runner.InvokeAsync(m => m.PeekZ80(0x9000));
    Wait(pk);
    Console.WriteLine($"Poke : {ar.StatusForTest} | &9000 = {pk.Result}");
    Pump(300);
    ar.CaptureRenderedFrame()?.Save(arShot);
}

if (Environment.GetEnvironmentVariable("PRINTER") is string printFile)
{
    MachineProfile ppr = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    Task<bool> appr = window.ApplyProfile(ppr);
    while (!appr.IsCompleted)
        Pump(10);
    Pump(2000);
    void TypeP(string t)
    {
        window.Runner.Post(m => m.AutoType(t));
        for (int i = 0; i < 200; i++)
        {
            Pump(150);
            Task<bool> q = window.Runner.InvokeAsync(m => m.IsAutoTyping);
            while (!q.IsCompleted)
                Pump(5);
            if (!q.Result)
                break;
        }
    }
    // not redirected: printing does not block
    TypeP("print #8,\"perdu\":print \"ok1\"\r");
    Pump(1500);
    Console.WriteLine($"Redirection : {window.StartPrinter(printFile)}");
    Pump(300);
    TypeP("print #8,\"Hello world!\"\rfor i=1 to 3:print #8,\"Ligne\";i:next\r");
    Pump(4000);
    MenuItem menu = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window).OfType<Avalonia.Controls.MenuItem>().First(x => x.Name == "PrinterRedirectItem");
    Console.WriteLine($"Coche : {menu.IsChecked}, octets {window.PrinterBytesForTest}");
    window.StopPrinter();
    Pump(500);
    TypeP("print #8,\"apres\":print \"ok2\"\r");
    Pump(1500);
    Console.WriteLine($"Coche apres : {menu.IsChecked}");
    Console.WriteLine("Fichier : [" + System.IO.File.ReadAllText(printFile).Replace("\r", "\\r").Replace("\n", "\\n") + "]");
    // Voir la sortie: the window shows the text since the start, and what arrives (printer online while it is open)
    PrinterWindow pw = window.OpenPrinterWindow();
    Pump(600);
    TypeP("print #8,\"Vu dans la fenetre\"\rfor i=1 to 14:print #8,string$(90,48+i mod 10):next\r");
    Pump(16000);
    string[] lines = pw.TextForTest.Split('\n');
    Console.WriteLine($"Fenetre : {lines.Length - 1} lignes, debut [{lines[0]}], 5e [{lines[4]}], derniere longueur {lines[^2].Length}");
    Console.WriteLine("Fichier apres la fenetre : " + System.IO.File.ReadAllText(printFile).Length + " octets");
    pw.CaptureRenderedFrame()?.Save(printFile + "_fenetre.png");
    pw.TextBoxForTest.Focus();
    TextBox tb = pw.TextBoxForTest;
    Point pt = tb.TranslatePoint(new Avalonia.Point(100, 40), pw).Value;
    pw.MouseMove(pt, Avalonia.Input.RawInputModifiers.None);
    Pump(400);
    Console.WriteLine($"Focus : {tb.IsFocused}, survol : {tb.IsPointerOver}");
    pw.CaptureRenderedFrame()?.Save(printFile + "_focus.png");
    window.CaptureRenderedFrame()?.Save(printFile + ".png");
}

if (Environment.GetEnvironmentVariable("IOEDIT") is string ioShot)
{
    MachineProfile pio = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    Task<bool> apio = window.ApplyProfile(pio);
    while (!apio.IsCompleted)
        Pump(10);
    Pump(2000);
    IoEditorWindow io = window.OpenIoEditor();
    Pump(800);
    void W(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    foreach ((ushort port, byte val, bool outp) in new (ushort, byte, bool)[] { (0x7F00, 0x8D, true), (0x7F00, 0x54, true), (0xBC00, 12, true), (0xBD00, 0x30, true),
                                                                     (0xDF00, 7, true), (0xF782, 0x82, true), (0xF500, 0, false), (0xFB7E, 0, false), (0xEF00, 0x41, true) })
    {
        W(io.SetForTest(port, val, outp));
        Console.WriteLine($"{(outp ? "OUT" : "IN ")} &{port:X4},&{val:X2} -> {io.OperationsForTest.Replace(Environment.NewLine, " / ")}");
    }
    // the instruction at PC: ld bc,#7F10 / out (c),c at &9000, one step
    window.SetPaused(true);
    Pump(300);
    Task<int> prep = window.Runner.InvokeAsync(m =>
    {
        byte[] code = [0x01, 0x10, 0x7F, 0xED, 0x49, 0x18, 0xFE];
        for (int i = 0; i < code.Length; i++)
            m.PokeZ80((ushort)(0x9000 + i), code[i]);
        m.SetRegister("PC", 0x9000);
        m.StepInstruction();
        return 0;
    });
    W(prep);
    W(io.PeekForTest());
    Pump(300);
    Console.WriteLine($"Instruction a PC : {io.StateForTest} -> {io.OperationsForTest.Replace(Environment.NewLine, " / ")}");
    io.CaptureRenderedFrame()?.Save(ioShot);
    window.SetPaused(false);
}

if (Environment.GetEnvironmentVariable("CDTVIEW") is string cdtShot)
{
    void W2(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    byte[] cdt = System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("CDTVIEW_FILE"));
    W2(window.Runner.InvokeAsync(m =>
    {
        m.InsertTape(cdt, "1942.cdt");
        return 0;
    }));
    CdtViewerWindow cv = window.OpenCdtViewer();
    Pump(1200);
    CdtTapeInfo tape = cv.TapeForTest;
    Console.WriteLine($"Cassette : {tape.Name}, CDT {tape.IsCdt}, {tape.Blocks.Count} blocs, {tape.TotalMs} ms, bloc lu {tape.CurrentBlock}");
    foreach (CdtBlockInfo b in tape.Blocks.Take(8))
        Console.WriteLine($"  {b.Index + 1}: &{b.Id:X2} {b.Label} ({b.Length} octets, {b.OffsetMs} ms)");
    int withHeader = tape.Blocks.FindIndex(b => b.Label.Contains("Fichier"));
    cv.SelectForTest(withHeader);
    Pump(600);
    CdtBlockDetail det = cv.DetailForTest;
    Console.WriteLine($"Bloc {withHeader + 1} : {det.FullLabel}, donnees {det.Data?.Length}, en-tete {det.Header != null}, parametres {det.Params?.Length}");
    Console.WriteLine("Infos : " + cv.InfoTextForTest.Replace(Environment.NewLine, " | "));
    Console.WriteLine("En-tete : " + cv.HeaderTextForTest.Replace(Environment.NewLine, " | "));
    Console.WriteLine("Donnees : " + cv.DataTextForTest.Split(Environment.NewLine)[0]);
    cv.CaptureRenderedFrame()?.Save(cdtShot);
    cv.ShowTabForTest(2);
    Pump(300);
    cv.CaptureRenderedFrame()?.Save(cdtShot.Replace(".png", "_entete.png"));
    cv.ShowTabForTest(1);
    Pump(300);
    cv.CaptureRenderedFrame()?.Save(cdtShot.Replace(".png", "_donnees.png"));
    // the selected block becomes the next one played
    W2(cv.PlayFromSelectedForTest());
    Task<int> cur = window.Runner.InvokeAsync(m => m.CurrentTapeBlock);
    W2(cur);
    Console.WriteLine($"Lire a partir du bloc {withHeader + 1} : bloc lu = {cur.Result + 1} | {cv.StatusForTest}");
    // timings of the turbo block
    Task<bool> ap = cv.ApplyParamsForTest([1000, 400, 400, 500, 1000, 4096]);
    W2(ap);
    Console.WriteLine($"Parametres : {ap.Result} -> {cv.InfoTextForTest.Split(Environment.NewLine)[4]}");
}

if (Environment.GetEnvironmentVariable("CONVERT") is string convDir)
{
    void W3(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    System.IO.Directory.CreateDirectory(convDir);
    string src = Environment.GetEnvironmentVariable("CONVERT_FILE");
    // the &11 data of a CDT, read by the engine
    System.Collections.Generic.List<byte[]> Blocks11(string file)
    {
        byte[] bytes = System.IO.File.ReadAllBytes(file);
        Task<List<byte[]>> t = window.Runner.InvokeAsync(m =>
        {
            m.InsertTape(bytes, System.IO.Path.GetFileName(file));
            CdtTapeInfo info = m.GetCdtInfo();
            return info.Blocks.Where(b => b.Id == 0x11).Select(b => m.GetCdtBlock(b.Index).Data).ToList();
        });
        W3(t);
        return t.Result;
    }
    ConvertTapeWindow ct = window.OpenConvertTape();
    Pump(500);
    void Conv(string from, int format, int method, string to)
    {
        ct.SetForTest(from, format, method, 1, to);
        Task t = ct.ConvertForTest();
        W3(t);
        Console.WriteLine($"{System.IO.Path.GetFileName(from)} -> {System.IO.Path.GetFileName(to)} : {ct.StatusForTest}");
    }
    string wav = System.IO.Path.Combine(convDir, "1942.wav"), fromWav = System.IO.Path.Combine(convDir, "1942_wav.cdt");
    string direct = System.IO.Path.Combine(convDir, "1942_direct.cdt"), csw = System.IO.Path.Combine(convDir, "1942.csw");
    string fromCsw = System.IO.Path.Combine(convDir, "1942_csw.cdt"), fromCdt = System.IO.Path.Combine(convDir, "1942_cdt.cdt");
    Conv(src, 0, 0, wav);
    Conv(wav, 1, 0, fromWav);
    Conv(src, 1, 1, direct);
    Conv(src, 2, 0, csw);
    Conv(csw, 1, 0, fromCsw);
    Conv(src, 1, 0, fromCdt);
    List<byte[]> orig = Blocks11(src);
    foreach ((string name, string file) in new[] { ("WAV -> CDT", fromWav), ("CSW -> CDT", fromCsw), ("CDT -> CDT", fromCdt) })
    {
        List<byte[]> got = Blocks11(file);
        int same = 0;
        for (int i = 0; i < Math.Min(orig.Count, got.Count); i++)
            if (orig[i].AsSpan().SequenceEqual(got[i]))
                same++;
        Console.WriteLine($"{name} : {got.Count} blocs &11 (original {orig.Count}), identiques {same}");
    }
    // the direct recording: the engine reads it (duration)
    Task<(int Count, uint TotalMs)> dinfo = window.Runner.InvokeAsync(m =>
    {
        m.InsertTape(System.IO.File.ReadAllBytes(direct), "d.cdt");
        CdtTapeInfo i = m.GetCdtInfo();
        return (i.Blocks.Count, i.TotalMs);
    });
    W3(dinfo);
    Console.WriteLine($"Direct : {dinfo.Result.Count} blocs, {dinfo.Result.TotalMs} ms");
    ct.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(convDir, "fenetre.png"));
    // RUN"" from the CDT made from the WAV, on a 464 (turbo): the game loads up to its menu
    MachineProfile p464c = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 464 UK")).Clone();
    Task<bool> ap4c = window.ApplyProfile(p464c);
    while (!ap4c.IsCompleted)
        Pump(10);
    Pump(1500);
    byte[] cdtBytes = System.IO.File.ReadAllBytes(fromWav);
    W3(window.Runner.InvokeAsync(m =>
    {
        m.InsertTape(cdtBytes, "1942_wav.cdt");
        return 0;
    }));
    window.Runner.Post(m => m.AutoType("run\"\"\r"));
    Pump(1500);
    window.Runner.Post(m => m.AutoType(" "));            // "Press PLAY then any key"
    W3(window.Runner.InvokeAsync(m =>
    {
        m.PlayTape();
        return 0;
    }));
    window.Runner.Turbo = true;
    for (int i = 0; i < 60; i++)
    {
        Pump(1000);
        if (i == 20)
            window.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(convDir, "load20.png"));
    }
    window.Runner.Turbo = false;
    Task<int> tb = window.Runner.InvokeAsync(m => m.CurrentTapeBlock);
    W3(tb);
    Console.WriteLine($"RUN depuis le CDT converti du WAV : bloc lu {tb.Result + 1}");
    window.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(convDir, "load.png"));
}

if (Environment.GetEnvironmentVariable("LANG_TEST") is string langShot)
{
    // File > Language: the menus, the status bar and the tool windows open change at once
    string Menus() => string.Join(" | ", window.MainMenuForTest.Items.OfType<Avalonia.Controls.MenuItem>().Select(i => i.Header?.ToString()));
    window.OpenDebugger();
    Pump(800);
    Console.WriteLine("Langues : " + window.LanguageMenuForTest);
    Console.WriteLine("Menus : " + Menus());
    foreach (string code in new[] { "en", "de", "es", "fr" })
    {
        window.SetLanguage(code);
        Pump(1200);
        Window dbg = CapriceForever.Desktop.Views.WindowPlacement.Find("Debogueur");
        Console.WriteLine($"{code} : {Menus()}");
        Console.WriteLine($"     état : {window.StatusForTest} ; débogueur : {(dbg as Avalonia.Controls.Window)?.Title}");
        window.CaptureRenderedFrame()?.Save(langShot.Replace(".png", $"_{code}.png"));
        (dbg as Avalonia.Controls.Window)?.CaptureRenderedFrame()?.Save(langShot.Replace(".png", $"_{code}_debogueur.png"));
    }
    WindowPlacement.Find("Debogueur")?.Close();
}

if (Environment.GetEnvironmentVariable("TOUCH") is string touchShot)
{
    void W9(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    Pump(1500);
    window.ShowVirtualKeyboard(true);
    window.ShowTouchJoystick(true);
    Pump(500);
    Console.WriteLine("820x660 : " + window.KeyboardPlacementForTest);
    CpcVirtualKeyboard kb = window.VirtualKeyboardForTest;
    // a phone in portrait (Android, iOS): the keyboard below the screen with the pad and the cursors under the main block
    Window phone = new() { Width = 400, Height = 270, Content = new CpcVirtualKeyboard { Stacked = true, Layout = 1 } };
    phone.Show();
    Pump(300);
    phone.CaptureRenderedFrame()?.Save(touchShot + "_phone_portrait.png");
    phone.Close();
    // the keyboard of the phone (button hidden on a PC): what the box gets after its 8 spaces goes to the CPC, a space
    // taken away is DEL
    Console.WriteLine("Bouton clavier du téléphone (PC) : " + window.PhoneKeyboardButtonShownForTest);
    const string sentinel = "        ";
    window.PhoneKeyboardForTest();
    Pump(300);
    foreach (string t in new[] { sentinel + "print", sentinel + " 6*7x", sentinel[1..], sentinel + "\n", sentinel + "é" })
    {
        window.PhoneTextForTest(t);
        Pump(100);
    }
    Console.WriteLine("Clavier du téléphone : " + window.PhoneTypedForTest);
    Console.WriteLine("Focus : " + window.PhoneInputFocusedForTest + ", clavier visuel : " + window.SettingsForTest.VirtualKeyboard);
    Pump(5000);
    window.CaptureRenderedFrame()?.Save(touchShot + "_phone_typed.png");
    window.ShowVirtualKeyboard(true);
    Pump(300);
    foreach (string label in new[] { "b", "o", "r", "d", "e", "r", "" })
    {
        if (!kb.TapForTest(label))
            Console.WriteLine("touche introuvable : '" + label + "'");
        Pump(120);
        kb.ReleaseForTest();
        Pump(120);
    }
    if (!kb.TapForTest("6"))
    {
        // AZERTY: the digits are shifted
        kb.TapForTest("SHIFT");
        Pump(50);
        if (!kb.TapForTest("6"))
            Console.WriteLine("touche 6 introuvable");
    }
    Pump(120);
    kb.ReleaseForTest();
    Pump(120);
    kb.TapForTest("RET");
    Pump(120);
    kb.ReleaseForTest();
    Pump(800);
    window.CaptureRenderedFrame()?.Save(touchShot.Replace(".png", "_paysage.png"));
    // joystick: up-left on the stick + fire 1
    TouchJoystick tj = window.TouchJoystickForTest;
    Point c = tj.StickCentreForTest;
    double r = tj.StickRadiusForTest;
    tj.TouchForTest(1, new Avalonia.Point(c.X - r * 0.5, c.Y - r * 0.5), true);
    tj.TouchForTest(2, tj.Fire1CentreForTest, true);
    Pump(300);
    Task<byte> line9 = window.Runner.InvokeAsync(m =>
    {
        unsafe
        {
            return m.NativeCPC->keyboard_matrix[9];
        }
    });
    W9(line9);
    Console.WriteLine($"Joystick tactile : masque {tj.Mask}, ligne 9 de la matrice &{line9.Result:X2} (attendu &EA : haut, gauche, feu 1)");
    window.CaptureRenderedFrame()?.Save(touchShot.Replace(".png", "_joystick.png"));
    tj.TouchForTest(1, default, false);
    tj.TouchForTest(2, default, false);
    Pump(300);
    Task<byte> line9b = window.Runner.InvokeAsync(m =>
    {
        unsafe
        {
            return m.NativeCPC->keyboard_matrix[9];
        }
    });
    W9(line9b);
    Console.WriteLine($"Relâché : ligne 9 &{line9b.Result:X2}");
    window.Width = 480;
    window.Height = 860;
    Pump(800);
    Console.WriteLine("480x860 : " + window.KeyboardPlacementForTest);
    window.CaptureRenderedFrame()?.Save(touchShot.Replace(".png", "_portrait.png"));
    // ◀ of the keyboard: the keyboard and the menu hidden, ▶ over the screen; ▶: shown again
    void Click(Avalonia.Controls.Control c)
    {
        Point pt = c.TranslatePoint(new Avalonia.Point(c.Bounds.Width / 2, c.Bounds.Height / 2), window).Value;
        window.MouseDown(pt, MouseButton.Left);
        window.MouseUp(pt, MouseButton.Left);
        Pump(500);
    }
    Click(window.VirtualKeyboardForTest.HideKeyForTest);
    Control showBtn = window.ShowChromeButtonForTest;
    Console.WriteLine($"Après ◀ : clavier {window.KeyboardPlacementForTest}, ▶ {(showBtn.IsVisible ? $"{showBtn.Bounds.Width:0}x{showBtn.Bounds.Height:0}" : "caché")}");
    window.CaptureRenderedFrame()?.Save(touchShot.Replace(".png", "_cache.png"));
    Click(showBtn);
    Console.WriteLine($"Après ▶ : clavier {window.KeyboardPlacementForTest}, ▶ {(showBtn.IsVisible ? "visible" : "caché")}");
    window.SetTouchTransparency(75);
    window.ShowVirtualKeyboard(false);
    window.ShowTouchJoystick(false);
}

if (Environment.GetEnvironmentVariable("BASFOLLOW") is string followShot)
{
    void W8(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    Pump(1500);
    System.Text.StringBuilder prog = new("1 a=65:c%=66:d%=300:e=7.5\r");
    for (int n = 2; n <= 45; n++)
        prog.Append(n).Append("'\r");
    prog.Append("99 GOTO 99\rrun\r");
    window.Runner.Post(m => m.AutoType(prog.ToString()));
    Pump(300);
    while (window.Runner.IsAutoTyping)
        Pump(200);
    Pump(1000);
    BasicDebuggerWindow fw = window.OpenBasicDebugger();
    Pump(800);
    W8(fw.RefreshForTest());
    Console.WriteLine(fw.VariablesForTest);
    fw.SelectedTab = 2;
    Pump(800);
    W8(fw.RefreshForTest());
    Pump(500);
    Console.WriteLine($"Défilement du code : {fw.CodeScrollForTest}");
    fw.CaptureRenderedFrame()?.Save(followShot);
}

if (Environment.GetEnvironmentVariable("BASDEBUG") is string basShot)
{
    void W7(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    Pump(1500);
    window.Runner.Post(m => m.AutoType("10 a=1.5:b%=-2:nom$=\"caf{\":DIM t(3),u%(2,1),v$(2):u%(1,1)=7:v$(1)=\"zz\"\r20 DEF FNd(x)=x*2\r30 FOR i=1 TO 1000:t(1)=i/3:NEXT:GOTO 30\rrun\r"));
    Pump(300);
    while (window.Runner.IsAutoTyping)
        Pump(100);
    Pump(1000);
    BasicDebuggerWindow bw = window.OpenBasicDebugger();
    Pump(800);
    W7(bw.RefreshForTest());
    Pump(200);
    Console.WriteLine(bw.LineForTest);
    Console.WriteLine(bw.InfoForTest);
    Console.WriteLine(bw.VariablesForTest);
    Console.WriteLine(bw.ArraysForTest);
    Console.WriteLine(bw.CodeForTest);
    bw.CaptureRenderedFrame()?.Save(basShot.Replace(".png", "_0.png"));
    bw.SelectedTab = 1;
    Pump(300);
    bw.CaptureRenderedFrame()?.Save(basShot.Replace(".png", "_1.png"));
    bw.SelectedTab = 2;
    Pump(500);
    bw.CaptureRenderedFrame()?.Save(basShot.Replace(".png", "_2.png"));
    bw.SelectedTab = 0;
    bw.AutoRefresh = true;
    string first = bw.VariablesForTest;
    Pump(1500);
    Console.WriteLine("Rafraîchi en permanence : " + (bw.VariablesForTest != first));
    bw.AutoRefresh = false;
    if (Environment.GetEnvironmentVariable("BASDEBUG_DSK") is string bdsk)
    {
        W7(window.Runner.InvokeAsync(m => m.Reset()));
        Pump(2500);
        byte[] dskBytes = System.IO.File.ReadAllBytes(bdsk);
        W7(window.Runner.InvokeAsync(m =>
        {
            m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, dskBytes, "b.dsk");
            return 0;
        }));
        Task<string> lf = window.Runner.InvokeAsync(m => string.Join(",", m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A)?.Files.Select(f => f.FullName) ?? new string[0]));
        W7(lf);
        Console.WriteLine("Fichiers : " + lf.Result);
        Task<string> r = window.Runner.InvokeAsync(m => m.LoadBasicFromDisk(CapriceForever.Core.Host.DiskDrive.A, Environment.GetEnvironmentVariable("BASDEBUG_FILE")));
        W7(r);
        Console.WriteLine("Chargement : " + (r.Result ?? "ok"));
        W7(bw.RefreshForTest());
        Console.WriteLine(bw.CodeForTest);
    }
}

if (Environment.GetEnvironmentVariable("SPEECHTEST") is string speechShot)
{
    void W6(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    MachineProfile sp = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith(Environment.GetEnvironmentVariable("SPEECH_MODEL") ?? "CPC 6128 UK")).Clone();
    sp.Speech = Environment.GetEnvironmentVariable("SPEECH_KIND") == "ssa" ? CapriceForever.Core.Host.SpeechSynthesizer.Ssa1 : CapriceForever.Core.Host.SpeechSynthesizer.DkTronics;
    if (Environment.GetEnvironmentVariable("SPEECH_ROM") is string romSlot)
        sp.UpperROMs[int.Parse(romSlot.Split(':')[0])] = romSlot.Split(':')[1];
    W6(window.ApplyProfile(sp));
    Pump(1500);
    byte[] diskBytes = System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("SPEECH_DSK"));
    W6(window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, diskBytes, "speech.dsk");
        return 0;
    }));
    string[] steps = (Environment.GetEnvironmentVariable("SPEECH_TYPE") ?? "").Split('|');
    int shotIndex = 0;
    foreach (string step in steps)
    {
        if (step.StartsWith("wait"))
        {
            Pump(int.Parse(step[4..]));
            continue;
        }
        if (step == "shot")
        {
            window.CaptureRenderedFrame()?.Save(speechShot.Replace(".png", $"_{shotIndex++}.png"));
            continue;
        }
        window.Runner.Post(m => m.AutoType(step.Replace("~", "\"").Replace("/", "\r").Replace("^", "|")));
        Pump(300);
        while (window.Runner.IsAutoTyping)
            Pump(100);
        Task<int> c = window.Runner.InvokeAsync(m => m.SpokenAllophones);
        W6(c);
        Console.WriteLine($"apres '{step}' : {c.Result} allophones");
    }
    Task<int> cnt = window.Runner.InvokeAsync(m => m.SpokenAllophones);
    W6(cnt);
    Console.WriteLine($"Allophones : {cnt.Result}");
    window.CaptureRenderedFrame()?.Save(speechShot);
}

if (Environment.GetEnvironmentVariable("T2D") is string t2dDir)
{
    void W5(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    System.IO.Directory.CreateDirectory(t2dDir);
    string src = Environment.GetEnvironmentVariable("T2D_FILE");
    Pump(1500);
    // a WAV and a CDT in direct recording made from the tape
    byte[] srcBytes = System.IO.File.ReadAllBytes(src);
    Task<TapePulses> pulses = window.Runner.InvokeAsync(m => m.CdtToPulses(srcBytes));
    W5(pulses);
    string wav = System.IO.Path.Combine(t2dDir, "1942.wav"), direct = System.IO.Path.Combine(t2dDir, "1942_direct.cdt");
    System.IO.File.WriteAllBytes(wav, CapriceForever.Core.Host.TapeConverter.ToWav(pulses.Result, 44100));
    System.IO.File.WriteAllBytes(direct, CapriceForever.Core.Host.TapeConverter.ToCdt(pulses.Result, CapriceForever.Core.Host.CdtMethod.DirectRecording).File);
    TapeToDiskWindow w = window.OpenTapeToDisk();
    Pump(500);
    void One(string from, string to, bool system, bool insert, bool run)
    {
        w.SetForTest(from, to, system, insert, run);
        W5(w.ReadForTest());
        if (Environment.GetEnvironmentVariable("T2D_UNCHECK") is string unchecks)
            foreach (string u in unchecks.Split(','))
                if (int.Parse(u) < w.FileCountForTest)
                    w.CheckForTest(int.Parse(u), false);
        Pump(200);
        W5(w.ConvertForTest());
        Console.WriteLine($"{System.IO.Path.GetFileName(from)} -> {System.IO.Path.GetFileName(to)} : {w.StatusForTest}");
        Console.WriteLine(w.ListForTest);
    }
    One(wav, System.IO.Path.Combine(t2dDir, "wav.dsk"), false, false, false);
    One(direct, System.IO.Path.Combine(t2dDir, "direct.dsk"), true, false, false);
    bool typeIt = Environment.GetEnvironmentVariable("T2D_TYPE") is not null;
    One(src, System.IO.Path.Combine(t2dDir, "1942.dsk"), false, true, !typeIt);
    Pump(300);
    if (Environment.GetEnvironmentVariable("T2D_DISK") is string otherDisk)
    {
        Task<int> ins = window.Runner.InvokeAsync(m =>
        {
            m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(otherDisk), "x.dsk");
            return 0;
        });
        W5(ins);
    }
    if (typeIt)
    {
        Pump(2000);
        window.Runner.Post(m => m.AutoType(Environment.GetEnvironmentVariable("T2D_TYPE").Replace("~", "\"").Replace("/", "\r").Replace("#", "\uE002")));
    }
    w.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(t2dDir, "fenetre.png"));
    if (Environment.GetEnvironmentVariable("T2D_PLAY") != null)
    {
        Pump(3000);
        window.Runner.Post(m => m.AutoType(" "));
        W5(window.Runner.InvokeAsync(m =>
        {
            m.PlayTape();
            return 0;
        }));
    }
    window.Runner.Turbo = !typeIt || Environment.GetEnvironmentVariable("T2D_TURBO") != null;
    Pump(int.Parse(Environment.GetEnvironmentVariable("T2D_WAIT") ?? "15000"));
    window.Runner.Turbo = false;
    Pump(500);
    window.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(t2dDir, "run.png"));
    Console.WriteLine("media : " + window.StatusMediaForTest);
    if (Environment.GetEnvironmentVariable("T2D_SAVEDISK") is string saveDisk)
    {
        Task<byte[]> g = window.Runner.InvokeAsync(m => m.GetDiskImage(CapriceForever.Core.Host.DiskDrive.A));
        W5(g);
        System.IO.File.WriteAllBytes(saveDisk, g.Result);
    }
}

if (Environment.GetEnvironmentVariable("CMDLINE") is string cmdDir)
{
    void W4(System.Threading.Tasks.Task t)
    {
        while (!t.IsCompleted)
            Pump(5);
    }
    System.IO.Directory.CreateDirectory(cmdDir);
    MachineProfile p6128c = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 6128 UK")).Clone();
    Task<bool> apc = window.ApplyProfile(p6128c);
    while (!apc.IsCompleted)
        Pump(10);
    Pump(1500);
    // a binary with its AMSDOS header: writes &42 at &9000 then prints "BIN OK"
    // (it loops at the end: a program started by RUN" resets the CPC when it returns)
    byte[] code = [0x3E, 0x42, 0x32, 0x00, 0x90, 0x21, 0x14, 0x40, 0x7E, 0xB7, 0x28, 0x06, 0xCD, 0x5A, 0xBB, 0x23, 0x18, 0xF6, 0x18, 0xFE];
    byte[] prog = [.. code, .. System.Text.Encoding.ASCII.GetBytes("BIN OK"), .. new byte[] { 0 }];
    byte[] bin = [.. CapriceForever.Core.Disk.AmsdosHeader.CreateBinary("X", "BIN", prog.Length, 0x4000, 0x4000), .. prog];
    string binPath = System.IO.Path.Combine(cmdDir, "mon prog_1.bin");
    System.IO.File.WriteAllBytes(binPath, bin);
    W4(window.OpenStartupFile(binPath));
    Pump(12000);
    Task<byte> r1 = window.Runner.InvokeAsync(m => m.PeekRam(0x9000));
    W4(r1);
    Console.WriteLine($"BIN avec en-tete : &9000 = &{r1.Result:X2} | {window.StatusMediaForTest}");
    Task<string> cat = window.Runner.InvokeAsync(m =>
    {
        AmsdosFileSystem fs = m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A);
        return fs == null ? "pas de FS" : string.Join(",", fs.Files.Select(f => f.FullName + " " + f.Records)) + " fmt " + fs.Format;
    });
    W4(cat);
    Console.WriteLine("Catalogue : " + cat.Result);
    window.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(cmdDir, "bin.png"));
    // without a header: an ASCII BASIC program
    string ascii = System.IO.Path.Combine(cmdDir, "basic.bin");
    System.IO.File.WriteAllText(ascii, "10 PRINT \"ASCII OK\":POKE &9001,7\r\n");
    W4(window.OpenStartupFile(ascii));
    Pump(12000);
    Task<byte> r2 = window.Runner.InvokeAsync(m => m.PeekRam(0x9001));
    W4(r2);
    Console.WriteLine($"BIN sans en-tete : &9001 = {r2.Result}");
    window.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(cmdDir, "ascii.png"));
    // no extension, and .bas: as a .bin
    string noExt = System.IO.Path.Combine(cmdDir, "sansext");
    System.IO.File.WriteAllText(noExt, "10 POKE &9002,9\r\n");
    W4(window.OpenStartupFile(noExt));
    Pump(12000);
    Task<byte> r3 = window.Runner.InvokeAsync(m => m.PeekRam(0x9002));
    W4(r3);
    Console.WriteLine($"Sans extension : &9002 = {r3.Result} | {window.StatusMediaForTest}");
    string bas = System.IO.Path.Combine(cmdDir, "prog.bas");
    System.IO.File.WriteAllText(bas, "10 POKE &9003,11\r\n");
    W4(window.OpenStartupFile(bas));
    Pump(12000);
    Task<byte> r4 = window.Runner.InvokeAsync(m => m.PeekRam(0x9003));
    W4(r4);
    Console.WriteLine($".bas : &9003 = {r4.Result} | {window.StatusMediaForTest}");
    // a folder: its files on a disk, started (the auto-start finds DISC.BAS)
    string folder = System.IO.Path.Combine(cmdDir, "Mon dossier");
    if (System.IO.Directory.Exists(folder))
        System.IO.Directory.Delete(folder, true);
    System.IO.Directory.CreateDirectory(folder);
    System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "disc.bas"), "10 RUN\"SUITE\"\r\n");
    System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "suite.bas"), "10 POKE &9005,17\r\n");
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "data.bin"), new byte[5000]);
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "data.b_n"), new byte[100]);
    W4(window.OpenStartupFile(folder));
    Pump(16000);
    Task<(int, byte, string)> r5 = window.Runner.InvokeAsync(m => (0, m.PeekRam(0x9005),
        string.Join(",", m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A).Files.Select(f => $"{f.FullName}:{f.SizeKB}"))));
    W4(r5);
    Console.WriteLine($"Dossier (DISC.BAS lance SUITE.BAS) : &9005 = {r5.Result.Item2}, fichiers {r5.Result.Item3} | {window.StatusMediaForTest}");
    window.CaptureRenderedFrame()?.Save(System.IO.Path.Combine(cmdDir, "dossier.png"));
    // too big: nothing done
    string big = System.IO.Path.Combine(cmdDir, "Gros");
    System.IO.Directory.CreateDirectory(big);
    for (int i = 0; i < 4; i++)
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(big, $"f{i}.bin"), new byte[50 * 1024]);
    W4(window.OpenStartupFile(big));
    Pump(300);
    Console.WriteLine($"Dossier trop gros : message {window.OwnedWindows.Count > 0}, lecteur A {window.StatusMediaForTest}");
    foreach (Window w in window.OwnedWindows.ToList())
        w.Close();
    Pump(200);
    // a disk: inserted in A
    W4(window.OpenStartupFile(Environment.GetEnvironmentVariable("FILES_DSK")));
    Pump(800);
    Console.WriteLine($"DSK : {window.StatusMediaForTest}");
    // an unknown file
    W4(window.OpenStartupFile(System.IO.Path.Combine(cmdDir, "absent.dsk")));
    Pump(300);
    Console.WriteLine("Fichier absent : message affiche = " + (window.OwnedWindows.Count > 0));
    foreach (Window w in window.OwnedWindows.ToList())
        w.Close();
}

if (Environment.GetEnvironmentVariable("CMDLINE_ARG") is string startArg)
{
    Pump(14000);
    Console.WriteLine($"Ligne de commande [{System.IO.Path.GetFileName(startArg)}] : {window.StatusMediaForTest}");
    window.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("CMDLINE_SHOT") ?? "/tmp/cmdline.png");
}

// Disques > Lecteur A / B > Insérer un répertoire (INSERTFOLDER: the folder, the same one in both drives;
// INSERTFOLDER_SHOT: the capture): the disks made, the machine not reset and nothing started
if (Environment.GetEnvironmentVariable("INSERTFOLDER") is string insertDir)
{
    Pump(3000);                                         // the BASIC prompt
    window.Runner.Post(m => m.AutoType("PRINT 1234\n"));
    Pump(1500);
    foreach (int drive in new[] { 0, 1 })
    {
        Task t = window.InsertFolderForTest(drive, insertDir);
        for (int i = 0; i < 300 && !t.IsCompleted; i++)
            Pump(10);
    }
    Pump(2000);
    Console.WriteLine($"Insérer un répertoire : {window.StatusMediaForTest}");
    window.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("INSERTFOLDER_SHOT") ?? "/tmp/insertfolder.png");
}

// Disques > Insérer des disquettes (INSERTDISKS: the files, separated by |; INSERTDISKS_SHOT: the capture of the
// message about the disks not inserted)
if (Environment.GetEnvironmentVariable("INSERTDISKS") is string insertDisks)
{
    Pump(2000);
    Task t = window.InsertDisks(insertDisks.Split('|'));
    for (int i = 0; i < 300 && !t.IsCompleted; i++)
        Pump(10);
    Pump(500);
    Console.WriteLine($"Insérer des disquettes : {window.StatusMediaForTest}");
    foreach (Window w in window.OwnedWindows)
    {
        Console.WriteLine("Fenêtre : " + w.Title + " | " + string.Join(" / ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<TextBlock>().Select(x => x.Text).Where(x => !string.IsNullOrEmpty(x))));
        w.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("INSERTDISKS_SHOT") ?? "/tmp/insertdisks.png");
    }
}

// the button A ↔ B over the visual keyboard (KBSWAP: the capture; KBSWAP_A, KBSWAP_B: the disks): a click swaps them
if (Environment.GetEnvironmentVariable("KBSWAP") is string kbSwapShot)
{
    Pump(1500);
    Task t = window.InsertDisks([Environment.GetEnvironmentVariable("KBSWAP_A"), Environment.GetEnvironmentVariable("KBSWAP_B")]);
    for (int i = 0; i < 300 && !t.IsCompleted; i++)
        Pump(10);
    window.ShowVirtualKeyboard(true);
    Pump(800);
    Console.WriteLine($"Avant A ↔ B : {window.StatusMediaForTest}");
    window.CaptureRenderedFrame()?.Save(kbSwapShot);
    Button swap = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Button>().First(b => b.Name == "KbSwapDisksButton");
    swap.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    Pump(800);
    Console.WriteLine($"Après A ↔ B : {window.StatusMediaForTest}");
    window.Width = 412;                                 // portrait: the keyboard under the screen
    window.Height = 880;
    Pump(800);
    window.CaptureRenderedFrame()?.Save(kbSwapShot.Replace(".png", "_portrait.png"));
}

// Son > Enregistrer le son dans un fichier YM (YMREC: the file; YMREC_SHOT: the status bar): BASIC plays 2 notes,
// one with an envelope, the REC YM of the status bar, the stop
if (Environment.GetEnvironmentVariable("YMREC") is string ymPath)
{
    Pump(2500);
    Task start = window.StartYmRecording(ymPath);
    while (!start.IsCompleted)
        Pump(5);
    window.Runner.Post(m => m.AutoType("SOUND 1,284,100,15:ENV 1,=10,600:SOUND 2,142,200,15,1:SOUND 2,190,100,15,1\r"));
    Pump(int.Parse(Environment.GetEnvironmentVariable("YMREC_MS") ?? "9000"));
    Console.WriteLine($"En cours : {window.StatusMediaForTest}");
    window.Width = 1100;                                // the status bar wide enough for REC YM
    window.Height = 700;
    Pump(600);
    window.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("YMREC_SHOT") ?? "/tmp/ymrec.png");
    Button stop = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Button>().First(b => b.Name == "YmStopButton");
    Console.WriteLine($"Bouton : visible {stop.IsVisible}, {(stop.Content as StackPanel)?.Children.OfType<TextBlock>().First().Text}");
    stop.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    for (int i = 0; i < 200 && stop.IsVisible; i++)
        Pump(10);
    Pump(300);
    Console.WriteLine($"Arrêté : bouton visible {stop.IsVisible}, fichier {new FileInfo(ymPath).Length} octets");
    foreach (Window w in window.OwnedWindows)
        Console.WriteLine("Fenêtre : " + w.Title + " | " + string.Join(" / ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<TextBlock>().Select(x => x.Text).Where(x => !string.IsNullOrEmpty(x))));
}

if (Environment.GetEnvironmentVariable("ABOUT") is string aboutShot)
{
    typeof(MainWindow).GetMethod("OnAbout", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
        .Invoke(window, new object[] { null, null });
    Pump(500);
    Console.WriteLine($"Versions : application {MainWindow.AppVersion}, moteur {MainWindow.CoreVersion}");
    window.OwnedWindows.Last().CaptureRenderedFrame()?.Save(aboutShot);
}

if (Environment.GetEnvironmentVariable("CMDLINE_ARGS") is string allArgs)
{
    // Outils > Opérations Albireo open during the run, captured at the end
    AlbireoWindow albireoWin = Environment.GetEnvironmentVariable("ALBIREO_SHOT") != null ? window.OpenAlbireoWindow() : null;
    Pump(int.Parse(Environment.GetEnvironmentVariable("CMDLINE_WAIT") ?? "12000"));
    Task<(byte, bool IsTapePlaying, string)> st = window.Runner.InvokeAsync(m => (m.PeekRam(0x9000), m.IsTapePlaying, m.IsDiskInserted(CapriceForever.Core.Host.DiskDrive.A)
        ? string.Join(",", m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A)?.Files.Select(f => f.FullName) ?? Array.Empty<string>()) : "-"));
    while (!st.IsCompleted)
        Pump(5);
    object kj = typeof(MainWindow).GetField("_settings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(window);
    Console.WriteLine($"Arguments [{allArgs}] : {window.StatusMediaForTest} | &9000=&{st.Result.Item1:X2} cassette lue {st.Result.Item2} | A [{st.Result.Item3}]"
        + $" | turbo {window.Runner.Turbo} clavier-joystick {kj.GetType().GetProperty("KeyboardJoystick").GetValue(kj)}"
        + $" | lecture seule {typeof(MainWindow).Assembly.GetType("CapriceForever.Desktop.AppSettings").GetProperty("ReadOnly").GetValue(null)}"
        + $" | fenetre {window.WindowState}");
    window.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("CMDLINE_SHOT") ?? "/tmp/cmdargs.png");
    if (albireoWin != null)
    {
        Pump(300);
        albireoWin.CaptureRenderedFrame()?.Save(Environment.GetEnvironmentVariable("ALBIREO_SHOT"));
    }
}

if (Environment.GetEnvironmentVariable("PASTE_SHOT") is string pasteShot)
{
    // Entrées > Saisir le contenu du presse-papiers
    Pump(3000);
    string pasteText = "10 PRINT \u201CBonjour, c\u2019est coll\u00E9 !\u201D\r\n20 FOR I=1 TO 3:PRINT I;:NEXT\r\n30 PRINT \"\u00E0 \u00E9 \u00E8 \u00E7 \u00F9 \u20AC\"\r\nLIST\r\nRUN\r\n";
    Task setText = window.Clipboard.SetTextAsync(pasteText);
    while (!setText.IsCompleted)
        Pump(5);
    Task<bool> paste = window.PasteClipboard();
    while (!paste.IsCompleted)
        Pump(5);
    Pump(1500);
    Console.WriteLine($"Saisie : {window.StatusSpeedForTest}  turbo {window.Runner.Turbo}");
    for (int i = 0; i < 600 && window.Runner.IsAutoTyping; i++)
        Pump(100);
    Pump(2000);
    Console.WriteLine($"Fin : turbo {window.Runner.Turbo}  [{window.StatusSpeedForTest}]");
    window.CaptureRenderedFrame()?.Save(pasteShot);
}

if (Environment.GetEnvironmentVariable("MIXER_OUTPUT_SHOT") is string mixShot)
{
    // Son > Mixage > Sortie audio
    Pump(2000);
    Console.WriteLine($"Sortie au démarrage : [{window.Runner.AudioDeviceName}] son {(window.Runner.AudioAvailable ? "actif" : "absent")}");
    MixerWindow mixer = window.OpenMixer();
    Pump(500);
    Console.WriteLine("Choix : " + string.Join(" | ", mixer.OutputsForTest) + $"   (sélection {mixer.OutputIndexForTest})");
    mixer.CaptureRenderedFrame()?.Save(mixShot);
    int pick = int.Parse(Environment.GetEnvironmentVariable("MIXER_OUTPUT_PICK") ?? "-1");
    if (pick >= 0)
    {
        mixer.OutputIndexForTest = pick;
        Pump(1500);
        Console.WriteLine($"Après le choix {pick} : {window.Runner.AudioDeviceName}  son {(window.Runner.AudioAvailable ? "actif" : "absent")}");
    }
    mixer.Close();
    Pump(300);
}

if (Environment.GetEnvironmentVariable("ASPECT_SHOT") is string aspectShot)
{
    // Affichage > Garder aspect ratio, in a wide window
    window.Width = int.Parse(Environment.GetEnvironmentVariable("ASPECT_W") ?? "1200");
    window.Height = int.Parse(Environment.GetEnvironmentVariable("ASPECT_H") ?? "560");
    Pump(2500);
    if (Environment.GetEnvironmentVariable("ASPECT_TYPE") is string aspectType)
    {
        window.Runner.Post(m => m.AutoType(aspectType.Replace("\\n", "\n")));
        Pump(4000);
    }
    CpcScreen screen = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<CapriceForever.Desktop.Views.CpcScreen>().First();
    Console.WriteLine($"Garder : {screen.KeepAspect}  image {screen.ImageRect}");
    window.CaptureRenderedFrame()?.Save(aspectShot.Replace(".png", "_garde.png"));
    screen.KeepAspect = false;
    screen.IntegerScale = Environment.GetEnvironmentVariable("ASPECT_INTEGER") != null;
    Pump(500);
    Console.WriteLine($"Étirée : image {screen.ImageRect}  zone {screen.Bounds.Size}");
    window.CaptureRenderedFrame()?.Save(aspectShot.Replace(".png", "_etiree.png"));
    screen.KeepAspect = true;
}

if (Environment.GetEnvironmentVariable("SHOWMENU_SHOT") is string showMenuShot)
{
    // Affichage > Voir le menu (F1), in full screen
    Pump(2000);
    DockPanel menuBar = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.DockPanel>().First(d => d.Name == "MenuBar");
    window.KeyPressQwerty(Avalonia.Input.PhysicalKey.F11, Avalonia.Input.RawInputModifiers.None);
    Pump(500);
    Console.WriteLine($"Plein écran : {window.WindowState}  menu {menuBar.IsVisible}");
    window.CaptureRenderedFrame()?.Save(showMenuShot.Replace(".png", "_sans.png"));
    window.KeyPressQwerty(Avalonia.Input.PhysicalKey.F1, Avalonia.Input.RawInputModifiers.None);
    Pump(500);
    Console.WriteLine($"Après F1 : menu {menuBar.IsVisible}");
    window.CaptureRenderedFrame()?.Save(showMenuShot.Replace(".png", "_avec.png"));
    window.KeyPressQwerty(Avalonia.Input.PhysicalKey.F1, Avalonia.Input.RawInputModifiers.None);
    Pump(300);
    Console.WriteLine($"Après F1 encore : menu {menuBar.IsVisible}");
    window.KeyPressQwerty(Avalonia.Input.PhysicalKey.F11, Avalonia.Input.RawInputModifiers.None);
    Pump(300);
    Console.WriteLine($"Fenêtre : {window.WindowState}  menu {menuBar.IsVisible}");
}

if (Environment.GetEnvironmentVariable("TOOLWIN") is string toolwin)
{
    // tool windows kept from one start to the next
    Pump(2500);
    string Open() => string.Join(", ", CapriceForever.Desktop.Views.WindowPlacement.OpenKeys.Where(k => k != "Principale"));
    Console.WriteLine($"Au démarrage : [{Open()}]");
    if (toolwin == "ouvrir")
    {
        window.OpenDebugger();
        window.OpenHardware(CapriceForever.Core.Host.HardwareComponent.Crtc);
        window.OpenMixer();
        window.OpenDiskViewer();
        Pump(800);
        Console.WriteLine($"Ouvertes : [{Open()}]");
        window.Close();
        Pump(1500);
        string json = System.IO.File.ReadAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "CapriceForever.NET", "settings.json"));
        int at = json.IndexOf("\"OpenWindows\"");
        Console.WriteLine("settings.json : " + (at < 0 ? "(absent)" : System.Text.RegularExpressions.Regex.Replace(json.Substring(at, Math.Min(160, json.Length - at)), "\\s+", " ")));
    }
}

if (Environment.GetEnvironmentVariable("CMDSPLIT") != null)
{
    List<string> parts = CapriceForever.Desktop.CommandLine.Split("C:\\Jeux\\Caprice.exe /DriveA=\"C:\\Mes jeux\\jeu.dsk\" /Command=\"RUN\"\"DISC.BIN\" /Turbo");
    Console.WriteLine("Decoupage : " + string.Join(" | ", parts.Select(x => $"[{x}]")));
    CommandLine cl = CapriceForever.Desktop.CommandLine.Parse(parts.Skip(1));
    Console.WriteLine($"DriveA [{cl.DriveA}] Command [{cl.Command}] Turbo {cl.Turbo}");
}

if (Environment.GetEnvironmentVariable("PAUSEBTN") is string pauseShot)
{
    Button btn = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.Button>().First(x => x.Name == "PauseButton");
    Pump(300);
    window.CaptureRenderedFrame()?.Save(pauseShot + "_run.png");
    for (int i = 0; i < 2; i++)
    {
        btn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Pump(600);
        Console.WriteLine($"Clic {i + 1} : pause {window.Runner.Paused}");
        if (i == 0)
            window.CaptureRenderedFrame()?.Save(pauseShot + "_pause.png");
    }
}

if (Environment.GetEnvironmentVariable("MEDIATIP") is string tipShot)
{
    Pump(800);
    TextBlock media = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.TextBlock>().First(x => x.Name == "StatusMedia");
    Console.WriteLine("Barre : " + media.Text);
    foreach (string what in new[] { "A: ", "Cassette" })
    {
        int i = media.Text.IndexOf(what);
        if (i < 0)
            continue;
        Rect r = media.TextLayout.HitTestTextPosition(i + 4);
        Point p = media.TranslatePoint(new Point(r.X + 2, r.Y + r.Height / 2), window).Value;
        window.MouseMove(p, RawInputModifiers.None);
        Pump(1200);
        Console.WriteLine($"Survol de « {what.Trim()} » : {Avalonia.Controls.ToolTip.GetTip(media)}");
        if (what == "A: ")
            window.CaptureRenderedFrame()?.Save(tipShot);
        Avalonia.Controls.ToolTip.SetIsOpen(media, false);
        Pump(200);
    }
}

if (Environment.GetEnvironmentVariable("NEWTAPE") is string newTape)
{
    // a 464: new tape, SAVE, Stop (the tape becomes ordinary), then LOAD and RUN
    MachineProfile p464 = CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 464 UK")).Clone();
    Task<bool> ap = window.ApplyProfile(p464);
    while (!ap.IsCompleted)
        Pump(10);
    Pump(2500);
    Task<string> t = window.CreateTape(newTape);
    while (!t.IsCompleted)
        Pump(10);
    void WaitTyping()
    {
        for (int i = 0; i < 100; i++)
        {
            Pump(200);
            Task<bool> q = window.Runner.InvokeAsync(m => m.IsAutoTyping);
            while (!q.IsCompleted)
                Pump(5);
            if (!q.Result)
                break;
        }
        Pump(500);
    }
    window.Runner.Post(m => m.AutoType("10 poke &9000,77\rsave\"test\"\r"));
    WaitTyping();
    window.Runner.Post(m => m.AutoType(" "));
    for (int i = 0; i < 80; i++)
    {
        Pump(500);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsTapeMotorOn);
        while (!q.IsCompleted)
            Pump(5);
        if (i > 4 && !q.Result)
            break;
    }
    Pump(1500);
    window.CaptureRenderedFrame()?.Save(newTape + ".png");
    Console.WriteLine($"Fichier pendant l'enregistrement : {new System.IO.FileInfo(newTape).Length} octets");
    MethodInfo stop = typeof(CapriceForever.Desktop.Views.MainWindow).GetMethod("OnTapeStop", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    stop.Invoke(window, new object[] { null, null });
    Pump(1000);
    // a second program after the first one (Enregistrer à la suite)
    Task<bool> ra = window.RecordOnTape(append: true);
    while (!ra.IsCompleted)
        Pump(10);
    window.Runner.Post(m => m.AutoType("new\r10 poke &9001,88\rsave\"two\"\r"));
    WaitTyping();
    window.Runner.Post(m => m.AutoType(" "));
    for (int i = 0; i < 80; i++)
    {
        Pump(500);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsTapeMotorOn);
        while (!q.IsCompleted)
            Pump(5);
        if (i > 4 && !q.Result)
            break;
    }
    Pump(1000);
    stop.Invoke(window, new object[] { null, null });
    Pump(1000);
    Console.WriteLine($"Après « à la suite » : {new System.IO.FileInfo(newTape).Length} octets");
    window.Runner.Post(m =>
    {
        m.Reset();
    });
    Pump(2500);
    window.Runner.Post(m => m.AutoType("load\"\"\r"));
    WaitTyping();
    MethodInfo play = typeof(CapriceForever.Desktop.Views.MainWindow).GetMethod("OnTapePlay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    play.Invoke(window, new object[] { null, null });
    Pump(300);
    window.Runner.Post(m => m.AutoType(" "));
    for (int i = 0; i < 80; i++)
    {
        Pump(500);
        Task<bool> q = window.Runner.InvokeAsync(m => m.IsTapeMotorOn);
        while (!q.IsCompleted)
            Pump(5);
        if (i > 4 && !q.Result)
            break;
    }
    window.Runner.Post(m => m.AutoType("run\r"));
    Pump(1500);
    Task<byte> r = window.Runner.InvokeAsync(m => m.PeekZ80(0x9000));
    while (!r.IsCompleted)
        Pump(5);
    Console.WriteLine($"Après LOAD et RUN : &9000 = {r.Result} (attendu 77)");
    // then the second one, after the first on the tape
    window.Runner.Post(m => m.AutoType("run\"two\"\r"));
    WaitTyping();
    window.Runner.Post(m => m.AutoType(" "));
    for (int i = 0; i < 120; i++)
    {
        Pump(500);
        Task<byte> q = window.Runner.InvokeAsync(m => m.PeekZ80(0x9001));
        while (!q.IsCompleted)
            Pump(5);
        if (q.Result != 0)
            break;
    }
    Task<byte> r2 = window.Runner.InvokeAsync(m => m.PeekZ80(0x9001));
    while (!r2.IsCompleted)
        Pump(5);
    Console.WriteLine($"RUN\"TWO\" : &9001 = {r2.Result} (attendu 88)");
}

if (Environment.GetEnvironmentVariable("SCRIPTS") is string scriptShot)
{
    ScriptsWindow sw = window.OpenScripts();
    Pump(500);
    sw.ScriptText = string.Join("\n", new[]
    {
        "; script de test",
        "reset",
        "wait=2500",
        "autotypeandwait=10 poke &9000,42:poke &9001,0\\nrun\\n",
        "wait=600",
        "equal=&9000,42,&FF:ok",
        "poke=&9001,1",
        "end",
        ":ok",
        "poke=&9001,2",
        "screenshot=/tmp/scr_test.png",
        "screendiff=/tmp/scr_test.png:different",
        "poke=&9002,3",
        "keydown=47",
        "wait=100",
        "keyup=all",
        "end",
        ":different",
        "poke=&9002,4",
        "commandeinconnue=1",
    });
    sw.RunOrStop();
    Pump(800);
    sw.CaptureRenderedFrame()?.Save(scriptShot + "_run.png");
    for (int i = 0; i < 100 && window.RunningScript != null; i++)
        Pump(200);
    Pump(300);
    Task<string> q = window.Runner.InvokeAsync(m => $"&9000={m.PeekZ80(0x9000)} &9001={m.PeekZ80(0x9001)} &9002={m.PeekZ80(0x9002)}");
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine("Mémoire : " + q.Result + " (attendu 42, 2, 3)");
    Console.WriteLine("État : " + sw.StatusText.Replace("\n", " | "));
    Console.WriteLine("Capture : " + (System.IO.File.Exists("/tmp/scr_test.png") ? new System.IO.FileInfo("/tmp/scr_test.png").Length + " octets" : "absente"));
    sw.CaptureRenderedFrame()?.Save(scriptShot + "_fin.png");
    sw.OpenInstructions();
    Pump(500);
    sw.InstructionsWindow?.CaptureRenderedFrame()?.Save(scriptShot + "_aide.png");
}

if (Environment.GetEnvironmentVariable("SCRIPTS2") == "1")
{
    ScriptsWindow sw = window.OpenScripts();
    Pump(500);
    sw.ScriptText = string.Join("\n", new[]
    {
        "creatediskdata=/tmp/vide.dsk",
        "swapdrives",
        "drivea=/mnt/user-data/uploads/db55e147-gunfright.dsk",
        "copyfile=GUNFRIGH",
        "tape=/mnt/user-data/uploads/3d5945ac-1942_UK_1986_Original_TAPE.cdt",
        "tapecounter=10",
        "tape2wav=/tmp/script_tape.wav",
        "flipsides",
        "drivea_wp=1",
    });
    sw.RunOrStop();
    for (int i = 0; i < 100 && window.RunningScript != null; i++)
        Pump(200);
    Pump(500);
    Task<string> q = window.Runner.InvokeAsync(m => $"B: {string.Join(",", m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.B).Files.Select(f => f.FullName))} ; cassette à {m.TapePositionMs / 1000} s ; A retournée {m.IsDiskFlipped(CapriceForever.Core.Host.DiskDrive.A)}, protégée {m.IsDiskWriteProtected(CapriceForever.Core.Host.DiskDrive.A)}");
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine("Script 2 : " + q.Result + $" ; WAV {(System.IO.File.Exists("/tmp/script_tape.wav") ? new System.IO.FileInfo("/tmp/script_tape.wav").Length : 0)} octets ; état : {sw.StatusText}");
}

if (Environment.GetEnvironmentVariable("SCRIPTS3") == "1")
{
    ScriptsWindow sw = window.OpenScripts();
    Pump(500);
    foreach (string scriptText in new[]
    {
        "poke=&9000,0\ngoto saut\npoke=&9000,1\n:saut\npoke=&9001,5\nGOTO=fin ; commentaire\npoke=&9001,6\n:fin",
        "goto nulle_part",
    })
    {
        sw.ScriptText = scriptText;
        sw.RunOrStop();
        for (int i = 0; i < 50 && window.RunningScript != null; i++)
            Pump(100);
        Pump(300);
        Task<string> q = window.Runner.InvokeAsync(m => $"&9000={m.PeekZ80(0x9000)} &9001={m.PeekZ80(0x9001)}");
        while (!q.IsCompleted)
            Pump(5);
        Console.WriteLine($"goto : {q.Result} ; état : {sw.StatusText}");
    }
}

if (Environment.GetEnvironmentVariable("SCRIPTS4") == "1")
{
    Task<int> ins = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes("/mnt/user-data/uploads/db55e147-gunfright.dsk"), "g.dsk");
        return 0;
    });
    while (!ins.IsCompleted)
        Pump(5);
    ScriptsWindow sw = window.OpenScripts();
    Pump(500);
    sw.ScriptText = string.Join("\n", new[]
    {
        "poke=&9000,0",
        "winkeydown=0x41",
        "wait=100",
        "pressedkeyscount=1,mauvais",
        "winkeyup=0x41",
        "wait=100",
        "pressedkeyscount=0,mauvais",
        "sectorflagsa=0,0,&C1,2:&20,&20",
        "mouse=lightpen",
        "mousepos=384,136",
        "audiovolume=150",
        "resumescriptatreset",
        "poke=&9000,1",
        ":boucle",
        "wait=200",
        "goto boucle",
        ":mauvais",
        "poke=&9000,99",
    });
    sw.RunOrStop();
    Pump(1500);
    Task<byte> before = window.Runner.InvokeAsync(m => m.PeekZ80(0x9000));
    while (!before.IsCompleted)
        Pump(5);
    Console.WriteLine($"Avant le reset : &9000={before.Result} (1 = touches correctes, 99 = mauvais)");
    MethodInfo reset = typeof(CapriceForever.Desktop.Views.MainWindow).GetMethod("OnReset", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    reset.Invoke(window, new object[] { null, null });
    Pump(500);
    bool alive = window.RunningScript != null;
    Task<string> q = window.Runner.InvokeAsync(m => $"&9000={m.PeekZ80(0x9000)} ; secteur C1 ST1={m.GetDiskInfo(CapriceForever.Core.Host.DiskDrive.A).TrackList[0].Sectors[0].St1:X2} ; souris {m.MouseDevice}");
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine($"Script 4 : {q.Result} ; toujours en cours après le reset : {alive} ; état : {sw.StatusText}");
    window.StopScript();
    // loadprofile
    sw.ScriptText = "loadprofile=" + CapriceForever.Core.Host.MachineProfile.BuiltIn.First(x => x.Name.StartsWith("CPC 464")).Name;
    sw.RunOrStop();
    Pump(2500);
    TextBlock model = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.TextBlock>().First(x => x.Name == "StatusModel");
    Console.WriteLine("Après loadprofile : " + model.Text);
}

if (Environment.GetEnvironmentVariable("SCRIPTS5") == "1")
{
    ScriptsWindow sw = window.OpenScripts();
    Pump(500);
    sw.ScriptText = string.Join("\n", new[]
    {
        "loadprofile=CPC 6128 UK",
        "wait=2500",
        "drivea=/tmp/g_copy.dsk",
        "autotypeandwait=10 rem test\\nsave\"essai\"\\n",
        "wait=6000",
        "savedrivea=/tmp/g_autre.dsk",
        "savedrivea",
        "drivea=/tmp/g_copy.dsk",
    });
    sw.RunOrStop();
    for (int i = 0; i < 100 && window.RunningScript != null; i++)
        Pump(200);
    Pump(500);
    Task<string> q = window.Runner.InvokeAsync(m =>
    {
        string a = string.Join(",", m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A).Files.Select(f => f.FullName));
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.B, System.IO.File.ReadAllBytes("/tmp/g_autre.dsk"), "g_autre.dsk");
        return a + " ; g_autre.dsk = " + string.Join(",", m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.B).Files.Select(f => f.FullName));
    });
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine($"Script 5 : A relue = {q.Result} ; g_autre.dsk {(System.IO.File.Exists("/tmp/g_autre.dsk") ? "écrite" : "absente")} ; état : {sw.StatusText}");
}

if (Environment.GetEnvironmentVariable("KEYMAP") is string keymapShot)
{
    if (Environment.GetEnvironmentVariable("KEYMAP_LAYOUT") is string kl)
        CapriceForever.Desktop.Input.KeyboardMapper.Layout = int.Parse(kl);
    KeyboardMappingWindow w = window.OpenKeyboardMapping();
    Pump(600);
    if (Environment.GetEnvironmentVariable("KEYMAP_LAYOUT") != null)
    {
        w.CaptureRenderedFrame()?.Save(keymapShot.Replace(".png", "_layout.png"));
        w.Close();
        Pump(200);
    }
    else
    {
        w.SelectForTest("ESC");
        w.PressForTest(PhysicalKey.F1, null);
        w.AssignForTest();
        Console.WriteLine(w.StatusForTest);
        w.SelectForTest("F1");               // joystick fire 1
        w.PressForTest(PhysicalKey.Space, " ");
        Console.WriteLine("avant : " + w.StatusForTest);
        w.AssignForTest();
        Console.WriteLine("après : " + w.StatusForTest);
        w.PressForTest(PhysicalKey.F5, null);
        Console.WriteLine("F5 : " + w.StatusForTest);
        Pump(300);
        w.CaptureRenderedFrame()?.Save(keymapShot);
        w.SaveForTest();
        Console.WriteLine("F1 -> " + (CapriceForever.Desktop.Input.KeyboardMapper.TryGetCpcKey(PhysicalKey.F1, out byte c1) ? $"&{c1:X2}" : "rien")
            + ", Espace -> " + (CapriceForever.Desktop.Input.KeyboardMapper.TryGetCpcKey(PhysicalKey.Space, out byte c2) ? $"&{c2:X2}" : "rien"));
        Console.WriteLine("Fichier : " + CapriceForever.Desktop.Input.KeyboardMapper.FileLocation + "\n" + System.IO.File.ReadAllText(CapriceForever.Desktop.Input.KeyboardMapper.FileLocation).Length + " octets");
        // the CPC gets ESC when F1 is pressed
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Pump(200);
        Task<bool> q = window.Runner.InvokeAsync(m => m.AnyKeyPressed);
        while (!q.IsCompleted)
            Pump(5);
        Console.WriteLine("F1 enfoncée : une touche du CPC appuyée = " + q.Result);
        window.KeyRelease(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        w.Close();
    }
}

if (Environment.GetEnvironmentVariable("MENUSCROLL") is string menuShot)
{
    Console.WriteLine("820 px : " + window.VisibleMenusForTest);
    window.Width = 430;
    Pump(600);
    Console.WriteLine("430 px : " + window.VisibleMenusForTest);
    window.CaptureRenderedFrame()?.Save(menuShot.Replace(".png", "_1.png"));
    for (int i = 0; i < 3; i++)
    {
        window.ScrollMenu(+1);
        Pump(200);
        Console.WriteLine("  > : " + window.VisibleMenusForTest);
    }
    window.CaptureRenderedFrame()?.Save(menuShot.Replace(".png", "_2.png"));
    for (int i = 0; i < 10; i++)
    {
        window.ScrollMenu(+1);
        Pump(100);
    }
    Console.WriteLine("  fin : " + window.VisibleMenusForTest);
    window.ScrollMenu(-1);
    Pump(200);
    Console.WriteLine("  < : " + window.VisibleMenusForTest);
    window.Width = 1100;
    Pump(600);
    Console.WriteLine("1100 px : " + window.VisibleMenusForTest);
    window.CaptureRenderedFrame()?.Save(menuShot.Replace(".png", "_1100.png"));
    window.Width = 640;
    Pump(600);
    Console.WriteLine("640 px : " + window.VisibleMenusForTest);
    window.CaptureRenderedFrame()?.Save(menuShot.Replace(".png", "_640.png"));
    window.MinWidth = 200;
    window.Width = 260;
    Pump(600);
    Console.WriteLine("260 px : " + window.VisibleMenusForTest);
    window.CaptureRenderedFrame()?.Save(menuShot.Replace(".png", "_260.png"));
    window.ScrollMenu(+1);
    Pump(200);
    Console.WriteLine("  > : " + window.VisibleMenusForTest);
}

if (Environment.GetEnvironmentVariable("POKE") is string pokeShot)
{
    PokeWindow w = window.OpenPoke();
    Pump(500);
    foreach ((string a, string v) in new[] { ("&A000", "9"), ("40961", "&FF"), ("A002h", "300"), ("zz", "1") })
    {
        w.SetFields(a, v);
        Task<string> t = w.Write();
        while (!t.IsCompleted)
            Pump(10);
        Console.WriteLine($"{a} <- {v} : {t.Result}");
    }
    Task<string> r = window.Runner.InvokeAsync(m => $"&A000={m.PeekZ80(0xA000):X2} &A001={m.PeekZ80(0xA001):X2}");
    while (!r.IsCompleted)
        Pump(5);
    Console.WriteLine("Mémoire : " + r.Result);
    w.SetFields("&A000", "9");
    Pump(300);
    w.CaptureRenderedFrame()?.Save(pokeShot);
}

// Outils > Disquette, Ordre physique (DISKORDER: the disk; DISKORDER_SHOT: the captures): the sectors of track 0 by
// ID, then in the order of the track, the sector chosen (the 2nd on the track) kept
if (Environment.GetEnvironmentVariable("DISKORDER") is string orderDsk)
{
    Task<int> ins = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(orderDsk), System.IO.Path.GetFileName(orderDsk));
        return 0;
    });
    while (!ins.IsCompleted)
        Pump(5);
    DiskWindow dw = window.OpenDiskViewer();
    Pump(600);
    dw.SelectSector(0, 0, 1);
    Pump(600);
    string orderShot = Environment.GetEnvironmentVariable("DISKORDER_SHOT") ?? "/tmp/diskorder";
    Console.WriteLine($"Par ID : choisi ligne {dw.SectorLineForTest} = {dw.SectorLinesForTest[dw.SectorLineForTest]}");
    Console.WriteLine("  " + string.Join(" | ", dw.SectorLinesForTest));
    dw.CaptureRenderedFrame()?.Save(orderShot + "_id.png");
    dw.SetPhysicalOrderForTest(true);
    Pump(600);
    Console.WriteLine($"Ordre physique : choisi ligne {dw.SectorLineForTest} = {dw.SectorLinesForTest[dw.SectorLineForTest]}");
    Console.WriteLine("  " + string.Join(" | ", dw.SectorLinesForTest));
    dw.CaptureRenderedFrame()?.Save(orderShot + "_physique.png");
    // DISKORDER_NAV: the buttons < and > of the tracks and the sectors
    if (Environment.GetEnvironmentVariable("DISKORDER_NAV") != null)
    {
        dw.SetPhysicalOrderForTest(false);
        dw.SelectSector(0, 0, 0);
        Pump(400);
        void Show(string what)
        {
            Pump(300);
            Console.WriteLine($"{what,-28} {dw.TrackLineForTest} / {dw.SectorLinesForTest[dw.SectorLineForTest]}");
        }
        Show("début");
        dw.MoveForTest(true, -1); Show("secteur < (au début)");
        dw.MoveForTest(true, 1); Show("secteur >");
        for (int i = 0; i < 7; i++)
            dw.MoveForTest(true, 1);
        Show("secteur > x7");
        dw.MoveForTest(true, 1); Show("secteur > (piste suivante)");
        dw.MoveForTest(true, -1); Show("secteur < (piste précédente)");
        dw.MoveForTest(false, 1); Show("piste >");
        dw.MoveForTest(false, -1); Show("piste <");
        dw.MoveForTest(false, -1); Show("piste < (au début)");
        dw.CaptureRenderedFrame()?.Save(orderShot + "_nav.png");
        dw.Width = 900;
        Pump(500);
        dw.CaptureRenderedFrame()?.Save(orderShot + "_nav900.png");
    }
}

if (Environment.GetEnvironmentVariable("DISKVIEW") is string diskShot)
{
    // Outils > Disquette: Gunfright in A:, track 0 sector &C1 (catalogue), text input on the first name
    Task<int> ins = window.Runner.InvokeAsync(m =>
    {
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("DISKVIEW_DSK")), "gunfright.dsk");
        return 0;
    });
    while (!ins.IsCompleted)
        Pump(5);
    DiskWindow dw = window.OpenDiskViewer();
    Pump(600);
    dw.SelectSector(0, 0, 0);
    Pump(600);
    SectorView sv = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dw).OfType<CapriceForever.Desktop.Views.SectorView>().First();
    double cw = sv.DesiredSize.Width / (6 + 48 + 2 + 17), lh = (sv.DesiredSize.Height - 2) / 32.0;
    Point p = sv.TranslatePoint(new Point((6 + 48 + 2 + 1 + 0.5) * cw, 0.5 * lh), dw).Value;
    dw.MouseDown(p, MouseButton.Left);
    dw.MouseUp(p, MouseButton.Left);
    dw.MouseDown(p, MouseButton.Left);
    dw.MouseUp(p, MouseButton.Left);
    Pump(100);
    dw.KeyTextInput("ZORRO");
    Pump(600);
    dw.CaptureRenderedFrame()?.Save(diskShot + "_edit.png");
    dw.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    Task<(string, bool)> rd = window.Runner.InvokeAsync(m => (System.Text.Encoding.ASCII.GetString(m.ReadDiskSector(CapriceForever.Core.Host.DiskDrive.A, 0, 0, 0), 1, 11), m.IsDiskModified(CapriceForever.Core.Host.DiskDrive.A)));
    while (!rd.IsCompleted)
        Pump(5);
    Console.WriteLine($"Secteur &C1 après saisie : {rd.Result.Item1}, modifiée : {rd.Result.Item2}");
    dw.SelectDrive(CapriceForever.Core.Host.DiskDrive.B);
    Pump(600);
    dw.CaptureRenderedFrame()?.Save(diskShot + "_b.png");
    dw.SelectDrive(CapriceForever.Core.Host.DiskDrive.A);
    dw.SelectSector(5, 0, 3);
    Pump(600);
    dw.CaptureRenderedFrame()?.Save(diskShot + "_t5.png");
    foreach ((string q, bool hex, bool back) in new[] { ("gunfrig", false, false), ("gunfrig", false, false), ("gunfrig", false, true), ("CD ?? BB", true, false), ("ZZZQQ", false, false), ("C3 0G", true, false) })
    {
        dw.SetSearch(q, hex);
        Task st = dw.Search(back);
        while (!st.IsCompleted)
            Pump(5);
        Pump(700);
        Console.WriteLine($"Recherche {(hex ? "hexa" : "texte")} « {q} »{(back ? " (précédent)" : "")} : {dw.SearchStatus}");
        if (q == "CD ?? BB")
            dw.CaptureRenderedFrame()?.Save(diskShot + "_search.png");
    }
    // selection: click + Shift+click in the hexadecimal column, Ctrl+click in another place; then in the text column
    dw.SelectSector(0, 0, 0);
    Pump(600);
    sv = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dw).OfType<CapriceForever.Desktop.Views.SectorView>().First();
    Point Hex(int o) => sv.TranslatePoint(new Point((6 + (o % 16) * 3 + (o % 16 >= 8 ? 1 : 0) + 0.5) * cw, (o / 16 + 0.5) * lh), dw).Value;
    Point Txt(int o) => sv.TranslatePoint(new Point((6 + 48 + 2 + (o % 16) + 0.5) * cw, (o / 16 + 0.5) * lh), dw).Value;
    dw.MouseDown(Hex(1), MouseButton.Left);
    dw.MouseUp(Hex(1), MouseButton.Left);
    dw.MouseDown(Hex(4), MouseButton.Left, RawInputModifiers.Shift);
    dw.MouseUp(Hex(4), MouseButton.Left, RawInputModifiers.Shift);
    dw.MouseDown(Hex(18), MouseButton.Left, RawInputModifiers.Control);
    dw.MouseUp(Hex(18), MouseButton.Left, RawInputModifiers.Control);
    Pump(300);
    dw.CaptureRenderedFrame()?.Save(diskShot + "_selhex.png");
    Console.WriteLine($"Sélection hexa : {sv.SelectionText().Replace(Environment.NewLine, " | ")}");
    // drag in the text column
    dw.MouseDown(Txt(1), MouseButton.Left);
    dw.MouseMove(Txt(5));
    dw.MouseMove(Txt(8));
    dw.MouseUp(Txt(8), MouseButton.Left);
    Pump(300);
    dw.CaptureRenderedFrame()?.Save(diskShot + "_seltext.png");
    Console.WriteLine($"Sélection texte : {sv.SelectionText().Replace(Environment.NewLine, " | ")}");
    // Ctrl+click on a selected byte takes it away; Shift+Right extends
    dw.MouseDown(Txt(4), MouseButton.Left, RawInputModifiers.Control);
    dw.MouseUp(Txt(4), MouseButton.Left, RawInputModifiers.Control);
    Console.WriteLine($"Sans l'octet 4 : {sv.SelectionText().Replace(Environment.NewLine, " | ")}");
    dw.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
    dw.KeyRelease(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
    Console.WriteLine($"Ctrl+A : {sv.SelectionText().Length} caractères");
    dw.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
    dw.KeyRelease(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
    Pump(200);
    Task<string> clip = dw.Clipboard != null ? Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(dw.Clipboard) : Task.FromResult<string>(null);
    while (!clip.IsCompleted)
        Pump(5);
    Console.WriteLine($"Presse-papier : {(clip.Result ?? "(vide)").Length} caractères, début « {(clip.Result ?? "").Split('\n')[0][..Math.Min(20, (clip.Result ?? "").Length)]} »");
    // paste: "41 42 43" in the hexadecimal column at &0001, replace then insert; "XY" in the text column, insert
    async Task<string> PasteAt(Point p, string clipText, int choice)
    {
        dw.MouseDown(p, MouseButton.Left);
        dw.MouseUp(p, MouseButton.Left);
        await dw.Clipboard.SetTextAsync(clipText);
        dw.PasteChoiceForTest = choice;
        dw.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, "v");
        dw.KeyRelease(Key.V, RawInputModifiers.Control, PhysicalKey.V, "v");
        return "";
    }
    string SectorStart()
    {
        Task<byte[]> r = window.Runner.InvokeAsync(m => m.ReadDiskSector(CapriceForever.Core.Host.DiskDrive.A, 0, 0, 0));
        while (!r.IsCompleted)
            Pump(5);
        return BitConverter.ToString(r.Result, 0, 14).Replace("-", " ") + " ... fin " + BitConverter.ToString(r.Result, 508, 4).Replace("-", " ");
    }
    if (dw.Clipboard != null)
    {
        Console.WriteLine($"Avant collage  : {SectorStart()}");
        foreach ((Point at, string clipText, int choice, string what) in new[] { (Hex(1), "41 42 43", 1, "remplacer (hexa)"), (Hex(1), "&61,0x62", 0, "insérer (hexa)"), (Txt(0), "XY", 0, "insérer (texte)") })
        {
            Task t = PasteAt(at, clipText, choice);
            for (int k = 0; k < 60 && !t.IsCompleted; k++)
                Pump(10);
            Pump(400);
            Console.WriteLine($"Coller {what} « {clipText} » : {SectorStart()} ; sélection : {sv.SelectionText().Replace(Environment.NewLine, " | ")}");
        }
        dw.CaptureRenderedFrame()?.Save(diskShot + "_paste.png");
        // Del: bytes 1 and 2, then 5 (Ctrl+click), deleted after the confirmation
        dw.MouseDown(Hex(1), MouseButton.Left);
        dw.MouseUp(Hex(1), MouseButton.Left);
        dw.MouseDown(Hex(2), MouseButton.Left, RawInputModifiers.Shift);
        dw.MouseUp(Hex(2), MouseButton.Left, RawInputModifiers.Shift);
        dw.MouseDown(Hex(5), MouseButton.Left, RawInputModifiers.Control);
        dw.MouseUp(Hex(5), MouseButton.Left, RawInputModifiers.Control);
        dw.DeleteConfirmForTest = 0;
        dw.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        dw.KeyRelease(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        Pump(600);
        Console.WriteLine($"Suppr (octets 1, 2 et 5) : {SectorStart()}");
    }
    // Désassembler / Lire le BASIC: the first sector of a BASIC file and of a binary file of the catalogue
    // (the disk again: the catalogue was changed by the tests above)
    Task<int> again = window.Runner.InvokeAsync(m =>
    {
        string other = Environment.GetEnvironmentVariable("DISKVIEW_DSK2") ?? Environment.GetEnvironmentVariable("DISKVIEW_DSK");
        m.InsertDisk(CapriceForever.Core.Host.DiskDrive.A, System.IO.File.ReadAllBytes(other), System.IO.Path.GetFileName(other));
        return 0;
    });
    while (!again.IsCompleted)
        Pump(5);
    Task<List<(string Name, byte Type, int Track, int Side, int Index)>> files = window.Runner.InvokeAsync(m =>
    {
        List<(string, byte, int, int, int)> found = [];
        CapriceForever.Core.Disk.AmsdosFileSystem fs = m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A, m.DetectAmsdosFormat(CapriceForever.Core.Host.DiskDrive.A));
        // a protected copy of a BASIC program (SAVE "PROT",P: header type 1, data encrypted as BASIC writes it)
        CapriceForever.Core.Disk.AmsdosFile basicFile = fs.Files.FirstOrDefault(f => f.Extension == "BAS" && fs.ReadHeader(f) is { } bh && bh.Type == 0 && bh.Length > 600);
        if (basicFile != null)
        {
            CapriceForever.Core.Disk.AmsdosHeader bh = fs.ReadHeader(basicFile);
            byte[] plain = fs.ReadFile(basicFile, false);
            byte[] file = [.. CapriceForever.Core.Disk.AmsdosHeader.Create("PROT", "BAS", 1, plain.Length, bh.Load, 0), .. CapriceForever.Core.Disk.TapeToDisk.ProtectForDisk(plain)];
            fs.Write(0, "PROT", "BAS", file);
            fs = m.OpenFileSystem(CapriceForever.Core.Host.DiskDrive.A, m.DetectAmsdosFormat(CapriceForever.Core.Host.DiskDrive.A));
        }
        CapriceForever.Core.Host.DiskInfo info = m.GetDiskInfo(CapriceForever.Core.Host.DiskDrive.A);
        foreach (CapriceForever.Core.Disk.AmsdosFile f in fs.Files)
        {
            CapriceForever.Core.Disk.AmsdosHeader h = fs.ReadHeader(f);
            if (h == null || f.Blocks.Count == 0)
                continue;
            int n = f.Blocks[0] * (fs.BlockSize / 512);
            int logical = fs.ReservedTracks + n / fs.SectorsPerTrack;
            int track = logical / fs.Sides, side = logical % fs.Sides;
            byte id = (byte)(fs.FirstSectorId + n % fs.SectorsPerTrack);
            CapriceForever.Core.Host.DiskTrackInfo t = info.TrackList.First(x => x.Track == track && x.Side == side);
            found.Add((f.FullName, h.Type, track, side, Array.FindIndex(t.Sectors, x => x.R == id)));
        }
        return found;
    });
    while (!files.IsCompleted)
        Pump(5);
    Console.WriteLine("Fichiers : " + string.Join(", ", files.Result.Select(f => $"{f.Name} type {f.Type} piste {f.Track} index {f.Index}")));
    foreach ((string name, byte type, int track, int side, int index) in files.Result.Where(f => f.Type == 0).Take(2).Concat(files.Result.Where(f => f.Type == 1).Take(1)).Concat(files.Result.Where(f => f.Type > 1).Take(1)))
    {
        dw.SelectSector(track, side, index);
        Pump(600);
        foreach (bool basic in new[] { false, true })
        {
            Task<ListingWindow> open = dw.OpenListingForTest(basic);
            while (!open.IsCompleted)
                Pump(5);
            ListingWindow lw = open.Result;
            Pump(1500);
            string[] listing = lw.TextForTest.Split('\n');
            Console.WriteLine($"--- {lw.Title} ({name}) : {lw.StatusForTest}");
            foreach (string l in listing.Take(basic ? 30 : 14))
                Console.WriteLine("    " + l);
            if (!basic)
            {
                lw.CaptureRenderedFrame()?.Save(diskShot + $"_asm_{name}.png");
                Task off = lw.SetAssistantForTest(false);
                while (!off.IsCompleted)
                    Pump(5);
                Console.WriteLine("  sans assistant : " + lw.TextForTest.Split('\n').Skip(5).FirstOrDefault(l => l.Length > 0));
                Task org = lw.SetOriginForTest("&4000");
                while (!org.IsCompleted)
                    Pump(5);
                Console.WriteLine("  origine &4000 : " + lw.StatusForTest);
            }
            else
            {
                lw.CaptureRenderedFrame()?.Save(diskShot + $"_basic_{name}.png");
                Task one = lw.SetWholeFileForTest(false);
                while (!one.IsCompleted)
                    Pump(5);
                string[] part = lw.TextForTest.TrimEnd('\n').Split('\n');
                Console.WriteLine($"  ce secteur seulement : {lw.StatusForTest} | {part[1]} | {part[^2]} | {part[^1]}");
            }
            lw.Close();
        }
    }
    // a sector without header in the middle of a file
    dw.SelectSector(5, 0, 3);
    Pump(600);
    Task<ListingWindow> mid = dw.OpenListingForTest(true);
    while (!mid.IsCompleted)
        Pump(5);
    Pump(800);
    Console.WriteLine("Secteur sans en-tête, BASIC : " + mid.Result.StatusForTest + " | " + string.Join(" / ", mid.Result.TextForTest.Split('\n').Skip(3).Take(3)));
    mid.Result.Close();
}

if (Environment.GetEnvironmentVariable("MOUSEDEV") is string mouseShot)
{
    // Shift+F9: lightpen, then the pointer in the middle of the CPC screen
    window.KeyPress(Key.F9, RawInputModifiers.Shift, PhysicalKey.F9, null);
    window.KeyRelease(Key.F9, RawInputModifiers.Shift, PhysicalKey.F9, null);
    Pump(300);
    CpcScreen screen = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<CapriceForever.Desktop.Views.CpcScreen>().First();
    Rect r = screen.ImageRect;
    Point center = screen.TranslatePoint(new Point(r.X + r.Width / 2, r.Y + r.Height / 2), window).Value;
    window.MouseMove(center, RawInputModifiers.None);
    Pump(300);
    Task<string> q = window.Runner.InvokeAsync(m => $"{m.MouseDevice}, décalage du crayon {m.LightpenOffset}");
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine("Après Maj+F9 et souris au centre : " + q.Result + ", curseur " + screen.Cursor);
    window.KeyPress(Key.F9, RawInputModifiers.Shift, PhysicalKey.F9, null);
    window.KeyRelease(Key.F9, RawInputModifiers.Shift, PhysicalKey.F9, null);
    Pump(300);
    q = window.Runner.InvokeAsync(m => $"{m.MouseDevice}");
    while (!q.IsCompleted)
        Pump(5);
    Console.WriteLine("Maj+F9 encore : " + q.Result);
    window.SetMouseDevice(CapriceForever.Core.Host.CpcMouseDevice.GunStick);
    Pump(600);
    window.CaptureRenderedFrame()?.Save(mouseShot);
}

if (Environment.GetEnvironmentVariable("ASICTEST") is string asicShot)
{
    // CPC+ set up by hand: sprite 0 (stripes) and sprite 5 (square), sprite colours, DMA channel 0 playing on voice A
    window.Runner.Post(m =>
    {
        for (int i = 0; i < 256; i++)
            m.WriteAsic((ushort)(0x4000 + i), (byte)((i % 15) + 1));
        for (int i = 0; i < 256; i++)
            m.WriteAsic((ushort)(0x4500 + i), (byte)((i / 16 is 0 or 15 || i % 16 is 0 or 15) ? 3 : 0));
        m.WriteAsic(0x6000, 100);
        m.WriteAsic(0x6002, 60);
        m.WriteAsic(0x6004, 0x0A);       // sprite 0: x2 / x2
        m.WriteAsic(0x6028, 200);
        m.WriteAsic(0x602A, 90);
        m.WriteAsic(0x602C, 0x0F);       // sprite 5: x4 / x4
        for (int c = 1; c < 16; c++)
        {
            m.WriteAsic((ushort)(0x6420 + c * 2), (byte)((c << 4) | (15 - c)));
            m.WriteAsic((ushort)(0x6421 + c * 2), (byte)(c / 2));
        }
        byte[] list = [0xC8, 0x00, 0x00, 0x01, 0x3E, 0x07, 0xFF, 0x2F, 0x0F, 0x08, 0x20, 0x10, 0x06, 0x08, 0x20, 0x10, 0x01, 0x40, 0x20, 0x40];
        for (int i = 0; i < list.Length; i++)
            m.PokeZ80((ushort)(0x9000 + i), list[i]);
        m.WriteAsic(0x6C00, 0x00);
        m.WriteAsic(0x6C01, 0x90);
        m.WriteAsic(0x6C02, 0);
        m.WriteAsic(0x6C0F, 1);
    });
    Pump(1500);
    HardwareWindow w = window.OpenHardware(CapriceForever.Core.Host.HardwareComponent.Asic);
    Pump(1500);
    Console.WriteLine("DMA : " + string.Join(" ", w.VuLevelsForTest.Select(v => v.ToString("F2"))));
    window.CaptureRenderedFrame()?.Save(asicShot.Replace(".png", "_ecran1.png"));
    w.SetSpriteHiddenForTest(5, true);
    Task t = w.SetAsicColourAsync(16, 15, 0, 15);
    while (!t.IsCompleted)
        Pump(20);           // border magenta
    w.SetMutedForTest(0, true);
    Pump(1500);
    Console.WriteLine("DMA coupé : " + string.Join(" ", w.VuLevelsForTest.Select(v => v.ToString("F2"))));
    Task<string> st = window.Runner.InvokeAsync(m => $"bord {m.GetAsicColour(16)}, sprite 5 caché {m.IsSpriteHidden(5)}, mag programme &{m.GetHardwareInfo(CapriceForever.Core.Host.HardwareComponent.Asic)[2].Rows[5].Value}");
    while (!st.IsCompleted)
        Pump(5);
    Console.WriteLine(st.Result);
    window.CaptureRenderedFrame()?.Save(asicShot.Replace(".png", "_ecran2.png"));
    string Hidden()
    {
        Task<string> h = window.Runner.InvokeAsync(m => string.Concat(Enumerable.Range(0, 16).Select(i => m.IsSpriteHidden(i) ? "C" : "v")));
        while (!h.IsCompleted)
            Pump(5);
        return h.Result;
    }
    w.ToggleSpriteForTest(0);
    Pump(200);
    Console.WriteLine("clic sprite 0 : " + Hidden());
    w.ToggleSpriteForTest(0);
    Pump(200);
    Console.WriteLine("clic sprite 0 : " + Hidden());
    w.SetAllSpritesHiddenForTest(true);
    Pump(200);
    Console.WriteLine("Cacher tous : " + Hidden());
    w.CaptureRenderedFrame()?.Save(asicShot.Replace(".png", "_tous.png"));
    w.SetAllSpritesHiddenForTest(false);
    Pump(200);
    Console.WriteLine("Afficher tous : " + Hidden());
    w.ShowRgbPickerForTest(17);
    Pump(600);
    w.CaptureRenderedFrame()?.Save(asicShot);
    w.Close();
    Pump(500);
    st = window.Runner.InvokeAsync(m => $"après fermeture : sprite 5 caché {m.IsSpriteHidden(5)}, DMA 0 coupé {m.IsDmaMuted(0)}");
    while (!st.IsCompleted)
        Pump(5);
    Console.WriteLine(st.Result);
}

if (Environment.GetEnvironmentVariable("PSGVU") is string vuShot)
{
    // channel A: loud tone, channel B: quiet tone, channel C: silent
    Pump(2000);
    window.Runner.Post(m => m.AutoType("sound 1,200,5000,15:sound 2,300,5000,5\r"));
    Pump(9000);
    window.CaptureRenderedFrame()?.Save(vuShot.Replace(".png", "_ecran.png"));
    HardwareWindow w = window.OpenHardware(CapriceForever.Core.Host.HardwareComponent.Psg);
    Pump(1500);
    Console.WriteLine("Vu-mètres : " + string.Join(" ", w.VuLevelsForTest.Select(v => v.ToString("F2"))));
    w.SetMutedForTest(0, true);
    Pump(1000);
    Console.WriteLine("A coupée : " + string.Join(" ", w.VuLevelsForTest.Select(v => v.ToString("F2"))));
    Task<bool> lv = window.Runner.InvokeAsync(m => m.IsPsgChannelMuted(0));
    while (!lv.IsCompleted)
        Pump(5);
    Console.WriteLine("Machine : A coupée = " + lv.Result);
    w.CaptureRenderedFrame()?.Save(vuShot);
    w.Close();
    Pump(300);
    lv = window.Runner.InvokeAsync(m => m.IsPsgChannelMuted(0));
    while (!lv.IsCompleted)
        Pump(5);
    Console.WriteLine("Après fermeture : A coupée = " + lv.Result);
}

// Colours changed during the frame (PALLINES: the captures; PALLINES_DSK: a disk whose program changes its inks
// by raster): the Gate Array window shows a palette per part of the screen, the graphics explorer chooses one
if (Environment.GetEnvironmentVariable("PALLINES") is string palShot)
{
    Task t = window.OpenAndRun(Environment.GetEnvironmentVariable("PALLINES_DSK"));
    while (!t.IsCompleted)
        Pump(10);
    if (Environment.GetEnvironmentVariable("PALLINES_RUN") is string run)
    {
        Pump(4000);
        window.Runner.Post(m => m.AutoType(run + "\r"));
    }
    Pump(15000);
    HardwareWindow w = window.OpenHardware(CapriceForever.Core.Host.HardwareComponent.GateArray);
    Pump(1500);
    Task<string> r = window.Runner.InvokeAsync(m => string.Join(" | ", m.PaletteSpans().Select(s => $"{s.FirstLine}-{s.LastLine}: {string.Join(" ", s.Hw.Select(h => h.ToString("X2")))}")));
    while (!r.IsCompleted)
        Pump(5);
    Console.WriteLine("Parties : " + r.Result);
    Task<string> titles = window.Runner.InvokeAsync(m => string.Join(" / ", m.GetHardwareInfo(CapriceForever.Core.Host.HardwareComponent.GateArray).Select(s => s.Title)));
    while (!titles.IsCompleted)
        Pump(5);
    Console.WriteLine("Sections : " + titles.Result);
    // the target of the Gate Array window: a point in the scene, then one in the bottom of the screen
    foreach (double y in new[] { 0.4, 0.95 })
    {
        w.ClickPickScreenForTest();
        Pump(100);
        window.PickScreenForTest(0.5, y);
        Pump(600);
        Task<string> marked = window.Runner.InvokeAsync(m => string.Join(" | ", m.GetHardwareInfo(CapriceForever.Core.Host.HardwareComponent.GateArray)
            .Where(s => s.Title.Contains(CapriceForever.Core.Localization.Lang.T("Hardware.ColoursPicked")) || s.Title == CapriceForever.Core.Localization.Lang.T("Hardware.PickedPoint"))
            .Select(s => s.Title + (s.Rows.Count == 2 ? ": " + string.Join(", ", s.Rows.Select(x => x.Value + " " + x.Detail)) : ""))));
        while (!marked.IsCompleted)
            Pump(5);
        Console.WriteLine($"Visé {y} : {marked.Result}");
    }
    w.CaptureRenderedFrame()?.Save(palShot);
    window.CaptureRenderedFrame()?.Save(palShot.Replace(".png", "_ecran.png"));
    GraphicsExplorerWindow ge = window.OpenGraphicsExplorer();
    Pump(1500);
    ComboBox lines = ge.GetVisualDescendants().OfType<ComboBox>().First(c => c.Items.Count > 0 && c.Items[0] as string == CapriceForever.Core.Localization.Lang.T("GraphicsExplorer.PaletteLinesNow"));
    Console.WriteLine("Choix : " + string.Join(" / ", lines.Items.Cast<string>()));
    lines.SelectedIndex = 1;
    Pump(800);
    // its target: a point of the bottom of the screen takes the colours there
    ge.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == CapriceForever.Core.Localization.Lang.T("GraphicsExplorer.PickScreen")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    Pump(100);
    window.PickScreenForTest(0.5, 0.95);
    Pump(800);
    Console.WriteLine("Explorateur après la cible : " + lines.SelectedItem + " ; " + string.Join(" ", ge.GetVisualDescendants().OfType<TextBlock>().Select(x => x.Text).Where(x => x != null && x.Contains('&'))));
    ge.CaptureRenderedFrame()?.Save(palShot.Replace(".png", "_explorateur_bas.png"));
    lines.SelectedIndex = 1;
    Pump(800);
    ge.CaptureRenderedFrame()?.Save(palShot.Replace(".png", "_explorateur.png"));
    ge.Close();
    w.Close();
    Pump(300);
}

if (Environment.GetEnvironmentVariable("INKS") is string inkShot)
{
    HardwareWindow w = window.OpenHardware(CapriceForever.Core.Host.HardwareComponent.GateArray);
    Pump(1000);
    string V()
    {
        Task<string> r = window.Runner.InvokeAsync(m => m.GetHardwareInfo(CapriceForever.Core.Host.HardwareComponent.GateArray)[3].Rows[0].Value);
        while (!r.IsCompleted)
            Pump(5);
        return r.Result;
    }
    {
        Task<string> r = window.Runner.InvokeAsync(m =>
        {
            byte[] inks = m.GetHardwareInfo(CapriceForever.Core.Host.HardwareComponent.GateArray)[3].Rows.Select(x => Convert.ToByte(x.Value[1..], 16)).ToArray();
            List<string> found = [];
            for (int a = 0x8000; a < 0xFFF0; a++)
            {
                bool ok = true, ok40 = true;
                for (int i = 0; i < 14; i++)
                {
                    byte v = m.PeekZ80((ushort)(a + i));
                    ok &= v == inks[i];
                    ok40 &= v == (inks[i] | 0x40);
                }
                if (ok || ok40)
                    found.Add($"&{a:X4}{(ok40 ? "+40" : "")}");
            }
            return string.Join(" ", inks.Select(x => x.ToString("X2"))) + " -> " + string.Join(", ", found);
        });
        while (!r.IsCompleted)
            Pump(5);
        Console.WriteLine("Tables : " + r.Result);
    }
    Task t = w.SetInkAsync(0, 28);
    while (!t.IsCompleted)
        Pump(20);      // paper: red (INK 3)
    {
        Task<string> r = window.Runner.InvokeAsync(m =>
        {
            m.SetInk(0, 28);
            return m.GetHardwareInfo(CapriceForever.Core.Host.HardwareComponent.GateArray)[3].Rows[0].Value;
        });
        while (!r.IsCompleted)
            Pump(5);
        Console.WriteLine("même appel : " + r.Result);
    }
    Console.WriteLine("juste après : " + V());
    Pump(50);
    Console.WriteLine("50 ms : " + V());
    Pump(500);
    Console.WriteLine("550 ms : " + V());
    t = w.SetInkAsync(0, 28);
    while (!t.IsCompleted)
        Pump(20);
    t = w.SetInkAsync(16, 18);
    while (!t.IsCompleted)
        Pump(20);         // border: bright green (INK 18)
    Pump(500);
    w.ShowInkPickerForTest(1);
    Pump(500);
    w.CaptureRenderedFrame()?.Save(inkShot);
    window.CaptureRenderedFrame()?.Save(inkShot.Replace(".png", "_ecran.png"));
}

if (Environment.GetEnvironmentVariable("HW") is string hwShot)
{
    foreach (HardwareComponent c in Enum.GetValues<CapriceForever.Core.Host.HardwareComponent>())
    {
        HardwareWindow w = window.OpenHardware(c);
        Pump(1200);
        w.CaptureRenderedFrame()?.Save($"{hwShot}_{c}.png");
        w.Close();
        Pump(100);
    }
}

if (Environment.GetEnvironmentVariable("DASMNAV") is string navShot)
{
    DebuggerWindow dbg = window.OpenDebugger();
    Pump(800);
    void K(Key k)
    {
        Task t = dbg.RunCommand(k);
        while (!t.IsCompleted)
            Pump(20);
        Pump(300);
    }
    void D(Key k)
    {
        Task t = dbg.DasmKeyForTest(k);
        while (!t.IsCompleted)
            Pump(20);
        Pump(100);
    }
    void S(string what)
    {
        (int Selected, ushort FirstAddress, ushort SelectedAddress) st = dbg.DasmStateForTest;
        Console.WriteLine($"{what,-22} sel={st.Selected,2} haut=&{st.FirstAddress:X4} ligne=&{st.SelectedAddress:X4}  focus : {dbg.FocusedForTest}");
    }
    K(Key.F5);
    dbg.Activate();
    ListBox lbx = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().First();
    (lbx.ContainerFromIndex(lbx.SelectedIndex) as Avalonia.Controls.Control)?.Focus();
    Pump(100);
    S("pause");
    for (int i = 0; i < 40; i++)
        D(Key.Down);
    S("40 x bas");
    for (int i = 0; i < 60; i++)
        D(Key.Up);
    S("60 x haut");
    D(Key.PageDown);
    S("PageDown");
    D(Key.PageDown);
    S("PageDown");
    D(Key.PageUp);
    S("PageUp");
    for (int i = 0; i < 2; i++)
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
    DebuggerWindow dbg = window.OpenDebugger();
    dbg.Width = double.Parse(Environment.GetEnvironmentVariable("DBG_WIDTH") ?? "1180");
    Pump(800);
    void K(Key k)
    {
        Task t = dbg.RunCommand(k);
        while (!t.IsCompleted)
            Pump(20);
        Pump(300);
    }
    K(Key.F5);
    string A(ushort at, string src)
    {
        Task<string> t = dbg.AssembleForTest(at, src);
        while (!t.IsCompleted)
            Pump(20);
        Pump(200);
        return t.Result;
    }
    Console.WriteLine(A(0x4000, "ld a,&12"));
    Console.WriteLine(A(0x4002, "ld (ix+5),#ff"));
    Console.WriteLine(A(0x4006, "jr $-6"));
    Console.WriteLine(A(0x4008, "call &bb5a"));
    Console.WriteLine(A(0x400B, "mov a,b"));
    Console.WriteLine(A(0x400B, "jr &4200"));
    Console.WriteLine(A(0x400B, "db \"CPC\",0"));
    Task<byte[]> bytes = window.Runner.InvokeAsync(m => Enumerable.Range(0, 16).Select(i => m.PeekZ80((ushort)(0x4000 + i))).ToArray());
    while (!bytes.IsCompleted)
        Pump(20);
    Console.WriteLine("Mémoire &4000 : " + string.Join(" ", bytes.Result.Select(b => b.ToString("X2"))));
    // leave the input open on the next line for the screenshot
    Task<string> t2 = dbg.AssembleForTest(0x4000, "nop");
    while (!t2.IsCompleted)
        Pump(20);
    if (t2.IsFaulted)
        Console.WriteLine(t2.Exception);
    Console.WriteLine("nop : " + t2.Result);
    Task<byte> b2 = window.Runner.InvokeAsync(m => m.PeekZ80(0x4000));
    while (!b2.IsCompleted)
        Pump(20);
    Console.WriteLine($"&4000 = {b2.Result:X2}");
    ListBox lb = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dbg).OfType<Avalonia.Controls.ListBox>().First();
    Console.WriteLine("Liste : " + string.Join(" | ", ((System.Collections.Generic.IEnumerable<string>)lb.ItemsSource).Take(3)) + " sel=" + lb.SelectedIndex);
    Pump(500);
    Console.WriteLine("Liste : " + string.Join(" | ", ((System.Collections.Generic.IEnumerable<string>)lb.ItemsSource).Take(3)) + " sel=" + lb.SelectedIndex);
    Pump(400);
    dbg.CaptureRenderedFrame()?.Save(asmShot);
}

if (Environment.GetEnvironmentVariable("MF2") == "1")
{
    window.KeyPress(Key.F10, RawInputModifiers.None, PhysicalKey.F10, null);
    window.KeyRelease(Key.F10, RawInputModifiers.None, PhysicalKey.F10, null);
    Pump(3000);
}

if (Environment.GetEnvironmentVariable("QUICK") == "1")
{
    // F3 = quick save, F5 = reset, Shift+F3 = quick load
    window.KeyPress(Key.F3, RawInputModifiers.None, PhysicalKey.F3, null);
    window.KeyRelease(Key.F3, RawInputModifiers.None, PhysicalKey.F3, null);
    Pump(1500);
    window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
    window.KeyRelease(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
    Pump(3000);
    window.CaptureRenderedFrame()?.Save("after_reset.png");
    window.KeyPress(Key.F3, RawInputModifiers.Shift, PhysicalKey.F3, null);
    window.KeyRelease(Key.F3, RawInputModifiers.Shift, PhysicalKey.F3, null);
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
        if (key == PhysicalKey.None)
            continue;
        if (shift)
            window.KeyPress(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null);
        window.KeyPress(Key.None, RawInputModifiers.None, key, null);
        Pump(keyMs);
        window.KeyRelease(Key.None, RawInputModifiers.None, key, null);
        if (shift)
            window.KeyRelease(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null);
        Pump(keyMs);
    }
    Pump(int.Parse(Environment.GetEnvironmentVariable("AFTER_MS") ?? "1500"));
}

if (Environment.GetEnvironmentVariable("JOYTEST") == "1")
{
    window.KeyPress(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
    Pump(100);
    window.KeyRelease(Key.F8, RawInputModifiers.None, PhysicalKey.F8, null);
    Pump(100);
    window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
    window.KeyPress(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
    Pump(1500);
}

WriteableBitmap frame = window.CaptureRenderedFrame();
frame?.Save(output);
Console.WriteLine($"Capture : {output}  ({window.Runner.Speed * 100:F0} % de la vitesse réelle, son {(window.Runner.AudioAvailable ? "disponible" : "indisponible")})");
window.Close();
