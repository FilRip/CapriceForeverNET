using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Core.Imaging;
using CapriceForever.Desktop.Emulation;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow : AppWindow
{
    readonly AppSettings _settings = AppSettings.Load();

    /// <summary>The settings of the application (saved when it closes).</summary>
    internal AppSettings Settings => _settings;
    readonly EmulatorRunner _runner = new();
    readonly HashSet<PhysicalKey> _pressed = [];
    // keys typed as their PC character (redefinition off): the character of each key down
    readonly Dictionary<PhysicalKey, char> _typedChars = [];
    readonly DispatcherTimer _statusTimer;
    int _framePending;
    bool _closeConfirmed;
    MachineProfile _profile;

    public EmulatorRunner Runner => _runner;

    public MainWindow()
    {
        InitializeComponent();
        WindowPlacement.Attach(this, "Principale", _settings);

        Screen.Smooth = _settings.Smooth;
        SmoothItem.IsChecked = _settings.Smooth;
        ShowStatusBarItem.IsChecked = _settings.ShowStatusBar;
        StatusBar.IsVisible = _settings.ShowStatusBar;
        MuteItem.IsChecked = _settings.Muted;
        DriveSoundItem.IsChecked = _settings.DriveSound;
        _runner.Muted = _settings.Muted;

        // only for this menu: the opening of its sub-menu (profiles of the Settings folder) comes here too, and
        // building the menu again then would remove the sub-menu being opened (it was always shown empty)
        ModelsMenu.SubmenuOpened += (_, e) =>
        {
            if (e.Source == ModelsMenu)
                BuildProfilesMenu();
        };
        DisksMenu.SubmenuOpened += (_, _) => RefreshWriteProtectItems();

        InitMedia();
        InitQuickSave();
        InitDisplay();
        _runner.AutoTurboDisk = _settings.AutoTurboDisk;
        _runner.AutoTurboTape = _settings.AutoTurboTape;
        InitSpeed();
        InitInput();
        InitTouch();
        InitLanguage();
        InitNet();
        InitUpdates();
        InitRewind();
        BuildRecentMenus();
#if MOBILE
        InitMobile();
#endif
        KeyboardMapper.Load();
        InitMouse();
        InitCheats();
        InitMenuScroll();
        InitDiskLed();
        InitPrinter();
        InitExpansions();
        _runner.MachineStarted += m => MixerWindow.Apply(m, _settings);        // volumes of Son > Mixage
        _runner.MachineClosing += OnMachineClosing;
        _runner.VideoFailed += OnVideoFailed;                              // session being recorded
        _runner.FrameReady += OnFrameReady;
        _runner.Error += ex => Dispatcher.UIThread.Post(() => ShowMessage(Lang.T("Main.Error"), ex.Message));

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPreviewKeyUp, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => ReleaseAllKeys();

        _statusTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, async (_, _) =>
        {
            UpdateStatus();
            // |CTR of the M4 Board: its cartridge inserted (the machine becomes a CPC+ if needed, restarts on it)
            if (_runner.TakeM4CartridgeRequest() is string cartridge)
                await InsertCartridge(cartridge);
        });
        _statusTimer.Start();

        Opened += (_, _) => StartEmulation();
        Closing += async (_, e) =>
        {
            if (!_closeConfirmed)
            {
                // the disks modified by the CPC, and the cartridge changed, are saved (or not) before quitting
                e.Cancel = true;
                if (await ConfirmSaveMedia())
                {
                    // a session being recorded is written before quitting
                    if (_snrState == SnrState.Recording)
                        await StopSnr();
                    // and a video being recorded is completed, a tape being recorded written
                    await StopVideo(showMessage: false);
                    await FinishTapeRecording(reinsert: true);
                    _closeConfirmed = true;
                    Close();
                }
                else
                    UpdateCloseCancelled();
                return;
            }
            // a network game: the other player is told
            LeaveNetGame();
            // the tool windows go with the main window (their timers stop before the emulation); the list of those
            // open is kept for the next start
            RememberToolWindows();
            _debugger?.Close();
            foreach (DebuggerWindow view in _debuggerViews.ToList())
                view.Close();
            _poke?.Close();
            _actionReplay?.Close();
            _mixer?.Close();
            _keyboardMapping?.Close();
            _diskWindow?.Close();
            _filesWindow?.Close();
            _graphicsExplorer?.Close();
            _ioEditor?.Close();
            _cdtViewer?.Close();
            _convertTape?.Close();
            _tapeToDisk?.Close();
            _basicDebugger?.Close();
            _scriptsWindow?.Close();
            StopPrinter();
            _printerWindow?.Close();
            _albireoWindow?.Close();
            StopScript();
            foreach (HardwareWindow w in _hardware.Values.ToList())
                w.Close();
            // the media in the drives (their paths) are inserted again at the next start
            _settings.DiskA = _diskPaths[0];
            _settings.DiskB = _diskPaths[1];
            _settings.Tape = _tapePath;
            _settings.Save();
            _runner.Dispose();
        };
    }

    // ------------------------------------------------------------------ emulation
    void StartEmulation()
    {
        // command line (the first start only): /Settings, /Quiet... are taken before the machine is made
        CommandLine commandLine = TakeCommandLine();
        if (commandLine != null)
            ApplyEarlyOptions(commandLine);
        _hideAll = commandLine?.HideAll == true;
        if (commandLine?.HideMenu == true)
        {
            // /HideMenu: no menu bar at the start (Affichage > Voir le menu, F1, shows it)
            MenuBar.IsVisible = false;
            ShowMenuItem.IsChecked = false;
        }
        string roms = _settings.RomsDirectory;
        if (string.IsNullOrEmpty(roms) || !Directory.Exists(roms))
            roms = CpcModel.FindRomsDirectory(AppContext.BaseDirectory) ?? CpcModel.FindRomsDirectory(Environment.CurrentDirectory);
        _settings.RomsDirectory = roms;
        MachineProfile profile = _settings.Profile ??
            (MachineProfile.BuiltIn.FirstOrDefault(m => m.Name == _settings.Model) ?? MachineProfile.BuiltIn.First(m => m.Name == "CPC 6128 FR")).Clone();
        try
        {
            List<string> warnings = [];
            CpcSettings settings = profile.CreateSettings(roms, warnings);
            _profile = profile;
            UpdateRewindKeys();
            _runner.AudioDevice = _settings.AudioDevice;           // Son > Mixage > Sortie audio
            _runner.Start(settings, MarkStarted(StartupAction(commandLine)));
            if (warnings.Count > 0)
                ShowMessage("ROMs", string.Join("\n", warnings));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CannotStart"), ex.Message);
        }
        Screen.Focus();
    }

    /// <summary>Restarts the emulator with another machine profile (the disks and the tape stay inserted).</summary>
    public async Task<bool> ApplyProfile(MachineProfile profile)
    {
        if (NetRefuses())
            return false;
        if (!await ConfirmSaveMedia())
            return false;
        await FinishTapeRecording(reinsert: true);       // a new tape being recorded goes on as an ordinary tape
        try
        {
            List<string> warnings = [];
            CpcSettings settings = profile.CreateSettings(_settings.RomsDirectory, warnings);
            _profile = profile;
            ForgetRomWritesAllowed();             // the ROMs change: asked again before changing one
            UpdateRewindKeys();
            _settings.Profile = profile;
            ReleaseAllKeys();
            string[] disks = [.. _diskPaths];
            string tape = _tapePath;
            _runner.Restart(settings, NetResyncAfter(m =>
            {
                for (int d = 0; d < 2; d++)
                    if (disks[d] != null && MediaArchive.Exists(disks[d]))
                        m.InsertDisk((DiskDrive)d, MediaArchive.Read(disks[d]), MediaArchive.DisplayName(disks[d]), MediaArchive.IsReadOnly(disks[d]));
                if (tape != null && MediaArchive.Exists(tape))
                    m.InsertTape(MediaArchive.Read(tape), MediaArchive.DisplayName(tape));
            }));
            if (warnings.Count > 0)
                ShowMessage("ROMs", string.Join("\n", warnings));
            return true;
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CannotChangeMachine"), ex.Message);
            return false;
        }
        finally
        {
            Screen.Focus();
        }
    }

    public async void ChangeModel(MachineProfile profile) => await ApplyProfile(profile.Clone());

    /// <summary>Folder of the .ini profiles: the one chosen in Fichier > Préférences, or the default one (DefaultProfilesDirectory).</summary>
    string ProfilesDirectory
    {
        get
        {
            string dir = !string.IsNullOrWhiteSpace(_settings.ProfilesDirectory) ? _settings.ProfilesDirectory : DefaultProfilesDirectory;
            return dir != null && Directory.Exists(dir) ? dir : null;
        }
    }

    /// <summary>
    /// The folder of the profiles by default: "Settings" next to the program (the profiles of Caprice Forever given
    /// with it); without it (Android, iOS), "Settings" next to the ROMs folder, as the original; null: neither.
    /// </summary>
    string DefaultProfilesDirectory
    {
        get
        {
            string withProgram = Path.Combine(AppContext.BaseDirectory, "Settings");
            if (Directory.Exists(withProgram))
                return withProgram;
            DirectoryInfo parent = _settings.RomsDirectory == null ? null : Directory.GetParent(Path.TrimEndingDirectorySeparator(_settings.RomsDirectory));
            return parent == null ? null : Path.Combine(parent.FullName, "Settings");
        }
    }

    void BuildProfilesMenu()
    {
        ModelsMenu.Items.Clear();
        void Add(MachineProfile p, string header)
        {
            MenuItem item = new()
            {
                Header = header,
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "profile",
                IsChecked = _profile != null && (p.FilePath != null ? p.FilePath == _profile.FilePath : p.Name == _profile.Name),
            };
            item.Click += (_, _) => ChangeModel(p);
            ModelsMenu.Items.Add(item);
        }
        foreach (MachineProfile p in MachineProfile.BuiltIn)
            Add(p, p.Name);
        string dir = ProfilesDirectory;
        if (dir != null)
        {
            List<string> files = [.. Directory.GetFiles(dir, "*.ini").OrderBy(f => f, StringComparer.OrdinalIgnoreCase)];
            if (files.Count > 0)
            {
                MenuItem sub = new() { Header = Lang.T("Main.CapriceForeverProfilesSettingsFolder") };
                foreach (string f in files)
                {
                    MachineProfile p;
                    try
                    {
                        p = MachineProfile.Load(f);
                    }
                    catch
                    {
                        continue;
                    }
                    MenuItem item = new()
                    {
                        Header = p.Name,
                        ToggleType = MenuItemToggleType.Radio,
                        GroupName = "profile",
                        IsChecked = _profile?.FilePath == f,
                    };
                    item.Click += (_, _) => ChangeModel(p);
                    sub.Items.Add(item);
                }
                ModelsMenu.Items.Add(new Separator());
                ModelsMenu.Items.Add(sub);
            }
        }
        ModelsMenu.Items.Add(new Separator());
        MenuItem open = new() { Header = Lang.T("Main.OpenIniProfile") };
        open.Click += async (_, _) =>
        {
            string p = await PickFile(Lang.T("Main.MachineProfile"), new Avalonia.Platform.Storage.FilePickerFileType(Lang.T("Main.ProfilesIni")) { Patterns = new[] { "*.ini", "*.INI" } });
            if (p == null)
                return;
            try
            {
                await ApplyProfile(MachineProfile.Load(p));
            }
            catch (Exception ex)
            {
                ShowMessage(Lang.T("Main.Profile"), ex.Message);
            }
        };
        MenuItem save = new() { Header = Lang.T("Main.SaveProfileAs") };
        save.Click += async (_, _) =>
        {
            if (_profile == null)
                return;
            string path = await PickSaveFile(Lang.T("Main.SaveProfile"), (_profile.Name.TrimEnd(' ', '*')) + ".ini",
                new Avalonia.Platform.Storage.FilePickerFileType(Lang.T("Main.ProfilesIni")) { Patterns = new[] { "*.ini", "*.INI" } });
            if (path == null)
                return;
            try
            {
                _profile.Save(path);
                _settings.Profile = _profile;
            }
            catch (Exception ex)
            {
                ShowMessage(Lang.T("Main.Profile"), ex.Message);
            }
        };
        ModelsMenu.Items.Add(open);
        ModelsMenu.Items.Add(save);
    }

    async void OnMachineSettings(object sender, RoutedEventArgs e)
    {
        if (_profile == null || NetRefuses())
            return;
        SettingsWindow dlg = new(_profile, _settings.RomsDirectory) { Icon = Icon };
        WindowPlacement.Attach(dlg, "Configuration", _settings);
        await dlg.ShowDialog(this);
        if (dlg.Result != null)
            await ApplyProfile(dlg.Result);
    }

    void OnFrameReady()
    {
        // one pending UI update at most
        if (System.Threading.Interlocked.Exchange(ref _framePending, 1) == 1)
            return;
        Dispatcher.UIThread.Post(() =>
        {
            _framePending = 0;
            Screen.UpdateFrom(_runner);
        }, DispatcherPriority.Render);
    }

    void UpdateStatus()
    {
        StatusModel.Text = _profile == null ? "" : $"{_profile.Name}  (CRTC {_profile.CRTCType})"
            + (_profile.Multiface2 ? "  MF2" : "") + (_profile.Hacker ? "  Hacker" : "") + (_profile.TechniMusique ? "  TMPI" : "")
            + (_profile.PlayCity ? "  PlayCity" : "") + (_profile.Digiblaster ? "  Digiblaster" : "")
            + (_runner.HasXMem ? "  X-Mem" : "")
            + (_runner.HasXMass ? (_runner.XMassActivity switch
            {
                1 => "  X-Mass ▶",
                2 => "  X-Mass ●",
                _ => "  X-Mass"
            }) : "")
            + (_runner.HasHd20 ? (_runner.Hd20Activity switch
            {
                1 => "  HD20 ▶",
                2 => "  HD20 ●",
                _ => "  HD20"
            }) : "")
            + (_runner.HasAlbireo ? "  Albireo" : "") + (_runner.HasM4 ? "  M4" : "") + NetStatus();
        Multiface2Item.IsEnabled = Multiface2ResetItem.IsEnabled = _profile?.Multiface2 == true;
        HackerItem.IsEnabled = _profile?.Hacker == true;
        UsifacSwapItem.IsEnabled = _profile?.Usifac == true;
        StatusAudio.Text = !_runner.AudioAvailable ? Lang.T("Main.SoundUnavailable") : _runner.Muted ? Lang.T("Main.SoundMuted") : Lang.T("Main.Sound");
        ToolTip.SetTip(StatusAudio, Lang.T(_runner.AudioAvailable ? "Main.SoundClickTip" : "Main.SoundClickTipMixer"));
        StatusSpeed.Text = PasteStatus() + (_settings.KeyboardJoystick ? Lang.T("Main.KeyboardJoystick") : "") +
            (_mouseDevice != CpcMouseDevice.None ? Lang.F("Main.Mouse", MouseDeviceName(_mouseDevice)) : "") +
            (_cheatMode != CheatMode.None ? CheatStatus() + "   " : "") +
            (_runner.Paused ? RewindStatus() : _runner.Turbo ? $"Turbo {_runner.Speed * 100:F0} %"
                : _runner.AutoTurboActive ? Lang.F("Main.FastLoading", _runner.Speed * 100)
                : _settings.SpeedPercent != 100 ? Lang.F("Main.Speed", _settings.SpeedPercent, _runner.Speed * 100)
                : $"{_runner.Speed * 100:F0} %");
        RefreshMediaStatus();
        UpdateRecordStatus();
        UpdateVideoStatus();
        UpdatePauseButton();
        _runner.RewindBlocked = RewindBlockReason() != null;
        SaveTapeRecordingIfIdle();
        if (_snrState != SnrState.None)
            UpdateSnrStatus();
    }

    // ------------------------------------------------------------------ keyboard
    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
