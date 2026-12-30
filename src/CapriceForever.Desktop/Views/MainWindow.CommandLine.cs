// Command line. With the parameters of the original (CommandLine.cs: /DriveA=, /Tape=, /Command=... ) the media are
// inserted (the disk of /DriveA started, the tape of /Tape played, as the original), the others of the last session
// being inserted again. With one file only: CapriceForever <fichier ou dossier>
// - .dsk, .ipf, .raw: the disk in drive A; .cdt, .tzx, .csw, .wav: the tape; .sna: the snapshot; .cpr, .xpr, .cro: the cartridge
//   (.zip: the file chosen in the archive), in a new machine (the media of the last session are not inserted again);
// - .bin, .bas, or a file without extension: put on a new disk (in memory, saved in the temporary folder) in drive A
//   and started (RUN"NAME.BIN), as if it had been on a disk: with its AMSDOS header (binary, BASIC: loaded at its
//   addresses), without one it is read as an ASCII file (BASIC program saved with ,A);
// - a folder: all its files on a new disk in drive A (if they fit: 178 KB and 64 entries of a DATA disk), started as
//   a disk is (the program found by the auto-start of the original, otherwise CAT).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    const int DataDiskKB = 178, DataDiskEntries = 64;     // capacity of a DATA disk (blocks of 1 KB, directory)
    const int RomdosDiskKB = 796, RomdosDiskEntries = 128; // of a ROMDOS D10 disk (blocks of 2 KB), read by ParaDOS

    bool _commandLineTaken;
    bool _quiet;            // /Quiet: the messages go to the status bar

    /// <summary>The command line, once (the first start of the machine); null when empty.</summary>
    CommandLine TakeCommandLine()
    {
        if (_commandLineTaken)
            return null;
        _commandLineTaken = true;
        CommandLine c = CommandLine.FromProcess(Program.Args);
        return c.Any || c.Unknown.Count > 0 ? c : null;
    }

    /// <summary>What is taken before the machine is made: /Quiet, /NoSettingsUpdate, /Settings (another machine).</summary>
    void ApplyEarlyOptions(CommandLine c)
    {
        _quiet = c.Quiet;
        if (c.NoSettingsUpdate)
            AppSettings.ReadOnly = true;
        if (c.Settings == null)
            return;
        // the settings of the original (.ini: the machine) or of this emulator (.json): not saved at the exit
        AppSettings.ReadOnly = true;
        try
        {
            if (Path.GetExtension(c.Settings).Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                AppSettings other = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(c.Settings), AppJson.Default.AppSettings);
                if (other?.Profile != null)
                    _settings.Profile = other.Profile;
                else if (other?.Model != null)
                {
                    _settings.Model = other.Model;
                    _settings.Profile = null;
                }
                if (!string.IsNullOrEmpty(other?.RomsDirectory))
                    _settings.RomsDirectory = other.RomsDirectory;
            }
            else
                _settings.Profile = MachineProfile.Load(c.Settings);
            Flash(Lang.T("Main.SettingsReplaced") + Path.GetFileName(c.Settings) + Lang.T("Main.TheyWillNotSavedWhenClosing"));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CommandLine"), Lang.F("Main.UnreadableSettingsN", c.Settings, ex.Message));
        }
    }

    /// <summary>
    /// What the new machine does at its start: the media of the last session (those not given on the command line),
    /// then the command line.
    /// </summary>
    Action<CpcMachine> StartupAction(CommandLine c)
    {
        if (c == null)
            return RestoreMedia();
        // one file only: a new machine, then the file (not started, except a program or a folder)
        if (c.SingleFile)
            return m => Avalonia.Threading.Dispatcher.UIThread.Post(async () => await OpenStartupFile(c.Files[0]));
        // the media of the last session that the command line does not replace
        string a = _settings.DiskA, b = _settings.DiskB, t = _settings.Tape;
        bool files = c.Files.Count > 0;
        if (c.DriveA != null || c.NewDiskData || files)
            _settings.DiskA = null;
        if (c.DriveB != null || files)
            _settings.DiskB = null;
        if (c.Tape != null || files)
            _settings.Tape = null;
        Action<CpcMachine> restore = RestoreMedia();
        _settings.DiskA = a;
        _settings.DiskB = b;
        _settings.Tape = t;
        return m =>
        {
            restore?.Invoke(m);
            Avalonia.Threading.Dispatcher.UIThread.Post(async () => await ApplyCommandLine(c));
        };
    }

    /// <summary>The parameters of the command line, in the order of the original (TFormMain::FormShow).</summary>
    public async Task ApplyCommandLine(CommandLine c)
    {
        bool autoRun = c.Command == null;            // a BASIC command given: it is the one typed
        if (c.Cartridge != null)
            await InsertCartridge(c.Cartridge);
        if (c.NewDiskData)
            await MakeDisk("NEWDISK", Array.Empty<(string, string, byte[])>(), null, Lang.T("Main.NewDisk"), start: false);
        else if (c.DriveA != null)
            await InsertDisk(Core.Host.DiskDrive.A, c.DriveA, run: autoRun);
        if (c.DriveB != null)
            await InsertDisk(Core.Host.DiskDrive.B, c.DriveB, run: false);
        // files given without a parameter: the first disk in A, the second in B, a tape, a snapshot, a program...
        bool diskInA = c.DriveA != null || c.NewDiskData;
        foreach (string f in c.Files)
        {
            if (KindOf(f) == MediaKind.Disk)
            {
                await InsertDisk(diskInA ? Core.Host.DiskDrive.B : Core.Host.DiskDrive.A, f, run: !diskInA && autoRun);
                diskInA = true;
            }
            else if (KindOf(f) == MediaKind.Tape)
                await InsertTape(f, run: autoRun);
            else
                await OpenStartupFile(f);
        }
        if (c.ImportFile != null)
            await ImportFile(c.ImportFile, c.ImportKeepHeader);
        if (c.Tape != null)
            await InsertTape(c.Tape, run: autoRun);
        if (c.Snapshot != null)
            await LoadSnapshot(c.Snapshot);
        if (c.Command != null)
        {
            string command = c.Command;
            _runner.Post(m => m.AutoType(m.AutoTypeStartBasic + command + "\n", 100));
        }
        if (c.Script != null)
            await StartScriptFile(c.Script);
        if (c.KeyboardAsJoystick && !_settings.KeyboardJoystick)
            OnKeyboardJoystick(null, null);
        if (c.Turbo && !_runner.Turbo)
            OnTurbo(null, null);
        if (c.Minimized)
            WindowState = Avalonia.Controls.WindowState.Minimized;
        else if (c.Fullscreen && WindowState != Avalonia.Controls.WindowState.FullScreen)
            OnFullScreen(null, null);
        else if (c.Windowed && WindowState == Avalonia.Controls.WindowState.FullScreen)
            OnFullScreen(null, null);
        if (c.Unknown.Count > 0)
            ShowMessage(Lang.T("Main.CommandLine"), Lang.T("Main.UnknownParameters") + string.Join(" ", c.Unknown));
        UpdateStatus();
        Screen.Focus();
    }

    /// <summary>/Script=: the cheat script of the file, started (Cheats Mode > Scripts).</summary>
    async Task StartScriptFile(string path)
    {
        string text;
        try
        {
            text = await File.ReadAllTextAsync(path);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Script"), $"{path} :\n{ex.Message}");
            return;
        }
        RunScript(text, Path.GetDirectoryName(Path.GetFullPath(path)), msg =>
        {
            if (!string.IsNullOrEmpty(msg))
                Flash(msg);
        });
    }

    /// <summary>
    /// /ImportFile= (/ImportFileNoHeader=): a file of the PC copied onto the disk of drive A (TEmulator::ImportDriveFile),
    /// its AMSDOS header kept (renamed) or taken away. A file of the same name is replaced.
    /// </summary>
    async Task ImportFile(string path, bool keepHeader)
    {
        byte[] data;
        try
        {
            data = await File.ReadAllBytesAsync(path);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.ImportFile"), $"{path} :\n{ex.Message}");
            return;
        }
        string name = AmsdosName(Path.GetFileNameWithoutExtension(path));
        string ext = AmsdosName(Path.GetExtension(path), 3, "");
        if (AmsdosHeader.Read(data) != null)
        {
            if (keepHeader)
                AmsdosHeader.Rename(data, name, ext, 0);
            else
                data = data.AsSpan(128).ToArray();
        }
        string tempDisk = _diskPaths[(int)Core.Host.DiskDrive.A] is string p && p.StartsWith(TempDisksFolder, StringComparison.OrdinalIgnoreCase) ? p : null;
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                AmsdosFileSystem fs = m.OpenFileSystem(Core.Host.DiskDrive.A);
                if (fs == null)
                    return Lang.T("Main.NoAMSDOSDiskDriveDriveANewDiskData");
                if (fs.Find(0, name, ext) is AmsdosFile old)
                    fs.Delete(old);
                fs.Write(0, name, ext, data);
                if (tempDisk != null)
                {
                    // a disk made by the emulator: its file follows, it is not "modified"
                    byte[] image = m.GetDiskImage(Core.Host.DiskDrive.A);
                    File.WriteAllBytes(tempDisk, image);
                    m.InsertDisk(Core.Host.DiskDrive.A, image, Path.GetFileName(tempDisk), false);
                }
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
            ShowMessage(Lang.T("Main.ImportFile"), error);
        else
            Flash(Lang.F("Main.ImportedDisk", Path.GetFileName(path), (ext.Length > 0 ? $"{name}.{ext}" : name)));
    }

    static string TempDisksFolder => Path.Combine(Path.GetTempPath(), "CapriceForever");

    /// <summary>Extensions started as a program on a disk (the extension on the disk: BIN, BAS or none).</summary>
    static string ProgramExtension(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".bin" => "BIN",
        ".bas" => Lang.T("Main.DOWN"),
        "" => "",
        _ => null,
    };

    // ------------------------------------------------------------------ files opened by the system (macOS)
    readonly List<string> _systemFiles = [];
    bool _machineStarted;

    /// <summary>The machine started for the first time: the files given by the system meanwhile are opened.</summary>
    Action<CpcMachine> MarkStarted(Action<CpcMachine> then) => m =>
    {
        then?.Invoke(m);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _machineStarted = true;
            RestoreToolWindows();
            List<string> files = [.. _systemFiles];
            _systemFiles.Clear();
            OpenFromSystem(files);
        });
    };

    /// <summary>
    /// Files opened from the Finder of macOS (double-click on a .dsk, dropped on the icon of the Dock): loaded as a
    /// file of the command line, after the start of the machine.
    /// </summary>
    public void OpenFromSystem(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0)
            return;
        if (!_machineStarted)
        {
            _systemFiles.AddRange(paths);
            return;
        }
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            foreach (string p in paths)
                await OpenStartupFile(p);
        });
    }

    /// <summary>Loads the file (or the folder) of the command line into the machine just started.</summary>
    public async Task OpenStartupFile(string path)
    {
        try
        {
            path = Path.GetFullPath(path.TrimEnd('\\', '/'));
        }
        catch
        {
        }
        if (Directory.Exists(path))
        {
            await RunFolder(path);
            return;
        }
        if (!File.Exists(path) && !MediaArchive.Exists(path))
        {
            ShowMessage(Lang.T("Main.CommandLine"), Lang.F("Main.FileNotFoundN", path));
            return;
        }
        if (ProgramExtension(path) is string ext)
        {
            await RunBinary(path, ext);
            return;
        }
        path = await ResolveArchive(path, MediaKind.Disk, MediaKind.Tape, MediaKind.Snapshot, MediaKind.Cartridge);
        if (path == null)
            return;
        switch (KindOf(path))
        {
            case MediaKind.Disk:
                await InsertDisk(Core.Host.DiskDrive.A, path, run: false);
                break;
            case MediaKind.Tape:
                await InsertTape(path, run: false);
                break;
            case MediaKind.Snapshot:
                await LoadSnapshot(path);
                break;
            case MediaKind.Cartridge:
                await InsertCartridge(path);
                break;
            default:
                ShowMessage(Lang.T("Main.CommandLine"), Lang.F("Main.UnknownFormatN", Path.GetFileName(path))
                    + Lang.T("Main.SupportedFormatsDskIpfRawCdtTzxCsw")
                    + Lang.T("Main.BinBasFileWithoutExtensionFolder"));
                break;
        }
        UpdateStatus();
        Screen.Focus();
    }

    /// <summary>AMSDOS name (8 letters or digits, capitals) made from a name of the PC.</summary>
    static string AmsdosName(string name, int max = 8, string empty = "PROGRAM")
    {
        // letters and digits only: they are typed by the auto-type whatever the keyboard of the CPC
        StringBuilder sb = new();
        foreach (char c in name.ToUpperInvariant())
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9' && sb.Length < max)
                sb.Append(c);
        return sb.Length > 0 ? sb.ToString() : empty;
    }

    /// <summary>A file for the disk: its AMSDOS name, and its AMSDOS header renamed (a file without header is kept as it is).</summary>
    static (string Name, string Ext, byte[] Data, bool Header) DiskFile(string name, string ext, byte[] data)
    {
        bool header = AmsdosHeader.Read(data) != null;
        if (header)
            AmsdosHeader.Rename(data, name, ext, 0);
        return (name, ext, data, header);
    }

    /// <summary>
    /// Space taken on a DATA disk (blocks of 1 KB), or a ROMDOS D10 one (<paramref name="blockKB"/> 2), and the
    /// directory entries (16 KB each).
    /// </summary>
    static (int KB, int Entries) DiskSpace(IEnumerable<byte[]> files, int blockKB = 1)
    {
        int kb = 0, entries = 0;
        int blockSize = blockKB * 1024;
        foreach (byte[] d in files)
        {
            int blocks = Math.Max(1, (d.Length + blockSize - 1) / blockSize);
            kb += blocks * blockKB;
            entries += Math.Max(1, (blocks * blockKB + 15) / 16);
        }
        return (kb, entries);
    }

    /// <summary>
    /// A program (.bin, .bas, no extension) started as from a disk: a new DATA disk with the file (NAME.BIN, its
    /// AMSDOS header renamed), in drive A, then a reset and RUN"NAME.BIN.
    /// </summary>
    public async Task RunBinary(string path, string ext = "BIN")
    {
        byte[] data;
        try
        {
            data = await File.ReadAllBytesAsync(path);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CannotRead"), ex.Message);
            return;
        }
        string name = AmsdosName(Path.GetFileNameWithoutExtension(path));
        (string Name, string Ext, byte[] Data, bool Header) file = DiskFile(name, ext, data);
        if (DiskSpace(new[] { data }).KB > DataDiskKB)
        {
            ShowMessage(Path.GetFileName(path), Lang.F("Main.FileDoesNotFitDiskKBMost", DataDiskKB));
            return;
        }
        string run = ext.Length > 0 ? $"{name}.{ext}" : name;
        if (await MakeDisk(name, new[] { (file.Name, file.Ext, file.Data) }, run, Path.GetFileName(path)) && !file.Header)
            Flash(Lang.F("Main.HasNoAMSDOSHeaderReadAsASCIIFile", Path.GetFileName(path)));
    }

    /// <summary>
    /// A folder: all its files (not its sub-folders) on a new disk in drive A, started as a disk is: a ROMDOS D10 disk,
    /// without asking, when they do not fit on a DATA disk (178 KB, 64 entries). Nothing is done when they do not fit
    /// on a ROMDOS D10 disk either (796 KB, 128 entries).
    /// </summary>
    public async Task RunFolder(string folder)
    {
        List<(string FileName, byte[] Data)> items = await ReadFolder(folder);
        if (items != null)
            await FolderDisk(Path.GetFileName(folder), items, Core.Host.DiskDrive.A, true);
    }

    /// <summary>The files of a folder of the PC (not its sub-folders), by name; null (message shown) when one can not be read.</summary>
    async Task<List<(string FileName, byte[] Data)>> ReadFolder(string folder)
    {
        string[] paths;
        try
        {
            paths = [.. Directory.GetFiles(folder).OrderBy(p => p, StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CannotRead"), ex.Message);
            return null;
        }
        List<(string FileName, byte[] Data)> items = [];
        foreach (string p in paths)
        {
            try
            {
                items.Add((Path.GetFileName(p), await File.ReadAllBytesAsync(p)));
            }
            catch (Exception ex)
            {
                ShowMessage(Lang.T("Main.CannotRead"), $"{Path.GetFileName(p)} : {ex.Message}");
                return null;
            }
        }
        return items;
    }

    /// <summary>
    /// The files of a folder on a new DATA disk in <paramref name="drive"/>: started as a disk is when
    /// <paramref name="start"/> (the command line), only inserted otherwise (Disques > Lecteur > Insérer un
    /// répertoire). When they do not fit on a DATA disk (178 KB, 64 entries) but fit on a ROMDOS D10 one (796 KB,
    /// 128 entries, read by ParaDOS), the disk is a ROMDOS D10 one: asked first from the menu (no: nothing is
    /// done), not from the command line. Nothing is done when they fit on neither.
    /// </summary>
    async Task FolderDisk(string folderName, List<(string FileName, byte[] Data)> items, Core.Host.DiskDrive drive, bool start)
    {
        List<(string Name, string Ext, byte[] Data)> files = [];
        HashSet<string> names = [];
        foreach ((string fileName, byte[] data) in items)
        {
            string name = AmsdosName(Path.GetFileNameWithoutExtension(fileName));
            string ext = AmsdosName(Path.GetExtension(fileName), 3, "");
            // two files of the PC can give the same AMSDOS name: a number at the end of the second one
            for (int n = 1; !names.Add($"{name}.{ext}"); n++)
            {
                string suffix = n.ToString();
                name = AmsdosName(Path.GetFileNameWithoutExtension(fileName), 8 - suffix.Length) + suffix;
            }
            (string Name, string Ext, byte[] Data, bool Header) f = DiskFile(name, ext, data);
            files.Add((f.Name, f.Ext, f.Data));
        }
        if (files.Count == 0)
        {
            ShowMessage(folderName, Lang.T("Main.FolderContainsNoFile"));
            return;
        }
        BlankDiskFormat format = BlankDiskFormat.Data;
        (int kb, int entries) = DiskSpace(files.Select(f => f.Data));
        if (kb > DataDiskKB || entries > DataDiskEntries)
        {
            (int romdosKB, int romdosEntries) = DiskSpace(files.Select(f => f.Data), 2);
            if (romdosKB > RomdosDiskKB || romdosEntries > RomdosDiskEntries)
            {
                ShowMessage(folderName, Lang.F("Main.FilesFolderDoNotFitDiskKBEntries", romdosKB, romdosEntries)
                    + Lang.F("Main.KBEntriesMostNothingDone", RomdosDiskKB, RomdosDiskEntries));
                return;
            }
            if (!start && await Ask(folderName, Lang.F("Main.FolderTooBigForDataDisk", kb, DataDiskKB, RomdosDiskKB),
                    Lang.T("Main.CreateRomdosDisk"), Lang.T("Main.Cancel")) != 0)
                return;
            format = BlankDiskFormat.RomdosD10;
        }
        await MakeDisk(AmsdosName(folderName, 8, "DOSSIER"), files, null, folderName, start, drive, format);
    }

    /// <summary>
    /// A new DATA disk (or <paramref name="format"/>) with these files, saved in the temporary folder (CapriceForever\NAME.dsk) and put in
    /// <paramref name="drive"/>, then (<paramref name="start"/>) a reset and RUN"<paramref name="run"/> (null: the
    /// program found on the disk, otherwise CAT).
    /// </summary>
    async Task<bool> MakeDisk(string diskName, IEnumerable<(string Name, string Ext, byte[] Data)> files, string run, string what, bool start = true,
        Core.Host.DiskDrive drive = Core.Host.DiskDrive.A, BlankDiskFormat format = BlankDiskFormat.Data)
    {
        if (_profile != null && !_profile.FloppyDrive)
        {
            ShowMessage(what, Lang.T("Main.MachineHasNoDiskDriveCPC464Without"));
            return false;
        }
        if (!await ConfirmSaveDisk(drive))
            return false;
        // not the file of the disk of the other drive (the same folder in A and B): a number after the name
        string diskPath = Path.Combine(TempDisksFolder, diskName + ".dsk");
        string otherPath = _diskPaths[drive == Core.Host.DiskDrive.A ? (int)Core.Host.DiskDrive.B : (int)Core.Host.DiskDrive.A];
        for (int n = 2; string.Equals(diskPath, otherPath, StringComparison.OrdinalIgnoreCase); n++)
            diskPath = Path.Combine(TempDisksFolder, $"{diskName}-{n}.dsk");
        string diskFile = Path.GetFileName(diskPath);
        List<(string Name, string Ext, byte[] Data)> list = files.ToList();
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                // the disk is made in the drive, then inserted again from its image (not "modified")
                m.InsertDisk(drive, BlankDisk.Create(format), diskFile, false);
                AmsdosFileSystem fs = m.OpenFileSystem(drive, format == BlankDiskFormat.RomdosD10 ? AmsdosFormat.RomdosD10 : AmsdosFormat.Data);
                foreach ((string Name, string Ext, byte[] Data) f in list)
                    fs.Write(0, f.Name, f.Ext, f.Data);
                byte[] image = m.GetDiskImage(drive);
                Directory.CreateDirectory(Path.GetDirectoryName(diskPath));
                File.WriteAllBytes(diskPath, image);
                m.InsertDisk(drive, image, diskFile, false);
                if (!start)
                {
                }
                else if (run != null)
                {
                    m.Reset();
                    m.AutoType(m.AutoTypeStartBasic + $"run\"{run}\n", 100);
                }
                else
                    m.RunDisk();
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(what, error);
            return false;
        }
        _diskPaths[(int)drive] = diskPath;
        (drive == Core.Host.DiskDrive.A ? WriteProtectAItem : WriteProtectBItem).IsChecked = false;
        UpdateStatus();
        Screen.Focus();
        return true;
    }

    /// <summary>For the tests: the media text of the status bar.</summary>
    public string StatusMediaForTest => StatusMedia.Text;
    public string StatusSpeedForTest => StatusSpeed.Text;
    public MachineProfile ProfileForTest => _profile;
    public AppSettings SettingsForTest => _settings;
}
