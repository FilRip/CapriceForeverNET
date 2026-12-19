// Application preferences: folders of the ROMs and of the snapshots (quick saves), faster loading, theme of the
// interface (its colours, the themes of the Themes folder: AppTheme.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace CapriceForever.Desktop.Views;

public sealed class PreferencesWindow : Window
{
    readonly TextBox _roms = new();
    readonly TextBox _snapshots = new();
    readonly string _defaultSnapshots;
    readonly CheckBox _turboDisk = new() { Content = Lang.T("Preferences.MaximumSpeedDuringDiskAccesses") };
    readonly CheckBox _turboTape = new() { Content = Lang.T("Preferences.MaximumSpeedWhileTapeLoading") };

    public bool Accepted { get; private set; }
    public string RomsDirectory { get; private set; }
    /// <summary>Null = default folder ("Snap" next to the executable).</summary>
    public string SnapshotsDirectory { get; private set; }
    public bool AutoTurboDisk { get; private set; }
    public bool AutoTurboTape { get; private set; }
    /// <summary>OK: the theme chosen (its colours, perhaps not saved).</summary>
    public AppTheme ChosenTheme { get; private set; }

    readonly AppTheme _startTheme;
    AppTheme _theme;
    readonly ComboBox _themes = new() { MinWidth = 220 };
    readonly Dictionary<string, (Border Swatch, TextBlock Text)> _swatches = new();
    readonly CheckBox _systemAccent = new() { Content = Lang.T("Preferences.ThemeSystemAccent") };
    readonly TextBox _saveName = new() { MinWidth = 220 };
    readonly TextBlock _themeStatus = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8 };
    bool _loadingTheme;

    public PreferencesWindow(string roms, string snapshots, string defaultSnapshots, bool turboDisk, bool turboTape, AppTheme theme)
    {
        _startTheme = (theme ?? AppTheme.Default).Clone();
        _theme = _startTheme.Clone();
        _turboDisk.IsChecked = turboDisk;
        _turboTape.IsChecked = turboTape;
        _defaultSnapshots = defaultSnapshots;
        Title = Lang.T("Preferences.Preferences");
        Width = 680;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _roms.Text = roms ?? "";
        _snapshots.Text = string.IsNullOrWhiteSpace(snapshots) ? defaultSnapshots : snapshots;

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        AddRow(grid, 0, Lang.T("Preferences.ROMsFolder"), _roms, null);
        AddRow(grid, 1, Lang.T("Preferences.SnapshotsFolder"), _snapshots, defaultSnapshots);
        var help = new TextBlock
        {
            Text = Lang.T("Preferences.QuickSavesF3SaveShiftF3ReloadAreKept") +
                   Lang.T("Preferences.NamedAfterCurrentGameDefaultSnap"),
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8, Margin = new Thickness(0, 6, 0, 0),
        };
        Grid.SetRow(help, 2);
        Grid.SetColumnSpan(help, 4);
        grid.Children.Add(help);

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => Accept();
        void Accept()
        {
            RomsDirectory = string.IsNullOrWhiteSpace(_roms.Text) ? null : _roms.Text.Trim();
            string snap = _snapshots.Text?.Trim();
            SnapshotsDirectory = string.IsNullOrEmpty(snap) || PathEquals(snap, _defaultSnapshots) ? null : snap;
            AutoTurboDisk = _turboDisk.IsChecked == true;
            AutoTurboTape = _turboTape.IsChecked == true;
            ChosenTheme = _theme.Clone();
            Accepted = true;
            Close();
        }
        _accept = Accept;
        cancel.Click += (_, _) => Close();
        // cancelled (or closed): the colours of before
        Closed += (_, _) => { if (!Accepted) _startTheme.Apply(); };

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                grid,
                new TextBlock { Text = Lang.T("Preferences.FasterLoading"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) },
                _turboDisk,
                _turboTape,
                new TextBlock
                {
                    Text = Lang.T("Preferences.EmulatorGoesMaximumSpeedItselfLikeF9") +
                           Lang.T("Preferences.TapePlayingThenComesBack100SoundOff") +
                           Lang.T("Preferences.OriginalCapriceForever"),
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                },
                new TextBlock { Text = Lang.T("Preferences.Theme"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) },
                ThemePanel(),
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
            },
        };
    }

    // ------------------------------------------------------------------ theme
    Control ThemePanel()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto"), RowSpacing = 6 };
        void Put(Control c, int row, int col, int span = 1)
        {
            Grid.SetRow(c, row); Grid.SetColumn(c, col); Grid.SetColumnSpan(c, span);
            grid.Children.Add(c);
        }
        TextBlock Label(string key) => new() { Text = Lang.T(key), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };

        // the themes of the folder; another one chosen: its colours
        var reload = new Button { Content = Lang.T("Preferences.ThemeReload") };
        ToolTip.SetTip(reload, Lang.T("Preferences.ThemeReloadTip"));
        reload.Click += (_, _) => ReloadThemes(true);
        _themes.SelectionChanged += (_, _) =>
        {
            if (_loadingTheme || _themes.SelectedItem is not string name) return;
            ChooseTheme(AppTheme.Load(name));
        };
        Put(Label("Preferences.ThemeName"), 0, 0);
        Put(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _themes, reload } }, 0, 1, 2);

        Put(Label("Preferences.ThemeBackground"), 1, 0);
        Put(SwatchButton("Background"), 1, 1);
        Put(Label("Preferences.ThemeControls"), 2, 0);
        Put(SwatchButton("Controls"), 2, 1);
        Put(Label("Preferences.ThemeText"), 3, 0);
        Put(SwatchButton("Text"), 3, 1);
        Put(Label("Preferences.ThemeAccent"), 4, 0);
        Put(SwatchButton("Accent"), 4, 1);
        _systemAccent.Margin = new Thickness(12, 0, 0, 0);
        _systemAccent.IsCheckedChanged += (_, _) =>
        {
            if (_loadingTheme) return;
            if (_systemAccent.IsChecked == true) _theme.Accent = null;
            else _theme.Accent ??= SystemAccent();
            Changed();
        };
        Put(_systemAccent, 4, 2);

        // saved as a theme of the folder
        var save = new Button { Content = Lang.T("Preferences.ThemeSave") };
        save.Click += (_, _) => SaveTheme();
        Put(Label("Preferences.ThemeSaveAs"), 5, 0);
        Put(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _saveName, save } }, 5, 1, 2);

        ReloadThemes(false);
        ShowTheme();
        return new StackPanel
        {
            Spacing = 6,
            Children =
            {
                grid,
                _themeStatus,
                new TextBlock
                {
                    Text = Lang.F("Preferences.ThemeHelp", AppTheme.Folder),
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                },
            },
        };
    }

    Button SwatchButton(string which)
    {
        var swatch = new Border { Width = 34, Height = 18, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) };
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("monospace") };
        _swatches[which] = (swatch, text);
        var b = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { swatch, text } }, MinWidth = 140 };
        b.Click += async (_, _) =>
        {
            Color now = which switch
            {
                "Background" => _theme.Background, "Controls" => _theme.Controls, "Text" => _theme.Text,
                _ => _theme.Accent ?? SystemAccent(),
            };
            string title = Lang.T(which switch
            {
                "Background" => "Preferences.ThemeBackground", "Controls" => "Preferences.ThemeControls",
                "Text" => "Preferences.ThemeText", _ => "Preferences.ThemeAccent",
            });
            var dlg = new ColorPickWindow(title, now) { Icon = Icon };
            await dlg.ShowDialog(this);
            if (dlg.Result is not Color c) return;
            switch (which)
            {
                case "Background": _theme.Background = c; break;
                case "Controls": _theme.Controls = c; break;
                case "Text": _theme.Text = c; break;
                default: _theme.Accent = c; break;
            }
            Changed();
        };
        return b;
    }

    /// <summary>The accent colour of the system (that of the palette when the theme has none).</summary>
    static Color SystemAccent()
    {
        // that of the platform (the resource keeps the last accent of a theme)
        try
        {
            var values = Application.Current?.PlatformSettings?.GetColorValues();
            if (values != null && values.AccentColor1.A != 0) return values.AccentColor1;
        }
        catch (Exception) { }
        return Color.FromRgb(0x00, 0x78, 0xD7);
    }

    void ReloadThemes(bool reloadColours)
    {
        _loadingTheme = true;
        var names = AppTheme.List();
        if (!names.Contains(_theme.Name, StringComparer.OrdinalIgnoreCase)) names.Add(_theme.Name);
        _themes.ItemsSource = names;
        _themes.SelectedItem = names.Find(n => n.Equals(_theme.Name, StringComparison.OrdinalIgnoreCase));
        _loadingTheme = false;
        if (reloadColours)
        {
            ChooseTheme(AppTheme.Load(_theme.Name));
            _themeStatus.Text = Lang.F("Preferences.ThemeReloaded", _theme.Name);
        }
    }

    void ChooseTheme(AppTheme t)
    {
        _theme = t;
        _themeStatus.Text = "";
        ShowTheme();
        _theme.Apply();
    }

    /// <summary>A colour changed: shown, the interface takes it at once (cancel: the colours of before).</summary>
    void Changed()
    {
        _themeStatus.Text = Lang.F("Preferences.ThemeModified", _theme.Name);
        ShowTheme();
        _theme.Apply();
    }

    void ShowTheme()
    {
        _loadingTheme = true;
        void Show(string which, Color c, string text)
        {
            var (swatch, t) = _swatches[which];
            swatch.Background = new SolidColorBrush(c);
            t.Text = text;
        }
        Show("Background", _theme.Background, AppTheme.Hex(_theme.Background));
        Show("Controls", _theme.Controls, AppTheme.Hex(_theme.Controls));
        Show("Text", _theme.Text, AppTheme.Hex(_theme.Text));
        Show("Accent", _theme.Accent ?? SystemAccent(), _theme.Accent is Color a ? AppTheme.Hex(a) : Lang.T("Preferences.ThemeSystem"));
        _systemAccent.IsChecked = _theme.Accent == null;
        if (!_saveName.IsFocused) _saveName.Text = _theme.Name == AppTheme.DefaultName ? "" : _theme.Name;
        _loadingTheme = false;
    }

    void SaveTheme()
    {
        string name = AppTheme.CleanName(_saveName.Text);
        if (name.Length == 0) { _themeStatus.Text = Lang.T("Preferences.ThemeNoName"); return; }
        if (name.Equals(AppTheme.DefaultName, StringComparison.OrdinalIgnoreCase))
        {
            _themeStatus.Text = Lang.F("Preferences.ThemeNotDefault", AppTheme.DefaultName);
            return;
        }
        bool existed = File.Exists(Path.Combine(AppTheme.Folder, name + ".ini"));
        _theme.Name = name;
        string error = _theme.Save();
        if (error != null) { _themeStatus.Text = error; return; }
        _saveName.Text = name;
        ReloadThemes(false);
        _themeStatus.Text = Lang.F(existed ? "Preferences.ThemeReplaced" : "Preferences.ThemeSaved", name);
    }

    // ------------------------------------------------------------------ tests
    public void ChooseThemeForTest(string name) => _themes.SelectedItem = name;
    public void SetColourForTest(string which, Color c)
    {
        switch (which)
        {
            case "Background": _theme.Background = c; break;
            case "Controls": _theme.Controls = c; break;
            case "Text": _theme.Text = c; break;
            default: _theme.Accent = c; break;
        }
        Changed();
    }
    public void SaveThemeForTest(string name) { _saveName.Text = name; SaveTheme(); }
    public string ThemeStatusForTest => _themeStatus.Text;
    public void OkForTest() => _accept();
    readonly Action _accept;

    static bool PathEquals(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            System.StringComparison.OrdinalIgnoreCase);

    void AddRow(Grid g, int row, string label, TextBox box, string defaultValue)
    {
        var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        var browse = new Button { Content = "...", Margin = new Thickness(4, 2, 0, 2) };
        var def = new Button { Content = Lang.T("Preferences.Default"), Margin = new Thickness(4, 2, 0, 2), IsVisible = defaultValue != null };
        browse.Click += async (_, _) =>
        {
            var p = await PickFolder(label, box.Text);
            if (p != null) box.Text = p;
        };
        def.Click += (_, _) => box.Text = defaultValue;
        box.Margin = new Thickness(0, 2);
        Grid.SetRow(t, row); Grid.SetRow(box, row); Grid.SetRow(browse, row); Grid.SetRow(def, row);
        Grid.SetColumn(box, 1); Grid.SetColumn(browse, 2); Grid.SetColumn(def, 3);
        g.Children.Add(t); g.Children.Add(box); g.Children.Add(browse); g.Children.Add(def);
    }

    async Task<string> PickFolder(string title, string current)
    {
        var start = !string.IsNullOrWhiteSpace(current) && Directory.Exists(current) ? await StorageProvider.TryGetFolderFromPathAsync(current) : null;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, SuggestedStartLocation = start });
        return folders.FirstOrDefault()?.LocalPath();
    }
}
