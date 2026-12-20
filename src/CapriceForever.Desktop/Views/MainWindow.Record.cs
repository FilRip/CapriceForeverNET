// Son > Mixage (volume of each source) and Son > Enregistrer le son dans un fichier WAV: everything that goes to the sound card (PSG, DMA of the CPC+,
// Techni-Musique, PlayCity, Digiblaster...). A stop button in the status bar ends it at any time.
using System;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    MixerWindow _mixer;

    void OnMixer(object sender, RoutedEventArgs e) => OpenMixer();

    /// <summary>Opens the Mixage window (one only).</summary>
    public MixerWindow OpenMixer()
    {
        if (_mixer != null)
        {
            _mixer.Activate();
            return _mixer;
        }
        _mixer = new MixerWindow(this, _runner, _settings);
        WindowPlacement.Attach(_mixer, "Mixage", _settings);
        _mixer.Closed += (_, _) => _mixer = null;
        _mixer.Show(this);
        return _mixer;
    }

    /// <summary>Son > Activer le son du lecteur de disquette.</summary>
    void OnDriveSound(object sender, RoutedEventArgs e)
    {
        _settings.DriveSound = !_settings.DriveSound;
        DriveSoundItem.IsChecked = _settings.DriveSound;
        _runner.Post(m => MixerWindow.Apply(m, _settings));
        Screen.Focus();
    }

    /// <summary>For the tests.</summary>
    public void ToggleDriveSoundForTest() => OnDriveSound(null, null);

    async void OnRecordSound(object sender, RoutedEventArgs e)
    {
        if (_runner.Recorder != null)
        {
            await StopRecording();
            return;
        }
        int rate = sender is Avalonia.Controls.MenuItem { Tag: string tag } && int.TryParse(tag, out int r) ? r : 0;
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("Main.RecordSound"),
            SuggestedFileName = Lang.F("Main.CapriceWav", DateTime.Now),
            ShowOverwritePrompt = true,
            DefaultExtension = "wav",
            FileTypeChoices = new[] { new FilePickerFileType(Lang.T("Main.WAVSound")) { Patterns = new[] { "*.wav" } } },
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        await StartRecording(path, rate);
    }

    /// <summary>Starts the recording in a WAV file.</summary>
    /// <param name="sampleRate">frequency of the file: 0 or 62500 = that of the CPC sound of the emulator, 44100...</param>
    public async System.Threading.Tasks.Task StartRecording(string path, int sampleRate = 0)
    {
        try
        {
            await _runner.StartRecording(path, sampleRate);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.SoundRecording"), Lang.F("Main.CannotCreateFileN", ex.Message));
            return;
        }
        UpdateRecordStatus();
    }

    async void OnStopRecording(object sender, RoutedEventArgs e) => await StopRecording();

    public async System.Threading.Tasks.Task StopRecording()
    {
        WavRecorder recorder = _runner.Recorder;
        if (recorder == null)
            return;
        TimeSpan duration = await _runner.StopRecording();
        UpdateRecordStatus();
        ShowMessage(Lang.T("Main.SoundRecording"), Lang.F("Main.SoundSavedHzN", duration, recorder.SampleRate, recorder.Path));
    }

    void UpdateRecordStatus()
    {
        WavRecorder recorder = _runner.Recorder;
        RecordStopButton.IsVisible = recorder != null;
        RecordItem.IsVisible = recorder == null;
        RecordStopItem.IsVisible = recorder != null;
        if (recorder != null)
            RecordTime.Text = $"REC {recorder.Duration:mm\\:ss}";
    }
}
