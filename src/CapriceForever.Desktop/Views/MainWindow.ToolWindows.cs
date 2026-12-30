// The tool windows open when the emulator is closed (debugger, chips, Disquette, Fichiers, Mixage...) are written in
// the settings, and opened again at the next start, at their place, once the machine runs. The command line
// /HideAll (as in the original) starts without them; the list is kept for the next start.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    bool _hideAll;              // /HideAll on the command line
    bool _toolWindowsRestored;

    /// <summary>The windows that come back at the start (key of WindowPlacement -> opening).</summary>
    Dictionary<string, Action> ToolWindowOpeners() => new()
    {
        ["Debogueur"] = () => OpenDebugger(),
        ["DebogueurBasic"] = () => OpenBasicDebugger(),
        ["Memoire"] = () => OpenMemory(),
        ["Modifications"] = () => OpenModifications(),
        ["Disquette"] = () => OpenDiskViewer(),
        ["Fichiers"] = () => OpenFiles(),
        ["ExplorateurGraphique"] = () => OpenGraphicsExplorer(),
        ["ExplorateurCartouche"] = () =>
        {
            if (_profile?.IsPlus == true)
                OpenCartridgeExplorer();
        },
        ["EntreesSorties"] = () => OpenIoEditor(),
        ["Albireo"] = () => OpenAlbireoWindow(),
        ["Imprimante"] = () => OpenPrinterWindow(),
        ["Mixage"] = () => OpenMixer(),
        ["Poke"] = () => OpenPoke(),
        ["ActionReplay"] = () => OpenActionReplay(),
        ["Scripts"] = () => OpenScripts(),
        ["ContenuCassette"] = () => OpenCdtViewer(),
        ["Clavier"] = () => OpenKeyboardMapping(),
    };

    static bool IsRestorable(string key, Dictionary<string, Action> openers) =>
        openers.ContainsKey(key) || (key.StartsWith("Composant.") && Enum.TryParse<HardwareComponent>(key["Composant.".Length..], out _));

    /// <summary>At the closing of the emulator (before the tool windows are closed): the list of those open.</summary>
    void RememberToolWindows()
    {
        // started with /HideAll: the windows of the last session were not opened, their list stays for the next start
        if (_hideAll)
            return;
        Dictionary<string, Action> openers = ToolWindowOpeners();
        _settings.OpenWindows = WindowPlacement.OpenKeys.Where(k => IsRestorable(k, openers)).ToList();
    }

    /// <summary>First start of the machine: the windows of the last session opened again (unless /HideAll).</summary>
    void RestoreToolWindows()
    {
        if (_toolWindowsRestored)
            return;
        _toolWindowsRestored = true;
        if (_hideAll || _settings.OpenWindows == null || _settings.OpenWindows.Count == 0)
            return;
        Dictionary<string, Action> openers = ToolWindowOpeners();
#if MOBILE
        _quietTabs = true;            // Android: the CPC stays in full screen at the start (the tabs come with Back)
#endif
        foreach (string key in _settings.OpenWindows.ToList())
        {
            try
            {
                if (openers.TryGetValue(key, out Action open))
                    open();
                else if (key.StartsWith("Composant.") && Enum.TryParse<HardwareComponent>(key["Composant.".Length..], out HardwareComponent c))
                    OpenHardware(c);
            }
            catch (Exception) { /* a window that can not open now: the others still come */ }
        }
#if MOBILE
        _quietTabs = false;
#endif
        // the main window keeps the keyboard (the CPC)
        Dispatcher.UIThread.Post(() =>
        {
            Activate();
            Screen.Focus();
        }, DispatcherPriority.Background);
    }
}
