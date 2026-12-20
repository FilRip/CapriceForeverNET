// Fichier > Sessions (.snr): recording of a game session (snapshot + keyboard / joystick frame by frame) and
// playing of a session, in the "CPC Sessions" format of Caprice Forever.
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    static FilePickerFileType SnrFiles => new(Lang.T("Main.CPCSessionsSnr")) { Patterns = new[] { "*.snr", "*.SNR" } };

    static FilePickerFileType Snr2Files => new(Lang.T("Main.SNR2SessionsSnr2")) { Patterns = new[] { "*.snr2", "*.SNR2" } };

    enum SnrState
    {
        None,
        Recording,
        Playing
    }
    SnrState _snrState;
    bool _snr2;                 // the session is an SNR 2
    string _snrPath;
    long _snrFrames;

    // ------------------------------------------------------------------ recording
    async void OnSnrRecord(object sender, RoutedEventArgs e)
    {
        if (_snrState != SnrState.None)
            return;
        string path = await PickSaveFile(Lang.T("Main.RecordSession"), $"Session {DateTime.Now:yyyy-MM-dd HH-mm-ss}.snr", SnrFiles);
        if (path != null)
            await StartSnrRecording(path);
    }

    /// <summary>Starts recording a session in <paramref name="path"/> (written when it stops).</summary>
    public async Task StartSnrRecording(string path)
    {
        if (NetRefusesAll())
            return;
        _snrPath = path;
        _snr2 = false;
        await _runner.InvokeAsync(m =>
        {
            m.StartSnrRecording();
            return 0;
        });
        _snrState = SnrState.Recording;
        _snrFrames = 0;
        UpdateSnrStatus();
    }

    async void OnSnrStop(object sender, RoutedEventArgs e) => await StopSnr();

    /// <summary>Stops the recording (the file is written) or the playing.</summary>
    public async Task StopSnr()
    {
        if (_snrState == SnrState.Recording && _snr2)
        {
            (byte[] data, long frames) = await _runner.InvokeAsync(m => (m.StopSnr2Recording(), m.SnrFrames));
            _snrState = SnrState.None;
            UpdateSnrStatus();
            WriteSession(data, frames, false);
        }
        else if (_snrState == SnrState.Recording)
        {
            // the disks in the drives: looked for by name next to the .snr (or at their place) when it is played
            string a = DiskReference(_diskPaths[0]), b = DiskReference(_diskPaths[1]);
            (byte[] data, long frames) = await _runner.InvokeAsync(m => (m.StopSnrRecording(a, b), m.SnrFrames));
            _snrState = SnrState.None;
            UpdateSnrStatus();
            try
            {
                await File.WriteAllBytesAsync(_snrPath, data);
                ShowMessage(Lang.T("Main.Session"), Lang.F("Main.SessionSavedN", TimeSpan.FromSeconds(frames / 50.0), _snrPath) +
                    (a != null || b != null ? Lang.T("Main.NNKeepDiskWithSessionSameFolderPlay") : ""));
            }
            catch (Exception ex)
            {
                ShowMessage(Lang.T("Main.Session"), Lang.F("Main.CannotWriteFileN", ex.Message));
            }
        }
        else if (_snrState == SnrState.Playing)
        {
            await _runner.InvokeAsync(m =>
            {
                m.StopSnrPlayback();
                m.StopSnr2Playback();
                return 0;
            });
            _snrState = SnrState.None;
            UpdateSnrStatus();
        }
    }

    void WriteSession(byte[] data, long frames, bool interrupted)
    {
        try
        {
            File.WriteAllBytes(_snrPath, data);
            ShowMessage(Lang.T("Main.Session"), (interrupted ? Lang.T("Main.MachineChangedRecordingSession") : "") +
                Lang.F("Main.SessionSavedN2", (_snr2 ? "SNR 2 " : ""), TimeSpan.FromSeconds(frames / 50.0), _snrPath));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Session"), Lang.F("Main.CannotWriteFileN", ex.Message));
        }
    }

    // ------------------------------------------------------------------ SNR 2
    async void OnSnr2Record(object sender, RoutedEventArgs e)
    {
        if (_snrState != SnrState.None)
            return;
        string path = await PickSaveFile(Lang.T("Main.RecordSNR2Session"), $"Session {DateTime.Now:yyyy-MM-dd HH-mm-ss}.snr2", Snr2Files);
        if (path != null)
            await StartSnr2Recording(path);
    }

    /// <summary>Starts recording an SNR 2 session (machine, ROMs, disks, tape, actions) in <paramref name="path"/>.</summary>
    public async Task StartSnr2Recording(string path)
    {
        _snrPath = path;
        _snr2 = true;
        await _runner.InvokeAsync(m =>
        {
            m.StartSnr2Recording();
            return 0;
        });
        _snrState = SnrState.Recording;
        _snrFrames = 0;
        UpdateSnrStatus();
    }

    async void OnSnr2Play(object sender, RoutedEventArgs e)
    {
        if (_snrState == SnrState.Recording)
            return;
        string path = await PickFile(Lang.T("Main.PlaySNR2Session"), Snr2Files);
        if (path != null)
            await PlaySnr2(path);
    }

    /// <summary>Plays an SNR 2 session: its own machine and ROMs, its disks and tape, then all its actions.</summary>
    public async Task<bool> PlaySnr2(string path)
    {
        if (NetRefusesAll())
            return false;
        CpcMachine.Snr2File f;
        try
        {
            f = CpcMachine.Snr2File.Read(await File.ReadAllBytesAsync(path));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.SNR2Session"), ex.Message);
            return false;
        }
        if (!await ConfirmSaveDisk(DiskDrive.A) || !await ConfirmSaveDisk(DiskDrive.B))
            return false;
        await StopSnr();
        ReleaseAllKeys();
        _diskPaths[0] = _diskPaths[1] = null;
        _tapePath = null;
        _runner.Restart(f.Settings, m =>
        {
            m.RunFrame();
            m.RunFrame();
            m.SnrPlaybackEnded += () => Dispatcher.UIThread.Post(() =>
            {
                if (_snrState != SnrState.Playing)
                    return;
                _snrState = SnrState.None;
                UpdateSnrStatus();
            });
            m.StartSnr2Playback(f);
        });
        _snrPath = path;
        _snr2 = true;
        _snrState = SnrState.Playing;
        _snrFrames = 0;
        UpdateSnrStatus();
        UpdateStatus();
        return true;
    }

    /// <summary>The machine is replaced while a session is recorded: the file is written with what was recorded.</summary>
    void OnMachineClosing(CpcMachine m)
    {
        SaveTapeOnMachineClosing(m);
        if (m.IsRecordingSnr || m.IsRecordingSnr2)
        {
            long frames = m.SnrFrames;
            byte[] data = m.IsRecordingSnr2 ? m.StopSnr2Recording() : m.StopSnrRecording(DiskReference(_diskPaths[0]), DiskReference(_diskPaths[1]));
            Dispatcher.UIThread.Post(() =>
            {
                _snrState = SnrState.None;
                UpdateSnrStatus();
                WriteSession(data, frames, true);
            });
        }
        else if (m.IsPlayingSnr || m.IsPlayingSnr2)
            Dispatcher.UIThread.Post(() =>
            {
                _snrState = SnrState.None;
                UpdateSnrStatus();
            });
    }

    /// <summary>Path of a disk for the session (a file inside a zip: its full "zip|entry" path).</summary>
    static string DiskReference(string path) => string.IsNullOrEmpty(path) ? null : path;

    // ------------------------------------------------------------------ playing
    async void OnSnrPlay(object sender, RoutedEventArgs e)
    {
        if (_snrState == SnrState.Recording)
            return;
        string path = await PickFile(Lang.T("Main.PlaySession"), SnrFiles);
        if (path != null)
            await PlaySnr(path);
    }

    /// <summary>Plays a session: its machine, its snapshot and its disks, then its keyboard frame by frame.</summary>
    public async Task<bool> PlaySnr(string path)
    {
        if (NetRefusesAll())
            return false;
        CpcMachine.SnrFile snr;
        try
        {
            snr = CpcMachine.SnrFile.Read(await File.ReadAllBytesAsync(path));
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Session"), ex.Message);
            return false;
        }

        // disks of the session: at the recorded place, or by name next to the .snr / in the disks folder
        (byte[] Data, string Path)[] disks = new (byte[] Data, string Path)[2];
        string[] names = [snr.DiskA, snr.DiskB];
        for (int d = 0; d < 2; d++)
        {
            if (string.IsNullOrEmpty(names[d]))
                continue;
            string found = FindSessionDisk(names[d], path);
            if (found == null)
            {
                ShowMessage(Lang.T("Main.Session"), Lang.F("Main.DiskDriveNotFoundN", (char)('A' + d), DiskFileName(names[d])) +
                                       Lang.T("Main.PutSameFolderAsSession"));
                return false;
            }
            try
            {
                disks[d] = (await Task.Run(() => MediaArchive.Read(found)), found);
            }
            catch (Exception ex)
            {
                ShowMessage(Lang.T("Main.Session"), ex.Message);
                return false;
            }
        }

        await StopSnr();
        ReleaseAllKeys();
        _snr2 = false;
        bool ok = await LoadSnapshotData(snr.Snapshot, path, m =>
        {
            for (int d = 0; d < 2; d++)
                if (disks[d].Data != null)
                    m.InsertDisk((DiskDrive)d, disks[d].Data, MediaArchive.DisplayName(disks[d].Path), MediaArchive.IsReadOnly(disks[d].Path));
            m.SnrPlaybackEnded += () => Dispatcher.UIThread.Post(() =>
            {
                if (_snrState != SnrState.Playing)
                    return;
                _snrState = SnrState.None;
                UpdateSnrStatus();
            });
            m.StartSnrPlayback(snr);
        });
        if (!ok)
            return false;
        for (int d = 0; d < 2; d++)
            if (disks[d].Data != null)
                _diskPaths[d] = disks[d].Path;
        _snrPath = path;
        _snrState = SnrState.Playing;
        _snrFrames = 0;
        UpdateSnrStatus();
        UpdateStatus();
        return true;
    }

    static string DiskFileName(string reference)
    {
        string r = reference.Replace('\\', '/');
        int bar = r.LastIndexOf('|');
        if (bar >= 0)
            r = r[(bar + 1)..];
        return r[(r.LastIndexOf('/') + 1)..];
    }

    string FindSessionDisk(string reference, string snrPath)
    {
        // the place where it was when the session was recorded
        string archive = reference.Contains('|') ? reference[..reference.IndexOf('|')] : reference;
        if (File.Exists(archive))
            return reference;
        // by name: next to the session, then in the folder of the last disks
        string name = DiskFileName(reference);
        string current = _diskPaths[0]?.Split('|')[0];
        string[] folders = [Path.GetDirectoryName(snrPath), current != null ? Path.GetDirectoryName(current) : null];
        foreach (string folder in folders)
        {
            if (string.IsNullOrEmpty(folder))
                continue;
            string p = Path.Combine(folder, name);
            if (File.Exists(p))
                return p;
        }
        return null;
    }

    // ------------------------------------------------------------------ status bar
    void UpdateSnrStatus()
    {
        SnrRecordItem.IsEnabled = SnrPlayItem.IsEnabled = Snr2RecordItem.IsEnabled = Snr2PlayItem.IsEnabled = _snrState == SnrState.None;
        SnrStopItem.IsVisible = _snrState != SnrState.None;
        SnrStopItem.Header = _snrState == SnrState.Playing ? Lang.T("Main.StopPlayingSession") : Lang.T("Main.StopRecordingSession");
        SnrStopButton.IsVisible = _snrState != SnrState.None;
        if (_snrState == SnrState.None)
            return;
        SnrIconRecord.IsVisible = _snrState == SnrState.Recording;
        SnrIconPlay.IsVisible = _snrState == SnrState.Playing;
        SnrTime.Text = $"{(_snr2 ? "SNR 2" : "SNR")} {TimeSpan.FromSeconds(_snrFrames / 50.0):mm\\:ss}";
        Avalonia.Controls.ToolTip.SetTip(SnrStopButton, _snrState == SnrState.Playing ? Lang.T("Main.StopPlayingSession2") : Lang.T("Main.StopRecordingSession2"));
        _ = RefreshSnrFrames();
    }

    async Task RefreshSnrFrames() => _snrFrames = await _runner.InvokeAsync(m => m.SnrFrames);
}
