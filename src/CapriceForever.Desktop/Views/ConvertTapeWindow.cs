// Cassette > Convertir: a tape file (CDT / TZX, WAV or CSW) converted to another format.
// - WAV: 8 bits mono, at the rate chosen.
// - CDT: the data blocks of the CPC decoded (blocks &11 with the timings measured, the silences as pauses, the rest
//   in direct recording), or everything in direct recording (&15: any loader, protected tapes included).
// - CSW: the pulses, RLE.
// The source is by default the tape inserted; the destination its name with the new extension.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class ConvertTapeWindow : Window
{
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
    static readonly int[] Rates = [22050, 44100, 48000, 96000];

    readonly EmulatorRunner _runner;
    readonly TextBox _source = new() { MinWidth = 420 };
    readonly TextBox _destination = new() { MinWidth = 420 };
    readonly ComboBox _format = new() { ItemsSource = new[] { Lang.T("ConvertTape.WAVSound"), "CDT (TZX)", Lang.T("ConvertTape.CSWPulses") }, SelectedIndex = 0, MinWidth = 180 };
    readonly ComboBox _rate = new() { ItemsSource = Array.ConvertAll(Rates, r => $"{r} Hz"), SelectedIndex = 1, MinWidth = 140 };
    readonly ComboBox _method = new()
    {
        ItemsSource = new[]
        {
            Lang.T("ConvertTape.DataBlocks11RestAs"),
            Lang.T("ConvertTape.DirectRecordingOnly15"),
        },
        SelectedIndex = 0,
        MinWidth = 320,
    };
    readonly StackPanel _cdtOptions;
    readonly TextBlock _rateLabel = new() { VerticalAlignment = VerticalAlignment.Center, Width = 150 };
    readonly TextBlock _hint = new() { Foreground = Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 620 };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 620 };
    readonly Button _convert = new() { Content = Lang.T("ConvertTape.Convert"), MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
    string _autoDestination;        // destination made from the source (replaced when the source or the format changes)

    public ConvertTapeWindow(MainWindow main, EmulatorRunner runner, string tapePath)
    {
        _runner = runner;
        Title = Lang.T("ConvertTape.ConvertTape");
        Icon = main.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;

        Button browseSource = new() { Content = "..." };
        browseSource.Click += async (_, _) => await PickSource();
        Button browseDestination = new() { Content = "..." };
        browseDestination.Click += async (_, _) => await PickDestination();
        _source.TextChanged += (_, _) => UpdateDestination();
        _format.SelectionChanged += (_, _) =>
        {
            UpdateOptions();
            UpdateDestination();
        };
        _method.SelectionChanged += (_, _) => UpdateOptions();
        _convert.Click += async (_, _) => await Convert();

        _cdtOptions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { new TextBlock { Text = Lang.T("ConvertTape.Method"), VerticalAlignment = VerticalAlignment.Center, Width = 150 }, _method },
        };

        Control Row(string label, params Control[] c)
        {
            StackPanel p = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
            p.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Width = 150 });
            foreach (Control x in c)
                p.Children.Add(x);
            return p;
        }
        Button cancel = new() { Content = Lang.T("Mixer.Close"), MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children =
            {
                Row(Lang.T("ConvertTape.TapeConvert"), _source, browseSource),
                Row(Lang.T("ConvertTape.DestinationFormat"), _format),
                _cdtOptions,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _rateLabel, _rate } },
                _hint,
                Row(Lang.T("ConvertTape.DestinationFile"), _destination, browseDestination),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 6, 0, 0), Children = { _convert, cancel },
                },
                _status,
            },
        };

        if (tapePath != null && File.Exists(tapePath) && IsTape(tapePath))
            _source.Text = tapePath;
        UpdateOptions();
        UpdateDestination();
    }

    static bool IsTape(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cdt" or ".tzx" or ".wav" or ".csw";

    string TargetExtension => _format.SelectedIndex switch { 1 => ".cdt", 2 => ".csw", _ => ".wav" };

    // ------------------------------------------------------------------ test helpers
    public void SetForTest(string source, int format, int method, int rateIndex, string destination)
    {
        _source.Text = source;
        _format.SelectedIndex = format;
        _method.SelectedIndex = method;
        _rate.SelectedIndex = rateIndex;
        _destination.Text = destination;
    }
    public Task ConvertForTest() => Convert();
    public string StatusForTest => _status.Text;

    void UpdateOptions()
    {
        int f = _format.SelectedIndex;
        _cdtOptions.IsVisible = f == 1;
        _rateLabel.Text = f == 1 ? Lang.T("ConvertTape.DirectRecording") : Lang.T("ConvertTape.Frequency");     // CDT: rate of the &15 blocks
        _hint.Text = f switch
        {
            0 => Lang.T("ConvertTape.WAV8BitsMonoReadableAnyAudioSoftware"),
            1 when _method.SelectedIndex == 0 =>
                Lang.T("ConvertTape.DataBlocksCPCPilotToneSyncBytes")
                + Lang.T("ConvertTape.SilencesPausesWhatNotRecognized")
                + Lang.T("ConvertTape.ChosenFrequencyCompactFileAdvised"),
            1 => Lang.T("ConvertTape.EverythingKeptSampleSample15Works"),
            _ => Lang.T("ConvertTape.CSWDurationsLevelsCompressedRLE"),
        };
    }

    void UpdateDestination()
    {
        string src = _source.Text?.Trim();
        if (string.IsNullOrEmpty(src))
            return;
        string proposed = Path.ChangeExtension(src, TargetExtension);
        if (string.Equals(proposed, src, StringComparison.OrdinalIgnoreCase))
            proposed = Path.Combine(Path.GetDirectoryName(src) ?? "", Path.GetFileNameWithoutExtension(src) + "_converti" + TargetExtension);
        if (string.IsNullOrEmpty(_destination.Text) || _destination.Text == _autoDestination)
        {
            _destination.Text = proposed;
            _autoDestination = proposed;
        }
    }

    async Task PickSource()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("ConvertTape.TapeConvert2"),
            FileTypeFilter = new[] { new FilePickerFileType(Lang.T("ConvertTape.TapesCDTTZXWAVCSW")) { Patterns = new[] { "*.cdt", "*.tzx", "*.wav", "*.csw", "*.CDT", "*.TZX", "*.WAV", "*.CSW" } } },
        });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path != null)
            _source.Text = path;
    }

    async Task PickDestination()
    {
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("ConvertTape.DestinationFile2"),
            SuggestedFileName = Path.GetFileName(_destination.Text ?? Lang.T("Main.Tape") + TargetExtension),
            DefaultExtension = TargetExtension.TrimStart('.'),
            ShowOverwritePrompt = true,
        });
        string path = file?.LocalPath();
        if (path != null)
            _destination.Text = path;
    }

    async Task Convert()
    {
        string src = _source.Text?.Trim(), dst = _destination.Text?.Trim();
        if (string.IsNullOrEmpty(src) || !File.Exists(src))
        {
            _status.Text = Lang.T("ConvertTape.ChooseTapeConvert");
            return;
        }
        if (string.IsNullOrEmpty(dst))
        {
            _status.Text = Lang.T("ConvertTape.ChooseDestinationFile");
            return;
        }
        if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
        {
            _status.Text = Lang.T("ConvertTape.DestinationMustAnotherFileThan");
            return;
        }
        int format = _format.SelectedIndex, method = _method.SelectedIndex;
        int rate = Rates[Math.Max(0, _rate.SelectedIndex)];
        _convert.IsEnabled = false;
        _status.Text = Lang.T("ConvertTape.Converting");
        try
        {
            byte[] image = await File.ReadAllBytesAsync(src);
            string ext = Path.GetExtension(src).ToLowerInvariant();
            TapePulses pulses = ext switch
            {
                ".wav" => await Task.Run(() => TapeConverter.FromWav(image)),
                ".csw" => await Task.Run(() => TapeConverter.FromCsw(image)),
                // CDT / TZX: played by the engine (emulation thread, on a copy of the tape)
                _ => await _runner.InvokeAsync(m => m.CdtToPulses(image)),
            };
            if (pulses == null)
            {
                _status.Text = Lang.T("ConvertTape.NoMachineRunningReadCDTTape");
                return;
            }
            string result;
            byte[] output;
            switch (format)
            {
                case 1:
                    {
                        CdtConversion cdt = await Task.Run(() => TapeConverter.ToCdt(pulses, method == 1 ? CdtMethod.DirectRecording : CdtMethod.DataBlocks,
                        rate, Lang.F("ConvertTape.ConvertedCapriceForeverNET", Path.GetFileName(src))));
                        output = cdt.File;
                        result = method == 1
                            ? Lang.F("ConvertTape.DirectRecordingBlockS", cdt.DirectBlocks)
                            : Lang.F("ConvertTape.DataBlocksPausesDirectRecordingS", cdt.DataBlocks, cdt.Pauses, cdt.DirectBlocks);
                        break;
                    }
                case 2:
                    output = await Task.Run(() => TapeConverter.ToCsw(pulses, rate));
                    result = $"{rate} Hz";
                    break;
                default:
                    output = await Task.Run(() => TapeConverter.ToWav(pulses, rate));
                    result = Lang.F("ConvertTape.Hz8BitsMono", rate);
                    break;
            }
            await File.WriteAllBytesAsync(dst, output);
            double d = pulses.Duration;
            _status.Text = Lang.F("ConvertTape.WrittenKBMinS", Path.GetFileName(dst), output.Length / 1024, (int)d / 60, (int)d % 60, result);
        }
        catch (Exception ex)
        {
            _status.Text = Lang.T("ConvertTape.CannotConvert") + ex.Message;
        }
        finally
        {
            _convert.IsEnabled = true;
        }
    }
}
