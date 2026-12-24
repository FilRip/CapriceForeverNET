// User settings of the desktop application, stored as JSON in the folder CapriceForever.NET of the user
// (C:\Users\<name>\CapriceForever.NET on Windows, ~/CapriceForever.NET on Linux and macOS).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace CapriceForever.Desktop;

public sealed class AppSettings
{
    public string Model { get; set; } = "CPC 6128 FR";
    /// <summary>Language of the interface (File > Language): code of a file languages/&lt;code&gt;.ini; null = that of the system.</summary>
    public string Language { get; set; }
    /// <summary>Current machine profile (built-in or .ini).</summary>
    public Core.Host.MachineProfile Profile { get; set; }
    public string RomsDirectory { get; set; }
    /// <summary>Folder of the .ini profiles of the machines; null: "Settings" next to the program (or next to the ROMs folder).</summary>
    public string ProfilesDirectory { get; set; }
    /// <summary>Tool windows open when the emulator was closed (keys of WindowPlacement), opened again at the start.</summary>
    public List<string> OpenWindows { get; set; }
    /// <summary>Audio output (Son > Mixage); null = default output of the system.</summary>
    public string AudioDevice { get; set; }
    public bool Smooth { get; set; } = true;
    /// <summary>0 = colour monitor, 1 = green monitor, 2 = night mode (red).</summary>
    public int Monitor { get; set; }
    /// <summary>Affichage > Voir la barre d'état: the status bar at the bottom of the window.</summary>
    public bool ShowStatusBar { get; set; } = true;
    /// <summary>Brightness of the CPC palette (10 = normal, 5 to 15).</summary>
    public int Brightness { get; set; } = 10;
    /// <summary>Darkening of the scanlines in % (0 = none).</summary>
    public int Scanlines { get; set; }
    /// <summary>Integer zoom only (all the CPC pixels have the same size).</summary>
    public bool IntegerScale { get; set; }
    /// <summary>Affichage > Garder aspect ratio (false: the image fills the window or the screen).</summary>
    public bool KeepAspect { get; set; } = true;
    public bool Muted { get; set; }
    public double Volume { get; set; } = 1.0;
    public double Gain { get; set; } = 2.0;
    /// <summary>Son > Mixage: volume of each source in % (100 = level of origin).</summary>
    public int MixSpeaker { get; set; } = 100;
    public int MixFloppy { get; set; } = 100;
    /// <summary>Son > Activer le son du lecteur de disquette (the volume of Mixage > Lecteur is kept when off).</summary>
    public bool DriveSound { get; set; } = true;
    public int MixTape { get; set; } = 100;
    public int MixSpeech { get; set; } = 100;
    public int MixDigiblaster { get; set; } = 100;
    public int MixPlayCity { get; set; } = 100;
    public bool KeyboardJoystick { get; set; }
    public bool StartIsSpace { get; set; } = true;
    /// <summary>
    /// Entrées > Utiliser la redéfinition des touches du clavier: on, the keys are positional (where the CPC key is);
    /// off, the character of the PC key is typed (! gives ! on the CPC, with the keys it needs there).
    /// </summary>
    public bool UseKeyboardMapping { get; set; } = true;
    /// <summary>Visual keyboard of the CPC shown (null: shown on Android, hidden on a PC).</summary>
    public bool? VirtualKeyboard { get; set; }
    /// <summary>Touch joystick over the screen.</summary>
    public bool TouchJoystick { get; set; }
    /// <summary>Transparency of the touch joystick, in percent.</summary>
    public int TouchJoystickTransparency { get; set; } = 50;
    /// <summary>Machine > Afficher raccourcis pour voir le menu et le clavier: ▶ in the keyboard, ◀ over the screen.</summary>
    public bool ChromeShortcuts { get; set; } = true;
    /// <summary>Base folder of the snapshots (quick saves); null = "Snap" next to the executable.</summary>
    public string SnapshotsDirectory { get; set; }
    /// <summary>Quick save slot (1 to 9).</summary>
    public int QuickSaveSlot { get; set; } = 1;
    /// <summary>Maximum speed while the disk drive is working (not in the original Caprice Forever).</summary>
    public bool AutoTurboDisk { get; set; }
    /// <summary>Maximum speed while a tape is loading.</summary>
    public bool AutoTurboTape { get; set; }
    /// <summary>Media in the drives when the emulator was closed (paths only, "archive.zip|entry" for an archive),
    /// inserted again at the next start.</summary>
    public string DiskA { get; set; }
    public string DiskB { get; set; }
    public string Tape { get; set; }
    /// <summary>Recent files (10 at most, the last one first), one list by menu: Disquettes > Lecteur A / Lecteur B,
    /// Cassette, Cartouche, and Fichier > Snapshots récents ("archive.zip|entry" for a file of an archive).</summary>
    public List<string> RecentDiskA { get; set; }
    public List<string> RecentDiskB { get; set; }
    public List<string> RecentTapes { get; set; }
    public List<string> RecentCartridges { get; set; }
    public List<string> RecentSnapshots { get; set; }
    /// <summary>Machine > Vitesse: speed of the emulation in % (100 = the real CPC).</summary>
    public int SpeedPercent { get; set; } = 100;
    /// <summary>Cheats > Scripts: text of the script and its file.</summary>
    public string ScriptText { get; set; }
    public string ScriptPath { get; set; }

