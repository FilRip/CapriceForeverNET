// Cassette > Créer une cassette: a new blank tape (a WAV file, the format of the tapes recorded by the original),
// inserted at once with REC pressed. What the CPC saves on it (SAVE) is written to the file each time the motor
// stops, and when the recording ends: Stop, Play or Rewind (the tape then becomes an ordinary tape, rewound,
// that LOAD reads back), Eject, another machine, closing the emulator.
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
    static readonly FilePickerFileType WavTapeFiles = new("Cassette WAV (*.wav)") { Patterns = new[] { "*.wav", "*.WAV" } };

    bool _tapeRecording;
    long _tapeSavedSamples;

    async void OnCreateTape(object sender, RoutedEventArgs e) => await CreateTape();

    /// <summary>Creates a new tape (asks where) and inserts it, REC pressed. Returns its path, or null.</summary>
    public async Task<string> CreateTape(string path = null)
    {
        path ??= await PickSaveFile("Créer une cassette", "Nouvelle cassette.wav", WavTapeFiles,
            _tapePath != null ? MediaArchive.Folder(_tapePath) : null);
        if (path == null) return null;
        if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) path += ".wav";
        await FinishTapeRecording(reinsert: false);
        string name = Path.GetFileName(path);
        try
        {
            await _runner.InvokeAsync(m => { m.StartTapeRecording(name); return 0; });
            await File.WriteAllBytesAsync(path, await _runner.InvokeAsync(m => m.GetRecordedTapeWav()));   // empty tape
        }
        catch (Exception ex) { ShowMessage("Créer une cassette", ex.Message); return null; }
        _tapePath = path;
        _tapeRecording = true;
        _tapeSavedSamples = 0;
        UpdateStatus();
        Screen.Focus();
        return path;
    }

    /// <summary>Every half second: what the CPC recorded is written when the motor has stopped.</summary>
    async void SaveTapeRecordingIfIdle()
    {
        if (!_tapeRecording || _tapePath == null) return;
        string path = _tapePath;
        var (recording, motor, samples) = await _runner.InvokeAsync(m => (m.IsTapeRecording, m.IsTapeMotorOn, m.TapeRecordedSamples));
        if (!recording || motor || samples == _tapeSavedSamples) return;
        _tapeSavedSamples = samples;
        var wav = await _runner.InvokeAsync(m => m.IsTapeRecording ? m.GetRecordedTapeWav() : null);
        if (wav == null) return;
        try { await File.WriteAllBytesAsync(path, wav); }
        catch (Exception ex) { ShowMessage("Cassette", $"Impossible d'écrire la cassette :\n{ex.Message}"); }
    }

    /// <summary>
    /// Ends the recording: the file is written; with <paramref name="reinsert"/> the tape is inserted again as an
    /// ordinary tape, at its start (to read it back), otherwise it is ejected.
    /// </summary>
    async Task FinishTapeRecording(bool reinsert)
    {
        if (!_tapeRecording) return;
        _tapeRecording = false;
        string path = _tapePath;
        var wav = await _runner.InvokeAsync(m => m.IsTapeRecording ? m.StopTapeRecording() : null);
        if (wav != null && path != null)
        {
            try { await File.WriteAllBytesAsync(path, wav); }
            catch (Exception ex) { ShowMessage("Cassette", $"Impossible d'écrire la cassette :\n{ex.Message}"); }
        }
        if (reinsert && path != null && wav != null && wav.Length > 44)
        {
            string name = Path.GetFileName(path);
            string error = await _runner.InvokeAsync(m =>
            {
                try { m.InsertTape(wav, name); return null; }
                catch (Exception ex) { return ex.Message; }
            });
            if (error != null) { _tapePath = null; ShowMessage("Cassette", error); }      // nothing recorded yet
        }
        else _tapePath = null;
        UpdateStatus();
    }

    /// <summary>The machine is replaced while a tape is recorded: what was recorded is written (emulation thread).</summary>
    void SaveTapeOnMachineClosing(CpcMachine m)
    {
        if (!m.IsTapeRecording || _tapePath == null) return;
        try { File.WriteAllBytes(_tapePath, m.GetRecordedTapeWav()); } catch (IOException) { }
        string path = _tapePath;
        Dispatcher.UIThread.Post(() =>
        {
            _tapeRecording = false;
            if (_tapePath == path) _tapePath = null;
            UpdateStatus();
        });
    }
}
