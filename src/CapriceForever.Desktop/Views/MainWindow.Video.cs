// Fichier > Enregistrer une vidéo: image and sound of the emulator in an AVI (built in) or an MP4 (with ffmpeg).
// A stop button in the status bar ends it at any time.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    bool _videoStopping;

    async void OnRecordVideo(object sender, RoutedEventArgs e)
    {
        if (_runner.Video != null) { await StopVideo(); return; }
        bool mp4 = VideoRecorder.FindFfmpeg() != null;
        var types = new List<FilePickerFileType>();
        if (mp4) types.Add(new FilePickerFileType("Vidéo MP4 (H.264 + AAC, compacte)") { Patterns = new[] { "*.mp4" } });
        types.Add(new FilePickerFileType("Vidéo AVI (Motion JPEG + PCM)") { Patterns = new[] { "*.avi" } });
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Enregistrer une vidéo",
            SuggestedFileName = $"Caprice {DateTime.Now:yyyy-MM-dd HH-mm-ss}.{(mp4 ? "mp4" : "avi")}",
            ShowOverwritePrompt = true,
            DefaultExtension = mp4 ? "mp4" : "avi",
            FileTypeChoices = types,
        });
        string path = file?.TryGetLocalPath();
        if (path == null) return;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext != ".avi" && ext != ".mp4") path += mp4 ? ".mp4" : ".avi";
        await StartVideo(path);
    }

    /// <summary>Starts recording a video (.avi, or .mp4 when ffmpeg is installed).</summary>
    public async Task StartVideo(string path)
    {
        try { await _runner.StartVideo(path); }
        catch (Exception ex) { ShowMessage("Enregistrement vidéo", $"Impossible de commencer la vidéo :\n{ex.Message}"); return; }
        UpdateVideoStatus();
    }

    async void OnStopVideo(object sender, RoutedEventArgs e) => await StopVideo();

    /// <summary>Stops the video and completes the file (a few seconds for an MP4).</summary>
    public async Task StopVideo(bool showMessage = true)
    {
        if (_runner.Video == null || _videoStopping) return;
        _videoStopping = true;
        UpdateVideoStatus();
        var video = await _runner.StopVideo();
        _videoStopping = false;
        UpdateVideoStatus();
        if (video == null || !showMessage) return;
        if (video.Error != null)
            ShowMessage("Enregistrement vidéo", $"La vidéo n'a pas pu être terminée :\n{video.Error.Message}");
        else
            ShowMessage("Enregistrement vidéo", $"Vidéo enregistrée ({video.Duration:mm\\:ss}) dans :\n{video.Path}");
    }

    /// <summary>The writing failed during the recording (disk full...).</summary>
    void OnVideoFailed(VideoRecorder video) => Dispatcher.UIThread.Post(() =>
    {
        UpdateVideoStatus();
        ShowMessage("Enregistrement vidéo", $"L'enregistrement de la vidéo s'est arrêté :\n{video.Error?.Message}");
    });

    void UpdateVideoStatus()
    {
        var video = _runner.Video;
        bool on = video != null || _videoStopping;
        VideoStopButton.IsVisible = on;
        VideoItem.IsVisible = !on;
        VideoStopItem.IsVisible = on;
        VideoStopButton.IsEnabled = !_videoStopping;
        if (_videoStopping) VideoTime.Text = "Finalisation...";
        else if (video != null) VideoTime.Text = $"VIDÉO {video.Duration:mm\\:ss}";
    }
}
