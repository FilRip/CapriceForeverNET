// Application preferences: folders of the ROMs, of the profiles of the machines (.ini) and of the snapshots (quick saves), faster loading, theme of the
// interface (its colours, the themes of the Themes folder: AppTheme.cs), the heat of the code coverage of the Z80
// debugger (the shares of the time from which a line is ▒, ▓, █).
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
    readonly TextBox _profiles = new();
    readonly string _defaultProfiles;
    readonly string _defaultSnapshots;
    readonly CheckBox _turboDisk = new() { Content = Lang.T("Preferences.MaximumSpeedDuringDiskAccesses") };
    readonly CheckBox _turboTape = new() { Content = Lang.T("Preferences.MaximumSpeedWhileTapeLoading") };


    public bool Accepted { get; private set; }
    public string RomsDirectory { get; private set; }
    /// <summary>Null = default folder ("Settings" next to the program, or next to the ROMs folder).</summary>
    public string ProfilesDirectory { get; private set; }
    /// <summary>Null = default folder ("Snap" next to the executable).</summary>
    public string SnapshotsDirectory { get; private set; }
    public bool AutoTurboDisk { get; private set; }
    public bool AutoTurboTape { get; private set; }
    /// <summary>OK: the theme chosen (its colours, perhaps not saved).</summary>
    public AppTheme ChosenTheme { get; private set; }
    /// <summary>OK: the shares of the time (%) of ▒ ▓ █ in the disassembly (in increasing order).</summary>
    public (double Warm, double Hot, double Hottest) HeatLevels { get; private set; }

    readonly NumericUpDown _heatWarm = HeatBox();
    readonly NumericUpDown _heatHot = HeatBox();
    readonly NumericUpDown _heatHottest = HeatBox();

    readonly AppTheme _startTheme;
    AppTheme _theme;
    readonly ComboBox _themes = new() { MinWidth = 220 };
    readonly Dictionary<string, (Border Swatch, TextBlock Text)> _swatches = [];
    /// <summary>"Couleur accent" of each colour.</summary>
    readonly Dictionary<string, CheckBox> _system = [];
    readonly TextBox _saveName = new() { MinWidth = 220 };
    readonly TextBlock _themeStatus = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8 };
    bool _loadingTheme;

    public PreferencesWindow(string roms, string profiles, string defaultProfiles, string snapshots, string defaultSnapshots, bool turboDisk, bool turboTape, AppTheme theme,
        (double Warm, double Hot, double Hottest) heat)
    {
        _heatWarm.Value = (decimal)heat.Warm;
        _heatHot.Value = (decimal)heat.Hot;
        _heatHottest.Value = (decimal)heat.Hottest;
        _startTheme = (theme ?? AppTheme.Default).Clone();
        _theme = _startTheme.Clone();
        _turboDisk.IsChecked = turboDisk;
        _turboTape.IsChecked = turboTape;
        _defaultSnapshots = defaultSnapshots;
        _defaultProfiles = defaultProfiles;
        _profiles.Text = profiles ?? "";
        Title = Lang.T("Preferences.Preferences");
        Width = 680;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _roms.Text = roms ?? "";
        _snapshots.Text = string.IsNullOrWhiteSpace(snapshots) ? defaultSnapshots : snapshots;

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto") };
        AddRow(grid, 0, Lang.T("Preferences.ROMsFolder"), _roms, null);
        // the profiles of the machines (.ini: model, ROMs, expansion cards...), by default "Settings" next to the program
        AddRow(grid, 1, Lang.T("Preferences.ProfilesFolder"), _profiles, defaultProfiles ?? "");
        TextBlock profilesHelp = new()
        {
            Text = Lang.T("Preferences.ProfilesFolderHelp"),
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 6),
        };
        Grid.SetRow(profilesHelp, 2);
        Grid.SetColumnSpan(profilesHelp, 4);
        grid.Children.Add(profilesHelp);
        AddRow(grid, 3, Lang.T("Preferences.SnapshotsFolder"), _snapshots, defaultSnapshots);
        TextBlock help = new()
        {
            Text = Lang.T("Preferences.QuickSavesF3SaveShiftF3ReloadAreKept") +
                   Lang.T("Preferences.NamedAfterCurrentGameDefaultSnap"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.8,
            Margin = new Thickness(0, 6, 0, 0),
        };
        Grid.SetRow(help, 4);
        Grid.SetColumnSpan(help, 4);
        grid.Children.Add(help);

        Button ok = new() { Content = "OK", IsDefault = true, MinWidth = 90 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => Accept();
        void Accept()
        {
            RomsDirectory = string.IsNullOrWhiteSpace(_roms.Text) ? null : _roms.Text.Trim();
            string snap = _snapshots.Text?.Trim();
            SnapshotsDirectory = string.IsNullOrEmpty(snap) || PathEquals(snap, _defaultSnapshots) ? null : snap;
            string profilesDir = _profiles.Text?.Trim();
            ProfilesDirectory = string.IsNullOrEmpty(profilesDir) || (_defaultProfiles != null && PathEquals(profilesDir, _defaultProfiles)) ? null : profilesDir;
            AutoTurboDisk = _turboDisk.IsChecked == true;
            AutoTurboTape = _turboTape.IsChecked == true;
            ChosenTheme = _theme.Clone();
            double[] levels = [(double)(_heatWarm.Value ?? 0), (double)(_heatHot.Value ?? 0), (double)(_heatHottest.Value ?? 0)];
            Array.Sort(levels);
            HeatLevels = (levels[0], levels[1], levels[2]);
            Accepted = true;
            Close();
        }
        _accept = Accept;
        cancel.Click += (_, _) => Close();
        // cancelled (or closed): the colours of before
        Closed += (_, _) =>
        {
            if (!Accepted)
                _startTheme.Apply();
        };

        // the preferences in a scrolling area (a small screen), OK and Annuler always under it
        StackPanel content = new()
        {
            Margin = new Thickness(16, 16, 16, 0),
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
                new TextBlock { Text = Lang.T("Preferences.Heat"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) },
                HeatPanel(),
            },
        };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(16, 12, 16, 16), Children = { ok, cancel } };
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel { Children = { buttons, new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } } };
#if !MOBILE
        // no taller than the screen (its working area: without the task bar)
        Opened += (_, _) =>
        {
            if (Screens.ScreenFromWindow(this) is { } screen)
                MaxHeight = screen.WorkingArea.Height / screen.Scaling - 40;
        };
