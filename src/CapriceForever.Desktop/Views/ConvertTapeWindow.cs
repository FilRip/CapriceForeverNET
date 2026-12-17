// Cassette > Convertir: a tape file (CDT / TZX, WAV or CSW) converted to another format.
// - WAV: 8 bits mono, at the rate chosen.
// - CDT: the data blocks of the CPC decoded (blocks &11 with the timings measured, the silences as pauses, the rest
//   in direct recording), or everything in direct recording (&15: any loader, protected tapes included).
// - CSW: the pulses, RLE.
// The source is by default the tape inserted; the destination its name with the new extension.
using System;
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
    static readonly int[] Rates = { 22050, 44100, 48000, 96000 };

    readonly EmulatorRunner _runner;
    readonly TextBox _source = new() { MinWidth = 420 };
    readonly TextBox _destination = new() { MinWidth = 420 };
    readonly ComboBox _format = new() { ItemsSource = new[] { "WAV (son)", "CDT (TZX)", "CSW (impulsions)" }, SelectedIndex = 0, MinWidth = 180 };
    readonly ComboBox _rate = new() { ItemsSource = Array.ConvertAll(Rates, r => $"{r} Hz"), SelectedIndex = 1, MinWidth = 140 };
    readonly ComboBox _method = new()
    {
        ItemsSource = new[]
        {
            "Blocs de données (&11), le reste tel quel",
            "Enregistrement direct seulement (&15)",
        },
        SelectedIndex = 0, MinWidth = 320,
    };
    readonly StackPanel _cdtOptions;
    readonly TextBlock _rateLabel = new() { VerticalAlignment = VerticalAlignment.Center, Width = 150 };
    readonly TextBlock _hint = new() { Foreground = Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 620 };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 620 };
    readonly Button _convert = new() { Content = "Convertir", MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
    string _autoDestination;        // destination made from the source (replaced when the source or the format changes)

    public ConvertTapeWindow(MainWindow main, EmulatorRunner runner, string tapePath)
    {
        _runner = runner;
        Title = "Convertir une cassette";
        Icon = main.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;

        var browseSource = new Button { Content = "..." };
        browseSource.Click += async (_, _) => await PickSource();
        var browseDestination = new Button { Content = "..." };
        browseDestination.Click += async (_, _) => await PickDestination();
        _source.TextChanged += (_, _) => UpdateDestination();
        _format.SelectionChanged += (_, _) => { UpdateOptions(); UpdateDestination(); };
        _method.SelectionChanged += (_, _) => UpdateOptions();
        _convert.Click += async (_, _) => await Convert();

        _cdtOptions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = "Méthode :", VerticalAlignment = VerticalAlignment.Center, Width = 150 }, _method },
        };

        Control Row(string label, params Control[] c)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            p.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Width = 150 });
            foreach (var x in c) p.Children.Add(x);
            return p;
        }
        var cancel = new Button { Content = "Fermer", MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 10,
            Children =
            {
                Row("Cassette à convertir :", _source, browseSource),
                Row("Format de destination :", _format),
                _cdtOptions,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _rateLabel, _rate } },
                _hint,
                Row("Fichier de destination :", _destination, browseDestination),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 6, 0, 0), Children = { _convert, cancel },
                },
                _status,
            },
        };

        if (tapePath != null && File.Exists(tapePath) && IsTape(tapePath)) _source.Text = tapePath;
        UpdateOptions();
        UpdateDestination();
    }

    static bool IsTape(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cdt" or ".tzx" or ".wav" or ".csw";

    string TargetExtension => _format.SelectedIndex switch { 1 => ".cdt", 2 => ".csw", _ => ".wav" };

    // ------------------------------------------------------------------ test helpers
    public void SetForTest(string source, int format, int method, int rateIndex, string destination)
    {
        _source.Text = source; _format.SelectedIndex = format; _method.SelectedIndex = method; _rate.SelectedIndex = rateIndex;
        _destination.Text = destination;
    }
    public Task ConvertForTest() => Convert();
    public string StatusForTest => _status.Text;

    void UpdateOptions()
    {
        int f = _format.SelectedIndex;
        _cdtOptions.IsVisible = f == 1;
        _rateLabel.Text = f == 1 ? "Enregistrement direct :" : "Fréquence :";     // CDT: rate of the &15 blocks
        _hint.Text = f switch
        {
            0 => "WAV 8 bits mono : lisible par tout logiciel audio, et par un vrai CPC (lecteur branché sur la sortie son).",
            1 when _method.SelectedIndex == 0 =>
                "Les blocs de données du CPC (son pilote, synchro, octets) deviennent des blocs turbo &11 avec les durées mesurées, "
                + "les silences des pauses ; ce qui n'est pas reconnu (chargeur spécial, bruit) reste en enregistrement direct &15, "
                + "à la fréquence choisie. Fichier compact, conseillé pour les cassettes du firmware.",
            1 => "Tout est gardé échantillon par échantillon (&15) : marche avec n'importe quel chargeur protégé, fichier plus gros.",
            _ => "CSW : les durées des niveaux, compressées (RLE). Format de Caprice Forever et de nombreux émulateurs.",
        };
    }

    void UpdateDestination()
    {
        string src = _source.Text?.Trim();
        if (string.IsNullOrEmpty(src)) return;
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
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Cassette à convertir",
            FileTypeFilter = new[] { new FilePickerFileType("Cassettes (CDT, TZX, WAV, CSW)") { Patterns = new[] { "*.cdt", "*.tzx", "*.wav", "*.csw", "*.CDT", "*.TZX", "*.WAV", "*.CSW" } } },
        });
        string path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path != null) _source.Text = path;
    }

    async Task PickDestination()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Fichier de destination",
            SuggestedFileName = Path.GetFileName(_destination.Text ?? "cassette" + TargetExtension),
            DefaultExtension = TargetExtension.TrimStart('.'),
            ShowOverwritePrompt = true,
        });
        string path = file?.TryGetLocalPath();
        if (path != null) _destination.Text = path;
    }

    async Task Convert()
    {
        string src = _source.Text?.Trim(), dst = _destination.Text?.Trim();
        if (string.IsNullOrEmpty(src) || !File.Exists(src)) { _status.Text = "Choisissez la cassette à convertir."; return; }
        if (string.IsNullOrEmpty(dst)) { _status.Text = "Choisissez le fichier de destination."; return; }
        if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
        { _status.Text = "La destination doit être un autre fichier que la cassette d'origine."; return; }
        int format = _format.SelectedIndex, method = _method.SelectedIndex;
        int rate = Rates[Math.Max(0, _rate.SelectedIndex)];
        _convert.IsEnabled = false;
        _status.Text = "Conversion...";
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
            if (pulses == null) { _status.Text = "Pas de machine en marche pour lire la cassette CDT."; return; }
            string result;
            byte[] output;
            switch (format)
            {
                case 1:
                {
                    var cdt = await Task.Run(() => TapeConverter.ToCdt(pulses, method == 1 ? CdtMethod.DirectRecording : CdtMethod.DataBlocks,
                        rate, $"{Path.GetFileName(src)} - converti par Caprice Forever .NET"));
                    output = cdt.File;
                    result = method == 1
                        ? $"{cdt.DirectBlocks} bloc(s) d'enregistrement direct"
                        : $"{cdt.DataBlocks} blocs de données, {cdt.Pauses} pauses, {cdt.DirectBlocks} enregistrement(s) direct(s)";
                    break;
                }
                case 2: output = await Task.Run(() => TapeConverter.ToCsw(pulses, rate)); result = $"{rate} Hz"; break;
                default: output = await Task.Run(() => TapeConverter.ToWav(pulses, rate)); result = $"{rate} Hz, 8 bits mono"; break;
            }
            await File.WriteAllBytesAsync(dst, output);
            double d = pulses.Duration;
            _status.Text = $"Écrit : {Path.GetFileName(dst)} ({output.Length / 1024} Ko, {(int)d / 60:00} mn {(int)d % 60:00} s) : {result}.";
        }
        catch (Exception ex) { _status.Text = "Conversion impossible : " + ex.Message; }
        finally { _convert.IsEnabled = true; }
    }
}