#if MOBILE
        // Android: the Back key comes as Escape, without the Escape key of a keyboard (MainWindow.Mobile.cs)
        if (IsBackKey(e))
        {
            e.Handled = true;
            OnBackPressed();
            return;
        }
#endif
        // Emulator shortcuts
        if (e.KeyModifiers == KeyModifiers.Shift && MouseDeviceForKey(e.Key) is { } device)
        {
            ToggleMouseDevice(device);
            e.Handled = true;
            return;
        }
        // Ctrl+Maj+V: the clipboard typed on the CPC (Ctrl+V alone is a key combination of the CPC)
        if (e.Key == Key.V && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            OnPasteClipboard(null, null);
            e.Handled = true;
            return;
        }
        // rewind: back, forward, pause (keys of the machine settings)
        if (RewindKeyDown(e))
            return;
        switch (e.Key)
        {
            case Key.F1:
                OnShowMenu(null, null);
                e.Handled = true;
                return;
            case Key.F2:
                OnOpenAndRun(null, null);
                e.Handled = true;
                return;
            case Key.F3:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                    OnQuickLoad(null, null);
                else
                    OnQuickSave(null, null);
                e.Handled = true;
                return;
            case Key.F4:
                OnMachineSettings(null, null);
                e.Handled = true;
                return;
            case Key.F5:
                OnReset(null, null);
                e.Handled = true;
                return;
            case Key.F6:
                OnTapePlay(null, null);
                e.Handled = true;
                return;
            case Key.F7:
                OnTapeStop(null, null);
                e.Handled = true;
                return;
            case Key.F8:
                OnKeyboardJoystick(null, null);
                e.Handled = true;
                return;
            case Key.F9:
                OnTurbo(null, null);
                e.Handled = true;
                return;
            case Key.F10:
                OnMultiface2Stop(null, null);
                e.Handled = true;
                return;
            // the red button of Le Hacker (only when it is connected: End can be a key of the CPC otherwise)
            case Key.End when _profile?.Hacker == true:
                OnHackerButton(null, null);
                e.Handled = true;
                return;
            // the disk button of the USIfAC II (only when it is there: Home can be a key of the CPC otherwise)
            case Key.Home when _profile?.Usifac == true:
                OnUsifacSwap(null, null);
                e.Handled = true;
                return;
            case Key.F11:
                OnFullScreen(null, null);
                e.Handled = true;
                return;
            case Key.F12:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
                    OnMute(null, null);
                else
                    OpenDebugger();
                e.Handled = true;
                return;
        }
        if (KeyboardJoystickKey(e, true))
            return;
        KeyboardMapper.NoteSymbol(e.PhysicalKey, e.KeySymbol);       // names of the keys (keyboard mapping window)
        if (TypedCharKeyDown(e))
            return;
        if (KeyboardMapper.TryGetCpcKey(e.PhysicalKey, out byte code))
        {
            if (_pressed.Add(e.PhysicalKey))
                _runner.Post(m => m.PressMatrixKey(code));
            e.Handled = true; // the CPC gets the key (Alt does not open the menu)
        }
    }

    void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
