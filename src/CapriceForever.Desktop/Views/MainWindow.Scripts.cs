// Cheats > Scripts: the window of the scripts, and what their commands need from the emulator (IScriptHost).
// The script runs on the emulation thread after each frame; what changes the interface (paths of the media,
// menus, pause, speed) is passed to the interface thread.
using System;
using System.IO;
using System.Linq;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Scripts;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow : IScriptHost
{
    ScriptsWindow _scriptsWindow;
    volatile CheatScript _script;
    string _scriptFolder;
    bool _scriptHooked;

    void OnScripts(object sender, RoutedEventArgs e) => OpenScripts();

    public ScriptsWindow OpenScripts()
    {
        if (_scriptsWindow != null)
        {
            _scriptsWindow.Activate();
            return _scriptsWindow;
        }
        _scriptsWindow = new ScriptsWindow(this, _settings);
        WindowPlacement.Attach(_scriptsWindow, "Scripts", _settings);
        _scriptsWindow.Closed += (_, _) => _scriptsWindow = null;
        _scriptsWindow.Show(this);
        return _scriptsWindow;
    }

    /// <summary>The script running (null: none).</summary>
    public CheatScript RunningScript => _script is { Running: true } s ? s : null;

    /// <summary>Runs a script (the one running stops). <paramref name="folder"/>: folder of its file, for the names it gives.</summary>
    public CheatScript RunScript(string text, string folder, Action<string> finished)
    {
        StopScript();
        if (!_scriptHooked)
        {
            _scriptHooked = true;
            _runner.FrameCompleted += m => _script?.Tick(m);
        }
        _scriptFolder = folder;
        CheatScript script = new(text, this);
        script.Finished += msg => Dispatcher.UIThread.Post(() => finished?.Invoke(msg));
        script.Start();
        if (script.Running)
            _script = script;
        return script;
    }

    public void StopScript()
    {
        CheatScript s = _script;
        _script = null;
        s?.Stop();
    }

    // ------------------------------------------------------------------ IScriptHost (emulation thread)
    string IScriptHost.ResolvePath(string name)
    {
        name = PathCase.Normalize(name.Trim().Trim('"'));          // "disques\jeu.dsk" of a script written on Windows
        if (Path.IsPathRooted(name) && !PathCase.IsWindowsRooted(name))
            return PathCase.FindFile(null, name) ?? name;
        System.Collections.Generic.List<string> bases = [];
        if (_scriptFolder != null)
            bases.Add(_scriptFolder);
        if (_diskPaths[0] != null)
            bases.Add(MediaArchive.Folder(_diskPaths[0]));
        if (_diskPaths[1] != null)
            bases.Add(MediaArchive.Folder(_diskPaths[1]));
        if (_tapePath != null)
            bases.Add(MediaArchive.Folder(_tapePath));
        bases.Add(AppSettings.Folder);
        foreach (string b in bases)
        {
            if (string.IsNullOrEmpty(b))
                continue;
            string p = PathCase.FindFile(b, name);
            if (p != null)
                return p;
        }
        return Path.Combine(bases.Find(b => !string.IsNullOrEmpty(b)) ?? Environment.CurrentDirectory, name);
    }

    void IScriptHost.InsertDisk(CpcMachine m, DiskDrive drive, string path)
    {
        if (!MediaArchive.Exists(path))
            throw new FileNotFoundException(Lang.F("Main.DiskNotFound", path));
        bool readOnly = MediaArchive.IsReadOnly(path);
        m.InsertDisk(drive, MediaArchive.Read(path), MediaArchive.DisplayName(path), readOnly);
        _diskPaths[(int)drive] = path;          // at once: the next commands of the same frame see it
        Dispatcher.UIThread.Post(() =>
        {
            (drive == DiskDrive.A ? WriteProtectAItem : WriteProtectBItem).IsChecked = readOnly;
            UpdateStatus();
        });
    }

    void IScriptHost.EjectDisk(CpcMachine m, DiskDrive drive)
    {
        m.EjectDisk(drive);
        _diskPaths[(int)drive] = null;
        Dispatcher.UIThread.Post(UpdateStatus);
    }

    void IScriptHost.SwapDisks(CpcMachine m)
    {
        m.SwapDisks();
        (_diskPaths[0], _diskPaths[1]) = (_diskPaths[1], _diskPaths[0]);
        Dispatcher.UIThread.Post(() =>
        {
            RefreshWriteProtectItems();
            UpdateStatus();
        });
    }

    void IScriptHost.InsertTape(CpcMachine m, string path)
    {
        if (!MediaArchive.Exists(path))
            throw new FileNotFoundException(Lang.F("Main.TapeNotFound", path));
        m.InsertTape(MediaArchive.Read(path), MediaArchive.DisplayName(path));
        Dispatcher.UIThread.Post(() =>
        {
            _tapeRecording = false;
            _tapePath = path;
            UpdateStatus();
        });
    }

    void IScriptHost.RecordTape(CpcMachine m, string path)
    {
        if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            path += ".wav";
        m.StartTapeRecording(Path.GetFileName(path));
        File.WriteAllBytes(path, m.GetRecordedTapeWav());
        Dispatcher.UIThread.Post(() =>
        {
            _tapePath = path;
            _tapeRecording = true;
            _tapeSavedSamples = 0;
            UpdateStatus();
        });
    }

    void IScriptHost.SetWriteProtected(CpcMachine m, DiskDrive drive, bool value)
    {
        m.SetDiskWriteProtected(drive, value);
        Dispatcher.UIThread.Post(RefreshWriteProtectItems);
    }

    void IScriptHost.SetTurbo(bool on)
    {
        if (InNetGame)
            return;
        _runner.Turbo = on;
        Dispatcher.UIThread.Post(() =>
        {
            TurboItem.IsChecked = on;
            UpdateStatus();
        });
    }

    void IScriptHost.SetSpeed(int percent) => Dispatcher.UIThread.Post(() => SetSpeed(percent));

    void IScriptHost.SetPaused(bool paused)
    {
        _runner.Paused = paused;
        Dispatcher.UIThread.Post(SyncPause);
    }

    bool IScriptHost.IsPaused => _runner.Paused;

    void IScriptHost.Exit(int code) => Dispatcher.UIThread.Post(() =>
    {
        Environment.ExitCode = code;
        Close();
    });

    void IScriptHost.LoadSnapshot(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException(Lang.F("Main.SnapshotNotFound", path));
        byte[] data = File.ReadAllBytes(path);
        Dispatcher.UIThread.Post(async () => await LoadSnapshotData(data, path));
    }

    void IScriptHost.SetMouseDevice(CpcMouseDevice device) => Dispatcher.UIThread.Post(() => SetMouseDevice(device));

    void IScriptHost.Message(string text) => Dispatcher.UIThread.Post(() => ShowMessage(Lang.T("Main.Script"), text));

    void IScriptHost.LoadProfile(string name) => Dispatcher.UIThread.Post(() =>
    {
        // a built-in model, or a .ini profile (name, or path)
        MachineProfile profile = MachineProfile.BuiltIn.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (profile == null)
        {
            string file = name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) ? name : name + ".ini";
            if (!Path.IsPathRooted(file) && ProfilesDirectory is string dir)
                file = Path.Combine(dir, file);
            if (File.Exists(file))
                try
                {
                    profile = MachineProfile.Load(file);
                }
                catch (Exception)
                {
                }
        }
        if (profile == null)
        {
            StopScript();
            ShowMessage(Lang.T("Main.Script"), Lang.F("Main.LoadprofileProfileCannotFoundScript", name));
            return;
        }
        ChangeModel(profile);
    });

    void IScriptHost.SaveDisk(CpcMachine m, DiskDrive drive, string path)
    {
        if (!m.IsDiskInserted(drive))
            throw new IOException(Lang.F("Main.SavedriveNoDiskDrive", (drive == DiskDrive.A ? "a" : "b"), drive));
        string current = _diskPaths[(int)drive];
        if (path == null)
        {
            // its own file; an archive, an IPF or a RAW image is never overwritten: a name is needed
            if (current == null || MediaArchive.IsInArchive(current) || CpcMachine.IsConvertedDiskImage(MediaArchive.DisplayName(current)))
                throw new IOException(Lang.F("Main.SavedriveDiskComesFromArchiveIPFRAW", (drive == DiskDrive.A ? "a" : "b"), (drive == DiskDrive.A ? "a" : "b")));
            path = current;
        }
        File.WriteAllBytes(path, m.GetDiskImage(drive));
        _diskPaths[(int)drive] = path;
        Dispatcher.UIThread.Post(UpdateStatus);
    }

    void IScriptHost.SetAudioVolume(int percent) => _runner.OutputVolume = Math.Clamp(percent, 0, 300) / 100f;

    /// <summary>winkeydown= / winkeyup=: the key of the PC goes through the keyboard of the emulator (mapping, shortcuts).</summary>
    void IScriptHost.PcKey(int virtualKey, int modifiers, bool down) => Dispatcher.UIThread.Post(() =>
    {
        (Key key, PhysicalKey physical) = VirtualKeys.From(virtualKey);
        if (physical == PhysicalKey.None && key == Key.None)
            return;
        KeyModifiers mods = KeyModifiers.None;
        if ((modifiers & 1) != 0)
            mods |= KeyModifiers.Shift;
        if ((modifiers & 2) != 0)
            mods |= KeyModifiers.Control;
        if ((modifiers & 4) != 0)
            mods |= KeyModifiers.Alt;
        KeyEventArgs e = new() { RoutedEvent = down ? KeyDownEvent : KeyUpEvent, Key = key, PhysicalKey = physical, KeyModifiers = mods };
        if (down)
            OnPreviewKeyDown(this, e);
        else
            OnPreviewKeyUp(this, e);
    });
}
