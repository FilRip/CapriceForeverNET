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
        if (_runner.Video != null)
        {
            await StopVideo();
            return;
        }
        bool mp4 = VideoRecorder.FindFfmpeg() != null;
        List<FilePickerFileType> types = [];
        if (mp4)
            types.Add(new FilePickerFileType(Lang.T("Main.MP4VideoH264AACCompact")) { Patterns = new[] { "*.mp4" } });
        types.Add(new FilePickerFileType(Lang.T("Main.AVIVideoMotionJPEGPCM")) { Patterns = new[] { "*.avi" } });
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("Main.RecordVideo"),
            SuggestedFileName = $"Caprice {DateTime.Now:yyyy-MM-dd HH-mm-ss}.{(mp4 ? "mp4" : "avi")}",
            ShowOverwritePrompt = true,
            DefaultExtension = mp4 ? "mp4" : "avi",
            FileTypeChoices = types,
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext != ".avi" && ext != ".mp4")
            path += mp4 ? ".mp4" : ".avi";
        await StartVideo(path);
    }

    /// <summary>Starts recording a video (.avi, or .mp4 when ffmpeg is installed).</summary>
    public async Task StartVideo(string path)
    {
        try
        {
            await _runner.StartVideo(path);
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.VideoRecording"), Lang.F("Main.CannotStartVideoN", ex.Message));
            return;
        }
        UpdateVideoStatus();
    }

    async void OnStopVideo(object sender, RoutedEventArgs e) => await StopVideo();

    /// <summary>Stops the video and completes the file (a few seconds for an MP4).</summary>
    public async Task StopVideo(bool showMessage = true)
    {
        if (_runner.Video == null || _videoStopping)
            return;
        _videoStopping = true;
        UpdateVideoStatus();
        VideoRecorder video = await _runner.StopVideo();
        _videoStopping = false;
        UpdateVideoStatus();
        if (video == null || !showMessage)
            return;
        if (video.Error != null)
            ShowMessage(Lang.T("Main.VideoRecording"), Lang.F("Main.VideoCouldNotFinishedN", video.Error.Message));
        else
            ShowMessage(Lang.T("Main.VideoRecording"), Lang.F("Main.VideoSavedN", video.Duration, video.Path));
    }

    /// <summary>The writing failed during the recording (disk full...).</summary>
    void OnVideoFailed(VideoRecorder video) => Dispatcher.UIThread.Post(() =>
    {
        UpdateVideoStatus();
        ShowMessage(Lang.T("Main.VideoRecording"), Lang.F("Main.VideoRecordingStoppedN", video.Error?.Message));
    });

    void UpdateVideoStatus()
    {
        VideoRecorder video = _runner.Video;
        bool on = video != null || _videoStopping;
        VideoStopButton.IsVisible = on;
        VideoItem.IsVisible = !on;
        VideoStopItem.IsVisible = on;
        VideoStopButton.IsEnabled = !_videoStopping;
        if (_videoStopping)
            VideoTime.Text = Lang.T("Main.Finishing");
        else if (video != null)
            VideoTime.Text = Lang.F("Main.VIDEO", video.Duration);
    }
}
