// Son > Mixage: a volume bar for each sound source of the emulator. The changes are heard at once and kept.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Audio;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class MixerWindow : Window
{
    readonly EmulatorRunner _runner;
    readonly AppSettings _settings;
    readonly Slider[] _sliders = new Slider[6];
    ComboBox _output;

    /// <summary>For the tests: the choices of the audio output.</summary>
    public System.Collections.Generic.IReadOnlyList<string> OutputsForTest => (System.Collections.Generic.IReadOnlyList<string>)_output.ItemsSource;
    public int OutputIndexForTest { get => _output.SelectedIndex; set => _output.SelectedIndex = value; }

    // source, name, explanation, setting (get / set)
    (SoundSource? Source, string Name, string Detail, Func<int> Get, Action<int> Set)[] Rows => new (SoundSource?, string, string, Func<int>, Action<int>)[]
    {
        (SoundSource.Speaker, "Speaker", "Le PSG AY-3-8912 : musique, bruitages, bips (et le DMA du CPC+)", () => _settings.MixSpeaker, v => _settings.MixSpeaker = v),
        (SoundSource.Drive, "Lecteur", "Bruits du lecteur de disquette : moteur et tête (se coupe aussi par le menu Son)", () => _settings.MixFloppy, v => _settings.MixFloppy = v),
        (SoundSource.Tape, "Cassette", "Le son du chargement des cassettes et le clac du relais du moteur", () => _settings.MixTape, v => _settings.MixTape = v),
        (SoundSource.Speech, "Speech", "Synthèse vocale (Techni-Musique, dk'tronics, SSA-1)", () => _settings.MixSpeech, v => _settings.MixSpeech = v),
        (SoundSource.Digiblaster, "Digiblaster", "Échantillons sur le port imprimante", () => _settings.MixDigiblaster, v => _settings.MixDigiblaster = v),
        (SoundSource.PlayCity, "PlayCity", "Les deux PSG de la carte PlayCity", () => _settings.MixPlayCity, v => _settings.MixPlayCity = v),
    };

    public MixerWindow(MainWindow main, EmulatorRunner runner, AppSettings settings)
    {
        _runner = runner;
        _settings = settings;
        Title = "Mixage";
        Icon = main.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,280,Auto"), ColumnSpacing = 12, RowSpacing = 2 };
        var rows = Rows;
        for (int i = 0; i < rows.Length; i++)
        {
            var (source, name, detail, get, set) = rows[i];
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = name, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var value = new TextBlock { Width = 50, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider
            {
                Minimum = 0, Maximum = 200, TickFrequency = 10, IsSnapToTickEnabled = true, TickPlacement = TickPlacement.BottomRight,
                SmallChange = 10, LargeChange = 50, Value = get(), IsEnabled = source != null, VerticalAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(slider, "0 % : coupé, 100 % : niveau d'origine, 200 % : deux fois plus fort");
            var info = new TextBlock { Text = detail, FontSize = 11, Opacity = 0.65, Margin = new Thickness(0, 0, 0, 6) };
            void Show() => value.Text = $"{(int)slider.Value} %";
            Show();
            slider.PropertyChanged += (_, e) =>
            {
                if (e.Property != RangeBase.ValueProperty) return;
                Show();
                int v = (int)slider.Value;
                set(v);
                if (source is SoundSource s) _runner.Post(m => m.SetVolume(s, Volume(s, v, _settings)));
            };
            _sliders[i] = slider;
            Grid.SetRow(label, i * 2); Grid.SetRow(slider, i * 2); Grid.SetRow(value, i * 2);
            Grid.SetColumn(slider, 1); Grid.SetColumn(value, 2);
            Grid.SetRow(info, i * 2 + 1); Grid.SetColumn(info, 1); Grid.SetColumnSpan(info, 2);
            if (source == null) { label.Opacity = 0.5; value.Opacity = 0.5; }
            grid.Children.Add(label);
            grid.Children.Add(slider);
            grid.Children.Add(value);
            grid.Children.Add(info);
        }

        // audio output: the devices of the system (OpenAL Soft), the one in use selected
        var (devices, systemDefault) = OpenALAudioOutput.ListDevices();
        string defaultLabel = "Sortie par défaut du système" + (string.IsNullOrEmpty(systemDefault) ? "" : $" ({systemDefault})");
        var items = new System.Collections.Generic.List<string> { defaultLabel };
        items.AddRange(devices);
        string chosen = _settings.AudioDevice;
        if (!string.IsNullOrEmpty(chosen) && !devices.Contains(chosen)) items.Add(chosen + " (absent)");
        var output = new ComboBox { ItemsSource = items, HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = 520 };
        output.SelectedIndex = string.IsNullOrEmpty(chosen) ? 0 : Math.Max(0, items.FindIndex(i => i == chosen || i == chosen + " (absent)"));
        output.IsEnabled = devices.Count > 0;
        output.SelectionChanged += (_, _) =>
        {
            int i = output.SelectedIndex;
            if (i < 0) return;
            string device = i == 0 ? null : items[i].EndsWith(" (absent)") ? chosen : items[i];
            if (device == _settings.AudioDevice) return;
            _settings.AudioDevice = device;
            _runner.SetAudioDevice(device);
        };
        var outputRow = new DockPanel
        {
            Children =
            {
                Dock(new TextBlock { Text = "Sortie audio", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }),
                output,
            },
        };
        _output = output;

        var reset = new Button { Content = "Tout à 100 %" };
        reset.Click += (_, _) => { foreach (var s in _sliders) s.Value = 100; };
        var close = new Button { Content = "Fermer", IsDefault = true };
        close.Click += (_, _) => Close();
        Closed += (_, _) => _settings.Save();
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children =
            {
                outputRow,
                grid,
                new TextBlock { Text = "L'amplification générale (menu Son) s'applique en plus.", FontSize = 11, Opacity = 0.65 },
                new DockPanel { Children = { Dock(reset), new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { close } } } },
            },
        };
    }

    static Control Dock(Control c) { DockPanel.SetDock(c, Avalonia.Controls.Dock.Left); return c; }

    /// <summary>Applies the volumes of the settings to a machine (new machine, start).</summary>
    public static void Apply(CpcMachine m, AppSettings s)
    {
        m.SetVolume(SoundSource.Speaker, s.MixSpeaker / 100f);
        m.SetVolume(SoundSource.Tape, s.MixTape / 100f);
        m.SetVolume(SoundSource.Speech, s.MixSpeech / 100f);
        m.SetVolume(SoundSource.Digiblaster, s.MixDigiblaster / 100f);
        m.SetVolume(SoundSource.PlayCity, s.MixPlayCity / 100f);
        m.SetVolume(SoundSource.Drive, Volume(SoundSource.Drive, s.MixFloppy, s));
    }

    /// <summary>Volume of a source (0 to 2): the disk drive is silent when its sound is off (menu Son).</summary>
    public static float Volume(SoundSource source, int percent, AppSettings s) =>
        source == SoundSource.Drive && !s.DriveSound ? 0f : percent / 100f;

    /// <summary>For the tests: moves a bar (0 Speaker ... 5 PlayCity).</summary>
    public void SetForTest(int row, int percent) => _sliders[row].Value = percent;
}
