// Application preferences: folders of the ROMs and of the snapshots (quick saves).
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

    public PreferencesWindow(string roms, string snapshots, string defaultSnapshots, bool turboDisk, bool turboTape)
    {
        _turboDisk.IsChecked = turboDisk;
        _turboTape.IsChecked = turboTape;
        _defaultSnapshots = defaultSnapshots;
        Title = Lang.T("Preferences.Preferences");
        Width = 620;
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
        ok.Click += (_, _) =>
        {
            RomsDirectory = string.IsNullOrWhiteSpace(_roms.Text) ? null : _roms.Text.Trim();
            string snap = _snapshots.Text?.Trim();
            SnapshotsDirectory = string.IsNullOrEmpty(snap) || PathEquals(snap, _defaultSnapshots) ? null : snap;
            AutoTurboDisk = _turboDisk.IsChecked == true;
            AutoTurboTape = _turboTape.IsChecked == true;
            Accepted = true;
            Close();
        };
        cancel.Click += (_, _) => Close();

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
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
            },
        };
    }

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