#if MOBILE
        if (IsBackKey(e))
        {
            e.Handled = true;
            return;
        }
#endif
        if (RewindKeyUp(e))
            return;
        if (KeyboardJoystickKey(e, false))
            return;
        if (TypedCharKeyUp(e))
            return;
        if (KeyboardMapper.TryGetCpcKey(e.PhysicalKey, out byte code))
        {
            _pressed.Remove(e.PhysicalKey);
            // SHIFT and CONTROL have two PC keys each
            bool stillDown = _pressed.Any(k => KeyboardMapper.TryGetCpcKey(k, out byte c) && c == code);
            if (!stillDown)
                _runner.Post(m => m.ReleaseMatrixKey(code));
            e.Handled = true;
        }
    }

    /// <summary>
    /// Redefinition off: a key that gives a character on the PC (letters, digits, signs, space, the / * - + of the
    /// numeric keypad; not its digits, nor with CONTROL) types this character on the CPC, with the keys and SHIFT it
    /// needs there (! on a French PC keyboard gives ! and not the = of the CPC key at that place). A character the
    /// CPC cannot type is left out. The other keys (arrows, RETURN, DEL, SHIFT, CONTROL, COPY...) stay where they are.
    /// </summary>
    bool TypedCharKeyDown(KeyEventArgs e)
    {
        // redefinition on: the / * - + of the numeric keypad too (no CPC key at their place), unless redefined
        if (_settings.UseKeyboardMapping && !(IsKeypadSign(e.PhysicalKey) && !KeyboardMapper.TryGetCpcKey(e.PhysicalKey, out _)))
            return false;
        if (_typedChars.ContainsKey(e.PhysicalKey))
        {
            e.Handled = true;                      // auto-repeat of the PC: the CPC repeats by itself
            return true;
        }
        string symbol = e.KeySymbol;
        if (string.IsNullOrEmpty(symbol) || symbol.Length != 1 || symbol[0] < ' ' || symbol[0] == '\x7F'
            || (e.PhysicalKey.ToString().StartsWith("NumPad", StringComparison.Ordinal) && !IsKeypadSign(e.PhysicalKey))
            || (e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt)))
            return false;
        char c = symbol[0];
        _typedChars[e.PhysicalKey] = c;
        if (c < 256)
            _runner.Post(m => m.AsciiKeyDown(c));
        e.Handled = true;
        return true;
    }

    /// <summary>
    /// The / * - + keys of the numeric keypad: no key of the CPC at their place (its keypad has the digits, the dot
    /// and ENTER), so they type their sign, as the same signs of the main keyboard, with the redefinition on or off
    /// (on: unless one of them is given a CPC key in Entrées > Redéfinir les touches du clavier).
    /// </summary>
    static bool IsKeypadSign(PhysicalKey key) => key is PhysicalKey.NumPadDivide or PhysicalKey.NumPadMultiply
        or PhysicalKey.NumPadSubtract or PhysicalKey.NumPadAdd;

    bool TypedCharKeyUp(KeyEventArgs e)
    {
        if (!_typedChars.Remove(e.PhysicalKey, out char c))
            return false;
        // SHIFT and CONTROL as the PC keys are again (the character pressed or released them as it needed)
        bool shift = _pressed.Any(k => KeyboardMapper.TryGetCpcKey(k, out byte s) && s == KeyboardMapper.CpcShift);
        bool control = _pressed.Any(k => KeyboardMapper.TryGetCpcKey(k, out byte s) && s == KeyboardMapper.CpcControl);
        _runner.Post(m =>
        {
            if (c < 256)
                m.AsciiKeyUp(c);
            if (shift)
                m.PressMatrixKey(KeyboardMapper.CpcShift);
            else
                m.ReleaseMatrixKey(KeyboardMapper.CpcShift);
            if (control)
                m.PressMatrixKey(KeyboardMapper.CpcControl);
            else
                m.ReleaseMatrixKey(KeyboardMapper.CpcControl);
        });
        e.Handled = true;
        return true;
    }

    void ReleaseAllKeys()
    {
        _pressed.Clear();
        _typedChars.Clear();
        _joysticks.KeyboardMask = 0;
        _joysticks.TouchMask = 0;
        VirtualKeyboard.ReleaseAll();
        TouchJoystickPad.ReleaseAll();
        _runner.Post(m =>
        {
            unsafe
            {
                for (int i = 0; i < Core.Native.NATIVECPC_KEYBOARD_MATRIX_NBLINES; i++)
                    m.NativeCPC->keyboard_matrix[i] = 0xFF;
            }
        });
    }

    // ------------------------------------------------------------------ menu
    /// <summary>Red STOP button of the Multiface 2 (F10).</summary>
    void OnMultiface2Stop(object sender, RoutedEventArgs e)
    {
        if (_profile?.Multiface2 != true || NetRefuses())
            return;
        ReleaseAllKeys();
        _runner.Post(m => m.StopMultiface2());
        Screen.Focus();
    }

    /// <summary>
    /// RESET button of the Multiface 2: resets the CPC; the memory of the Multiface (its 8 KB of RAM, with what it
    /// saved) is kept, and it is back to its state at power-on (not active, visible). The original Caprice Forever
    /// had only the STOP button.
    /// </summary>
    void OnMultiface2Reset(object sender, RoutedEventArgs e)
    {
        if (_profile?.Multiface2 != true || NetRefuses())
            return;
        ReleaseAllKeys();
        _runner.Post(m => m.Reset());
        ResumeAfterReset();
        Screen.Focus();
    }

    /// <summary>
    /// Red button of Le Hacker / Hackit (End): the CPC restarts on the Hacker, its memory kept (the program that ran
    /// is there to look at). A reset (F5) switches the Hacker off: BASIC again.
    /// </summary>
    void OnHackerButton(object sender, RoutedEventArgs e)
    {
        if (_profile?.Hacker != true || NetRefusesAll())
            return;
        if (RunningScript is { ResumeAtReset: false })
            StopScript();
        ReleaseAllKeys();
        _runner.Post(m =>
        {
            if (m.HasHacker)
                m.PressHackerButton();
            else
                Avalonia.Threading.Dispatcher.UIThread.Post(() => Flash(Lang.T("Main.HackerNoROM")));
        });
        Screen.Focus();
    }

    /// <summary>
    /// Disk button of the USIfAC II (Home): the next of the images chosen by |MG, |MG2, |MG3, |MG4 (after the 4th, the
    /// 1st), in the drive A when the FDC emulation (|FDC) is on.
    /// </summary>
    void OnUsifacSwap(object sender, RoutedEventArgs e)
    {
        if (_profile?.Usifac != true || NetRefusesAll())
            return;
        _runner.Post(m =>
        {
            (int slot, string name) = m.PressUsifacButton();
            string text = m.Usifac == null ? Lang.T("Main.UsifacNoRom")
                : slot == 0 ? Lang.T("Main.UsifacNoOtherDisk")
                : Lang.F("Main.UsifacDiskSlot", slot, name);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Flash(text));
        });
        Screen.Focus();
    }

    void OnReset(object sender, RoutedEventArgs e)
    {
        if (NetRefuses())
            return;
        // a reset of the user stops the script, unless it asked otherwise (resumescriptatreset)
        if (RunningScript is { ResumeAtReset: false })
            StopScript();
        ReleaseAllKeys();
        _runner.Post(m => m.Reset());
        ResumeAfterReset();
        Screen.Focus();
    }

    DebuggerWindow _debugger;

    void OnDebugger(object sender, RoutedEventArgs e) => OpenDebugger();

    /// <summary>Opens the debugger (or brings it to the front).</summary>
    public DebuggerWindow OpenDebugger()
    {
        if (_debugger == null)
        {
            _debugger = new DebuggerWindow(this, _runner);
            WindowPlacement.Attach(_debugger, "Debogueur", _settings);
            _debugger.Closed += (_, _) => _debugger = null;
            _debugger.Show();
        }
        else
            _debugger.Activate();
        return _debugger;
    }

    // the views of the debugger (Outils > Nouveau débogueur Z80): as many as wanted
    readonly List<DebuggerWindow> _debuggerViews = [];
    int _debuggerViewCount;

    void OnNewDebugger(object sender, RoutedEventArgs e) => OpenNewDebugger();

    /// <summary>
    /// Outils > Nouveau débogueur Z80: a new view of the debugger (without the controls of the Z80); the debugger itself
    /// when it is not open (it has the controls).
    /// </summary>
    public DebuggerWindow OpenNewDebugger()
    {
        if (_debugger == null)
            return OpenDebugger();
        DebuggerWindow view = new(this, _runner, ++_debuggerViewCount);
        _debuggerViews.Add(view);
        view.Closed += (_, _) => _debuggerViews.Remove(view);
        view.Show();
        return view;
    }

    /// <summary>The views of the debugger open.</summary>
    public IReadOnlyList<DebuggerWindow> DebuggerViews => _debuggerViews;

    // chip windows (Outils menu): one per chip
    readonly Dictionary<HardwareComponent, HardwareWindow> _hardware = [];

    void OnHardware(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && Enum.TryParse(tag, out HardwareComponent c))
            OpenHardware(c);
    }

    /// <summary>Opens the window of a chip (or brings it to the front).</summary>
    public HardwareWindow OpenHardware(HardwareComponent component)
    {
        if (_hardware.TryGetValue(component, out HardwareWindow existing))
        {
            existing.Activate();
            return existing;
        }
        HardwareWindow w = new(this, _runner, component);
        WindowPlacement.Attach(w, "Composant." + component, _settings);
        w.Closed += (_, _) => _hardware.Remove(component);
        _hardware[component] = w;
        w.Show();
        return w;
    }

    /// <summary>A reset made during the pause starts the machine again (the CPC is seen starting).</summary>
    void ResumeAfterReset()
    {
        if (!_runner.Paused)
            return;
        _runner.RewindDirection = 0;
        SetPaused(false);
    }

    /// <summary>Pause or restart the emulation (debugger).</summary>
    public void SetPaused(bool paused)
    {
        if (paused)
            ReleaseAllKeys();
        _runner.Paused = paused;
        SyncPause();
    }

    /// <summary>Updates the Pause menu and the status bar after a change of the runner (breakpoint).</summary>
    public void SyncPause()
    {
        PauseItem.IsChecked = _runner.Paused;
        UpdateStatus();
    }

    void OnPause(object sender, RoutedEventArgs e)
    {
        // gone back in time: the machine goes on from the image shown (what was after is forgotten)
        _runner.RewindDirection = 0;
        if (!_runner.Paused)
            ReleaseAllKeys();
        _runner.Paused = !_runner.Paused;
        PauseItem.IsChecked = _runner.Paused;
        UpdateStatus();
        Screen.Focus();
    }

    /// <summary>The button of the status bar: Pause while the machine runs, Play while it is paused.</summary>
    void UpdatePauseButton()
    {
        bool paused = _runner.Paused;
        PauseIcon.IsVisible = !paused;
        PlayIcon.IsVisible = paused;
        KbPauseIcon.IsVisible = !paused;
        KbPlayIcon.IsVisible = paused;
        ToolTip.SetTip(PauseButton, paused ? Lang.T("Main.StartMachineAgainPause") : Lang.T("Main.PauseMachinePause"));
        ToolTip.SetTip(KbPauseButton, ToolTip.GetTip(PauseButton));
        PauseItem.IsChecked = paused;
    }

    void OnSmooth(object sender, RoutedEventArgs e)
    {
        _settings.Smooth = !_settings.Smooth;
        Screen.Smooth = _settings.Smooth;
        SmoothItem.IsChecked = _settings.Smooth;
    }

    void OnFullScreen(object sender, RoutedEventArgs e)
    {
        bool full = WindowState != WindowState.FullScreen;
        WindowState = full ? WindowState.FullScreen : WindowState.Normal;
        MenuBar.IsVisible = !full;
        StatusBar.IsVisible = !full && _settings.ShowStatusBar;
        ShowMenuItem.IsChecked = MenuBar.IsVisible;
    }

    /// <summary>
    /// Affichage > Voir le menu (F1): shows or hides the menu bar (and, in full screen, the status bar), so that the
    /// menus can be reached in full screen.
    /// </summary>
    void OnShowMenu(object sender, RoutedEventArgs e)
    {
#if MOBILE
        // the menu, the status bar and the keyboard together (iOS: the way to hide them without the keyboard)
        SetChrome(!_chromeVisible);
#else
        bool show = !MenuBar.IsVisible;
        MenuBar.IsVisible = show;
        if (WindowState == WindowState.FullScreen)
            StatusBar.IsVisible = show && _settings.ShowStatusBar;
        ShowMenuItem.IsChecked = show;
        Screen.Focus();
#endif
    }

    /// <summary>Affichage > Voir la barre d'état (kept in the settings; hidden in full screen as before).</summary>
    void OnShowStatusBar(object sender, RoutedEventArgs e)
    {
        _settings.ShowStatusBar = !_settings.ShowStatusBar;
        ShowStatusBarItem.IsChecked = _settings.ShowStatusBar;
#if MOBILE
        StatusBar.IsVisible = _settings.ShowStatusBar;
        UpdateMobileDock();
        PlaceStatusBar();
#else
        StatusBar.IsVisible = _settings.ShowStatusBar && (WindowState != WindowState.FullScreen || MenuBar.IsVisible);
#endif
        _settings.Save();
        Screen.Focus();
    }

    /// <summary>
    /// A click on "Actif" / "Coupé" in the status bar: left button, the sound is muted or comes back; right button,
    /// Son > Mixage (also without a sound output: its list of the outputs).
    /// </summary>
    void OnStatusAudioPressed(object sender, PointerPressedEventArgs e)
    {
        PointerPoint point = e.GetCurrentPoint(StatusAudio);
        if (point.Properties.IsRightButtonPressed)
        {
            e.Handled = true;
            OnMixer(null, null);
            return;
        }
        if (!point.Properties.IsLeftButtonPressed || !_runner.AudioAvailable)
            return;
        e.Handled = true;
        OnMute(null, null);
        Screen.Focus();
    }

    void OnMute(object sender, RoutedEventArgs e)
    {
        _settings.Muted = !_settings.Muted;
        _runner.Muted = _settings.Muted;
        MuteItem.IsChecked = _settings.Muted;
        UpdateStatus();
    }

    async void OnScreenshot(object sender, RoutedEventArgs e)
    {
        // the image of the moment of the click: the CPC goes on while the file is chosen
        uint[] image = CaptureScreen();
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("Main.Screenshot"),
            SuggestedFileName = "capture.png",
            DefaultExtension = "png",
            FileTypeChoices = new[] { new FilePickerFileType(Lang.T("Main.PNGImage")) { Patterns = new[] { "*.png" } } }
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        try
        {
            SaveScreenshot(path, image);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Screenshot"), Lang.F("Main.CannotWriteImageN", ex.Message));
        }
    }

    /// <summary>The current image of the CPC (768 x 544, each line doubled), 0x00RRGGBB.</summary>
    public unsafe uint[] CaptureScreen()
    {
        int w = CpcMachine.VisibleWidth, h = CpcMachine.VisibleHeight;
        uint[] img = new uint[w * h * 2];
        fixed (uint* p = img)
        {
            _runner.CopyScreen(p, w * 8); // even lines
            for (int y = 0; y < h; y++)
                Buffer.MemoryCopy(p + 2 * y * w, p + (2 * y + 1) * w, w * 4, w * 4);
        }
        return img;
    }

    /// <summary>Saves the current image (768 x 544, each line doubled) as PNG.</summary>
    public void SaveScreenshot(string path) => SaveScreenshot(path, CaptureScreen());

    /// <summary>Saves an image taken by CaptureScreen as PNG.</summary>
    public unsafe void SaveScreenshot(string path, uint[] image)
    {
        int w = CpcMachine.VisibleWidth, h = CpcMachine.VisibleHeight;
        fixed (uint* p = image)
            PngWriter.Save(path, p, w, h * 2, w * 4);
    }

    void OnQuit(object sender, RoutedEventArgs e) => Close();

    void OnKeyboardHelp(object sender, RoutedEventArgs e) => ShowMessage(Lang.T("Main.Keyboard"),
        Lang.T("Main.PCKeysArePlacedLikeThoseCPCMatch") +
        Lang.T("Main.FrenchCPCBehavesAsAZERTYEnglishCPCAs") +
        Lang.T("Main.EnterRETURNKeypadEnterENTERBackspace") +
        Lang.T("Main.LeftAltCOPYNumericKeypadFunctionKeys") +
        Lang.T("Main.F2OpenRunF5ResetF6F7TapePlayStopN") +
        Lang.T("Main.F8KeyboardAsJoystickF9MaximumSpeedN") +
        Lang.T("Main.PausePauseF11FullScreenF12Debugger") +
        Lang.T("Main.YouCanAlsoDragDropDskSnaCdtWavFile"));

    /// <summary>Page of the project (Aide > À propos).</summary>
    public const string ProjectUrl = "https://www.github.com/filrip/CapriceForeverNET";

    void OnAbout(object sender, RoutedEventArgs e)
    {
        // the versions, "Site officiel :" and the link to the project (clickable), then the rest of the text
        TextBlock link = new()
        {
            Text = ProjectUrl,
            Foreground = Brushes.DodgerBlue,
            TextDecorations = TextDecorations.Underline,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        link.PointerReleased += async (_, _) =>
        {
            try
            {
                await Launcher.LaunchUriAsync(new Uri(ProjectUrl));
            }
            catch (Exception)
            {
            }
        };
        ShowMessage(Lang.T("Main.About"),
            Lang.F("Main.CapriceForeverNETVNCapriceForever", AppVersion, CoreVersion).TrimEnd('\n'),
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 4, 0, 12),
                Children = { new TextBlock { Text = Lang.T("Main.OfficialSite") }, link },
            },
            Lang.T("Main.PortFaceliftCCapriceForeverAmstrad") + Lang.T("Main.OriginalCodeFrDRicCosteGPLV3License"));
    }

    /// <summary>Version of the application (InformationalVersion of the exe: &lt;Version&gt; of its project).</summary>
    public static string AppVersion => VersionOf(typeof(MainWindow).Assembly);

    /// <summary>Version of the engine (CapriceForever.Core.dll, its own &lt;Version&gt;).</summary>
    public static string CoreVersion => VersionOf(typeof(CpcMachine).Assembly);

    static string VersionOf(System.Reflection.Assembly a) =>
        (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(a)?.InformationalVersion
         ?? a.GetName().Version?.ToString(2) ?? "?").Split('+')[0];

    void ShowMessage(string title, string text) => ShowMessage(title, text, null, null);

    /// <summary>A message with a control (<paramref name="middle"/>: a link...) between two texts.</summary>
    void ShowMessage(string title, string text, Control middle, string after)
    {
        if (_quiet)
        {
            // /Quiet: no window, the message goes to the status bar
            Flash($"{title} : {text.Split('\n')[0]}");
            return;
        }
        Button ok = new() { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                MaxWidth = 560,
                Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } }
            }
        };
        StackPanel panel = (StackPanel)dlg.Content;
        if (middle != null)
            panel.Children.Add(middle);
        if (after != null)
            panel.Children.Add(new TextBlock { Text = after, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(ok);
        ok.Click += (_, _) => dlg.Close();
        if (IsVisible)
            dlg.ShowDialog(this);
        else
            dlg.Show();
    }
}