#endif
    }

    // ------------------------------------------------------------------ heat of the code coverage
    static NumericUpDown HeatBox() => new()
    {
        Minimum = 0, Maximum = 100, Increment = 0.01m, FormatString = "0.###", Width = 115, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>The three shares of the time, each after its character in its colour (those of the disassembly).</summary>
    Control HeatPanel()
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        void Add(char c, IBrush brush, NumericUpDown box, bool first)
        {
            row.Children.Add(new TextBlock
            {
                Text = c.ToString(), Foreground = brush, FontFamily = new FontFamily("monospace"), FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(first ? 0 : 18, 0, 0, 0),
            });
            row.Children.Add(new TextBlock { Text = Lang.T("Preferences.HeatFrom"), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(box);
            row.Children.Add(new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center });
        }
        Add('▒', DebuggerWindow.HeatWarm, _heatWarm, true);
        Add('▓', DebuggerWindow.HeatHot, _heatHot, false);
        Add('█', DebuggerWindow.HeatHottest, _heatHottest, false);
        return new StackPanel
        {
            Spacing = 6,
            Children =
            {
                row,
                new TextBlock { Text = Lang.T("Preferences.HeatHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8 },
            },
        };
    }

    public void SetProfilesFolderForTest(string folder) => _profiles.Text = folder;

    public void SetHeatForTest(double warm, double hot, double hottest)
    {
        _heatWarm.Value = (decimal)warm;
        _heatHot.Value = (decimal)hot;
        _heatHottest.Value = (decimal)hottest;
    }

    // ------------------------------------------------------------------ theme
    Control ThemePanel()
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto"), RowSpacing = 6 };
        void Put(Control c, int row, int col, int span = 1)
        {
            Grid.SetRow(c, row);
            Grid.SetColumn(c, col);
            Grid.SetColumnSpan(c, span);
            grid.Children.Add(c);
        }
        TextBlock Label(string key) => new()
        {
            Text = Lang.T(key),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };

        // the themes of the folder; another one chosen: its colours
        Button reload = new() { Content = Lang.T("Preferences.ThemeReload") };
        ToolTip.SetTip(reload, Lang.T("Preferences.ThemeReloadTip"));
        reload.Click += (_, _) => ReloadThemes(true);
        _themes.SelectionChanged += (_, _) =>
        {
            if (_loadingTheme || _themes.SelectedItem is not string name)
                return;
            ChooseTheme(AppTheme.Load(name));
        };
        Put(Label("Preferences.ThemeName"), 0, 0);
        Put(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _themes, reload } }, 0, 1, 2);

        // each colour: its button, and "Couleur accent" (ticked: the accent colour of the user, followed when it
        // changes; unticked: that accent colour becomes the colour of the theme, to change with the button)
        for (int i = 0; i < AppTheme.Colours.Length; i++)
        {
            string which = AppTheme.Colours[i];
            Put(Label(ColourKey(which)), i + 1, 0);
            Put(SwatchButton(which), i + 1, 1);
            CheckBox system = new() { Content = Lang.T("Preferences.ThemeSystemAccent"), Margin = new Thickness(12, 0, 0, 0) };
            system.IsCheckedChanged += (_, _) =>
            {
                if (_loadingTheme)
                    return;
                _theme[which] = system.IsChecked == true ? null : _theme.Effective(which);
                Changed();
            };
            _system[which] = system;
            Put(system, i + 1, 2);
        }

        // saved as a theme of the folder
        Button save = new() { Content = Lang.T("Preferences.ThemeSave") };
        save.Click += (_, _) => SaveTheme();
        // (after the colours of the disassembly, saved with the theme too)
        StackPanel saveRow = new()
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0),
            Children = { Label("Preferences.ThemeSaveAs"), _saveName, save },
        };

        // the colours of the disassembly of the Z80 debugger (two by line)
        Grid dasm = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto"), RowSpacing = 6 };
        for (int i = 0; i < AppTheme.DebuggerColours.Length; i++)
        {
            string which = AppTheme.DebuggerColours[i];
            if (i % 2 == 0)
                dasm.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock label = Label(ColourKey(which));
            Button button = SwatchButton(which);
            if (i % 2 == 1)
                label.Margin = new Thickness(24, 0, 12, 0);
            Grid.SetRow(label, i / 2);
            Grid.SetColumn(label, i % 2 * 2);
            Grid.SetRow(button, i / 2);
            Grid.SetColumn(button, i % 2 * 2 + 1);
            dasm.Children.Add(label);
            dasm.Children.Add(button);
        }

        ReloadThemes(false);
        ShowTheme();
        return new StackPanel
        {
            Spacing = 6,
            Children =
            {
                grid,
                new TextBlock { Text = Lang.T("Preferences.DasmColours"), Margin = new Thickness(0, 6, 0, 0) },
                dasm,
                saveRow,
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
        Border swatch = new() { Width = 34, Height = 18, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) };
        TextBlock text = new() { VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("monospace") };
        _swatches[which] = (swatch, text);
        Button b = new() { Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { swatch, text } }, MinWidth = 140 };
        b.Click += async (_, _) =>
        {
            ColorPickWindow dlg = new(Lang.T(ColourKey(which)), _theme.Effective(which)) { Icon = Icon };
            await dlg.ShowDialog(this);
            if (dlg.Result is not Color c)
                return;
            _theme[which] = c;                     // a colour chosen: no longer the accent colour
            Changed();
        };
        return b;
    }

    static string ColourKey(string which) => which switch
    {
        "Background" => "Preferences.ThemeBackground",
        "Controls" => "Preferences.ThemeControls",
        "Text" => "Preferences.ThemeText",
        "DasmLabel" => "Preferences.DasmLabel",
        "DasmComment" => "Preferences.DasmComment",
        "DasmAuto" => "Preferences.DasmAuto",
        "DasmAddress" => "Preferences.DasmAddress",
        "DasmBytes" => "Preferences.DasmBytes",
        "DasmInstruction" => "Preferences.DasmInstruction",
        "Modified" => "Preferences.ModifiedColour",
        _ => "Preferences.ThemeAccent",
    };

    void ReloadThemes(bool reloadColours)
    {
        _loadingTheme = true;
        List<string> names = AppTheme.List();
        if (!names.Contains(_theme.Name, StringComparer.OrdinalIgnoreCase))
            names.Add(_theme.Name);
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
            (Border swatch, TextBlock t) = _swatches[which];
            swatch.Background = new SolidColorBrush(c);
            t.Text = text;
        }
        foreach (string which in AppTheme.Colours)
        {
            Show(which, _theme.Effective(which), _theme[which] is Color c ? AppTheme.Hex(c) : Lang.T("Preferences.ThemeSystem"));
            _system[which].IsChecked = _theme[which] == null;
        }
        foreach (string which in AppTheme.DebuggerColours)
            Show(which, _theme.Effective(which), AppTheme.Hex(_theme.Effective(which)));
        if (!_saveName.IsFocused)
            _saveName.Text = _theme.Name == AppTheme.DefaultName ? "" : _theme.Name;
        _loadingTheme = false;
    }

    void SaveTheme()
    {
        string name = AppTheme.CleanName(_saveName.Text);
        if (name.Length == 0)
        {
            _themeStatus.Text = Lang.T("Preferences.ThemeNoName");
            return;
        }
        if (name.Equals(AppTheme.DefaultName, StringComparison.OrdinalIgnoreCase))
        {
            _themeStatus.Text = Lang.F("Preferences.ThemeNotDefault", AppTheme.DefaultName);
            return;
        }
        bool existed = File.Exists(Path.Combine(AppTheme.Folder, name + ".ini"));
        _theme.Name = name;
        string error = _theme.Save();
        if (error != null)
        {
            _themeStatus.Text = error;
            return;
        }
        _saveName.Text = name;
        ReloadThemes(false);
        _themeStatus.Text = Lang.F(existed ? "Preferences.ThemeReplaced" : "Preferences.ThemeSaved", name);
    }

    // ------------------------------------------------------------------ tests
    public void ChooseThemeForTest(string name) => _themes.SelectedItem = name;
    public void SetColourForTest(string which, Color c)
    {
        _theme[which] = c;
        Changed();
    }
    public void SetSystemForTest(string which, bool system) => _system[which].IsChecked = system;
    public void SaveThemeForTest(string name)
    {
        _saveName.Text = name;
        SaveTheme();
    }
    public string ThemeStatusForTest => _themeStatus.Text;
    public void OkForTest() => _accept();
    readonly Action _accept;

    static bool PathEquals(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            System.StringComparison.OrdinalIgnoreCase);

    void AddRow(Grid g, int row, string label, TextBox box, string defaultValue)
    {
        TextBlock t = new() { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        Button browse = new() { Content = "...", Margin = new Thickness(4, 2, 0, 2) };
        Button def = new() { Content = Lang.T("Preferences.Default"), Margin = new Thickness(4, 2, 0, 2), IsVisible = defaultValue != null };
        browse.Click += async (_, _) =>
        {
            string p = await PickFolder(label, box.Text);
            if (p != null)
                box.Text = p;
        };
        def.Click += (_, _) => box.Text = defaultValue;
        box.Margin = new Thickness(0, 2);
        Grid.SetRow(t, row);
        Grid.SetRow(box, row);
        Grid.SetRow(browse, row);
        Grid.SetRow(def, row);
        Grid.SetColumn(box, 1);
        Grid.SetColumn(browse, 2);
        Grid.SetColumn(def, 3);
        g.Children.Add(t);
        g.Children.Add(box);
        g.Children.Add(browse);
        g.Children.Add(def);
    }

    async Task<string> PickFolder(string title, string current)
    {
        IStorageFolder start = !string.IsNullOrWhiteSpace(current) && Directory.Exists(current) ? await StorageProvider.TryGetFolderFromPathAsync(current) : null;
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, SuggestedStartLocation = start });
        return folders.FirstOrDefault()?.LocalPath();
    }
}
