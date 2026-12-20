// Cassette > Créer une cassette: a new blank tape (a WAV file, the format of the tapes recorded by the original),
// inserted at once with REC pressed. What the CPC saves on it (SAVE) is written to the file each time the motor
// stops, and when the recording ends: Stop, Play or Rewind (the tape then becomes an ordinary tape, rewound,
// that LOAD reads back), Eject, another machine, closing the emulator.
// Cassette > Enregistrer: REC on the tape inserted, at its position (what is under is erased, what follows is
// kept, as on a real tape) or after its last data (to add programs). A CDT, CSW or a tape in an archive is
// recorded into a new WAV file (asked), a WAV tape into its own file.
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
    static FilePickerFileType WavTapeFiles => new(Lang.T("Main.WAVTapeWav")) { Patterns = new[] { "*.wav", "*.WAV" } };

    bool _tapeRecording;
    long _tapeSavedSamples;

    async void OnCreateTape(object sender, RoutedEventArgs e) => await CreateTape();

    /// <summary>Creates a new tape (asks where) and inserts it, REC pressed. Returns its path, or null.</summary>
    public async Task<string> CreateTape(string path = null)
    {
        path ??= await PickSaveFile(Lang.T("Main.CreateTape"), Lang.T("Main.NewTapeWav"), WavTapeFiles,
            _tapePath != null ? MediaArchive.Folder(_tapePath) : null);
        if (path == null)
            return null;
        if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            path += ".wav";
        await FinishTapeRecording(reinsert: false);
        string name = Path.GetFileName(path);
        try
        {
            await _runner.InvokeAsync(m =>
            {
                m.StartTapeRecording(name);
                return 0;
            });
            await File.WriteAllBytesAsync(path, await _runner.InvokeAsync(m => m.GetRecordedTapeWav()));   // empty tape
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.CreateTape"), ex.Message);
            return null;
        }
        _tapePath = path;
        _tapeRecording = true;
        _tapeSavedSamples = 0;
        UpdateStatus();
        Screen.Focus();
        return path;
    }

    /// <summary>Cassette > Aller à la fin: after the last data of the tape (a recording in progress ends first).</summary>
    async void OnTapeWindToEnd(object sender, RoutedEventArgs e)
    {
        await FinishTapeRecording(reinsert: true);
        _runner.Post(m =>
        {
            if (m.IsTapeInserted)
                m.WindTapeToEnd();
        });
        UpdateStatus();
        Screen.Focus();
    }

    async void OnTapeRecordHere(object sender, RoutedEventArgs e) => await RecordOnTape(append: false);
    async void OnTapeRecordAfter(object sender, RoutedEventArgs e) => await RecordOnTape(append: true);

    /// <summary>REC on the tape inserted: at its position, or after its last data (<paramref name="append"/>).</summary>
    public async Task<bool> RecordOnTape(bool append, string target = null)
    {
        if (_tapeRecording)
        {
            ShowMessage(Lang.T("Main.Tape2"), Lang.T("Main.TapeAlreadyRecordingREC"));
            return false;
        }
        if (_tapePath == null || !await _runner.InvokeAsync(m => m.IsTapeInserted))
        {
            ShowMessage(Lang.T("Main.Tape2"), Lang.T("Main.NoTapeInsertedInsertOneCreateBlank"));
            return false;
        }
        // a WAV tape is recorded into its own file; a CDT, a CSW or a tape in an archive into a new WAV
        string path = _tapePath;
        if (target == null && (MediaArchive.IsInArchive(path) || !path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)))
        {
            target = await PickSaveFile(Lang.T("Main.RecordTapeWAVFile"),
                Path.ChangeExtension(MediaArchive.DisplayName(path), ".wav"), WavTapeFiles, MediaArchive.Folder(path));
            if (target == null)
                return false;
            if (!target.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                target += ".wav";
        }
        target ??= path;
        string name = Path.GetFileName(target);
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                byte[] samples = m.GetTapeSamples();
                if (samples == null)
                    return Lang.T("Main.ThisTapeCannotReadAgainRecord");
                long position = append ? CpcMachine.EndOfTapeData(samples) : m.TapePositionSamples;
                m.StopTape();
                m.StartTapeRecordingAt(samples, position, name);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        });
        if (error != null)
        {
            ShowMessage(Lang.T("Main.Tape2"), error);
            return false;
        }
        byte[] wav = await _runner.InvokeAsync(m => m.GetRecordedTapeWav());
        try
        {
            await File.WriteAllBytesAsync(target, wav);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Tape2"), Lang.F("Main.CannotWriteTapeN", ex.Message));
        }
        _tapePath = target;
        _tapeRecording = true;
        _tapeSavedSamples = await _runner.InvokeAsync(m => m.TapeRecordedSamples);
        UpdateStatus();
        Screen.Focus();
        return true;
    }

    /// <summary>Every half second: what the CPC recorded is written when the motor has stopped.</summary>
    async void SaveTapeRecordingIfIdle()
    {
        if (!_tapeRecording || _tapePath == null)
            return;
        string path = _tapePath;
        (bool recording, bool motor, long samples) = await _runner.InvokeAsync(m => (m.IsTapeRecording, m.IsTapeMotorOn, m.TapeRecordedSamples));
        if (!recording || motor || samples == _tapeSavedSamples)
            return;
        _tapeSavedSamples = samples;
        byte[] wav = await _runner.InvokeAsync(m => m.IsTapeRecording ? m.GetRecordedTapeWav() : null);
        if (wav == null)
            return;
        try
        {
            await File.WriteAllBytesAsync(path, wav);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Tape2"), Lang.F("Main.CannotWriteTapeN", ex.Message));
        }
    }

    /// <summary>
    /// Ends the recording: the file is written; with <paramref name="reinsert"/> the tape is inserted again as an
    /// ordinary tape, at its start (to read it back), otherwise it is ejected.
    /// </summary>
    async Task FinishTapeRecording(bool reinsert)
    {
        if (!_tapeRecording)
            return;
        _tapeRecording = false;
        string path = _tapePath;
        byte[] wav = await _runner.InvokeAsync(m => m.IsTapeRecording ? m.StopTapeRecording() : null);
        if (wav != null && path != null)
        {
            try
            {
                await File.WriteAllBytesAsync(path, wav);
            }
            catch (Exception ex)
            {
                ShowMessage(Lang.T("Main.Tape2"), Lang.F("Main.CannotWriteTapeN", ex.Message));
            }
        }
        if (reinsert && path != null && wav != null && wav.Length > 44)
        {
            string name = Path.GetFileName(path);
            string error = await _runner.InvokeAsync(m =>
            {
                try
                {
                    m.InsertTape(wav, name);
                    return null;
                }
                catch (Exception ex)
                {
                    return ex.Message;
                }
            });
            if (error != null)
            {
                _tapePath = null;
                ShowMessage(Lang.T("Main.Tape2"), error);
            }      // nothing recorded yet
        }
        else
            _tapePath = null;
        UpdateStatus();
    }

    /// <summary>The machine is replaced while a tape is recorded: what was recorded is written (emulation thread).</summary>
    void SaveTapeOnMachineClosing(CpcMachine m)
    {
        if (!m.IsTapeRecording || _tapePath == null)
            return;
        try
        {
            File.WriteAllBytes(_tapePath, m.GetRecordedTapeWav());
        }
        catch (IOException)
        {
        }
        string path = _tapePath;
        Dispatcher.UIThread.Post(() =>
        {
            _tapeRecording = false;
            if (_tapePath == path)
                _tapePath = null;
            UpdateStatus();
        });
    }
}