    /// <summary>Réseau > Rejoindre une partie: the last address given.</summary>
    public string NetAddress { get; set; }
    /// <summary>Port of the network games (Créer / Rejoindre une partie).</summary>
    public int NetPort { get; set; } = Core.Net.NetLink.DefaultPort;
    /// <summary>Theme of the interface (Fichier > Préférences): its name (Themes/name.ini) and the colours in use.</summary>
    public string Theme { get; set; }
    public ThemeColours ThemeColors { get; set; }

    /// <summary>Réseau > Remapper les touches envoyées: key pressed -> key sent (codes of the CPC matrix, -1: none).</summary>
    public System.Collections.Generic.List<NetKeyRemap> NetRemap { get; set; }

    /// <summary>Z80 debugger: the comments of the assistant in the disassembly (unchecked: only those of the user).</summary>
    public bool DebuggerAutoComments { get; set; } = true;
    /// <summary>Z80 debugger: while the CPC runs, the window shown again at each frame (50 times per second) instead of every 300 ms.</summary>
    public bool DebuggerLiveRefresh { get; set; } = true;
    /// <summary>Z80 debugger: the beam of the video shown over the image of the CPC while the machine is paused.</summary>
    public bool DebuggerShowBeam { get; set; }
    /// <summary>Z80 debugger, tab Espions: the watches as typed (an address or a name).</summary>
    public System.Collections.Generic.List<string> DebuggerWatches { get; set; } = [];
    /// <summary>Z80 debugger > Paramètres de l'assistant: what the assistant does (firmware, system variables and screen, hardware, texts).</summary>
    public bool DebuggerAssistFirmware { get; set; } = true;
    public bool DebuggerAssistSystem { get; set; } = true;
    public bool DebuggerAssistHardware { get; set; } = true;
    public bool DebuggerAssistTexts { get; set; } = true;
    public bool DebuggerAssistCoverage { get; set; } = true;
    public bool DebuggerShowHeat { get; set; } = true;
    /// <summary>Shares of the time (%) from which a line of the disassembly is ▒, ▓, █ (code coverage).</summary>
    public double DebuggerHeatWarm { get; set; } = 0.01;
    public double DebuggerHeatHot { get; set; } = 0.1;
    public double DebuggerHeatHottest { get; set; } = 1.0;

    /// <summary>Window Mémoire: bytes per line, bytes per group (0: no groups).</summary>
    public int MemoryBytesPerLine { get; set; } = 16;
    public int MemoryGroupSize { get; set; } = 8;

    /// <summary>Position and size of each window (Views/WindowPlacement.cs), by name.</summary>
    public System.Collections.Generic.Dictionary<string, Views.WindowBounds> Windows { get; set; } = [];

    /// <summary>Folder of the files of the user (settings.json, keyboard.json).</summary>
    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "CapriceForever.NET");

    /// <summary>Folder of the first versions (AppData\Roaming\CapriceForever, ~/.config/CapriceForever).</summary>
    static string OldFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CapriceForever");

    static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>The files of the old folder are copied into the new one, once (the old folder is left as it is).</summary>
    static void MoveOldFiles()
    {
        try
        {
            if (File.Exists(FilePath) || !Directory.Exists(OldFolder))
                return;
            Directory.CreateDirectory(Folder);
            foreach (string name in new[] { "settings.json", "keyboard.json" })
            {
                string from = Path.Combine(OldFolder, name), to = Path.Combine(Folder, name);
                if (File.Exists(from) && !File.Exists(to))
                    File.Copy(from, to);
            }
        }
        catch (Exception)
        {
        }
    }

    public static AppSettings Load()
    {
        // files of the X-Mem, X-Mass and Albireo given by a name: in the settings folder (X-Mem, X-Mass, Share)
        CapriceForever.Core.Host.MachineProfile.DataFolder = Folder;
        MoveOldFiles();
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize(File.ReadAllText(FilePath), AppJson.Default.AppSettings) ?? new AppSettings();
        }
        catch (Exception)
        {
        }
        return new AppSettings();
    }

    /// <summary>The settings are not written (command line: /NoSettingsUpdate, /Settings).</summary>
    public static bool ReadOnly { get; set; }

    public void Save()
    {
        if (ReadOnly)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, AppJson.Default.AppSettings));
        }
        catch (Exception)
        {
        }
    }
}
