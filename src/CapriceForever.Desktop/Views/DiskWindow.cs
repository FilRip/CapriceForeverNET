// Outils > Disquette: the content of the disk in drive A or B, sector by sector. Information on the disk
// (file, DSK format, tracks, sides, organisation), a list of the tracks, a list of the sectors of the track,
// then the bytes of the sector with their text, which can be changed by a double-click as in the memory of the
// debugger, and selected, copied, pasted and deleted (Ctrl+C, Ctrl+V, Del, right click). Refreshed 4 times a second: the writes of the CPC are
// seen at once; the bytes that differ from the disk as inserted or saved are in the "modified" colour of the theme
// (CpcMachine.DiskOriginal.cs). Désassembler and Lire le BASIC show the bytes of the sector in a new window (ListingWindow).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class DiskWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
    static readonly IBrush Warning = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40));

    readonly EmulatorRunner _runner;
    readonly ToggleButton _driveA = new() { Content = Lang.T("Disk.Drive"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
    readonly ToggleButton _driveB = new() { Content = Lang.T("Disk.DriveB"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
    readonly Grid _info = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 10, 0, 0) };
    readonly ComboBox _tracks = new() { MinWidth = 220, MaxDropDownHeight = 400 };
    readonly ComboBox _sectors = new() { MinWidth = 260, MaxDropDownHeight = 400 };
    readonly CheckBox _physicalOrder = new() { Content = Lang.T("Disk.PhysicalOrder"), Margin = new Thickness(0, 0, 0, 2) };
    int[] _sectorOrder = [];             // index on the track (physical order) of each line of _sectors
    readonly Button _prevTrack = NavButton("<", "Disk.PreviousTrack"), _nextTrack = NavButton(">", "Disk.NextTrack");
    readonly Button _prevSector = NavButton("<", "Disk.PreviousSector"), _nextSector = NavButton(">", "Disk.NextSector");
    readonly TextBlock _sectorInfo = new() { FontFamily = Mono, FontSize = 12, Margin = new Thickness(0, 8, 0, 4), TextWrapping = TextWrapping.Wrap };
    readonly SectorView _view = new(Mono, 13);
    readonly Button _disassemble = new() { Content = Lang.T("Disassembler.Disassemble") };
    readonly Button _listBasic = new() { Content = Lang.T("Disk.ListBasic") };
    readonly MainWindow _main;
    readonly ScrollViewer _scroll;
    readonly DispatcherTimer _timer;

    DiskDrive _drive = DiskDrive.A;
    DiskInfo _disk;
    string _layout;               // signature of the disk (name, tracks, sectors): the lists are rebuilt when it changes
    bool _busy, _filling;
    (int Track, int Side, int Index) _shown = (-1, -1, -1);
    (int Track, int Side, int Index)? _pending;   // selection asked before the lists of the disk are built

    // search
    readonly Button _searchButton = new() { Content = Lang.T("Disk.Search"), HorizontalAlignment = HorizontalAlignment.Right };
    readonly Border _searchPanel = new()
    {
        IsVisible = false,
        Margin = new Thickness(0, 10, 0, 0),
        Padding = new Thickness(10, 8),
        Background = new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x24)),
        CornerRadius = new CornerRadius(4)
    };
    readonly TextBox _searchBox = new() { Width = 280, Watermark = Lang.T("Disk.TextBytesHexC300Any") };
    readonly RadioButton _searchText = new() { Content = Lang.T("Disk.Text"), GroupName = "DiskSearch", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly RadioButton _searchHex = new() { Content = Lang.T("Disk.Hex"), GroupName = "DiskSearch", VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _searchCase = new() { Content = Lang.T("Disk.MatchCase"), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _searchStatus = new() { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    DiskPosition? _lastFound;     // place of the last result (the next search goes on from there)
    (DiskPosition Position, int Length)? _foundToShow;

    public DiskWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = Lang.T("Main.Disk2");
        Icon = main.Icon;
        Width = 720;
        Height = 760;
        MinWidth = 600;
        MinHeight = 420;

        _driveA.IsChecked = true;
        _driveA.Click += (_, _) => SelectDrive(DiskDrive.A);
        _driveB.Click += (_, _) => SelectDrive(DiskDrive.B);
        _tracks.SelectionChanged += (_, _) =>
        {
            if (!_filling)
            {
                FillSectors(-1);
                _ = RefreshAsync();
            }
        };
        _sectors.SelectionChanged += (_, _) =>
        {
            UpdateNavButtons();
            if (!_filling)
                _ = RefreshAsync();
        };
        _prevTrack.Click += (_, _) => MoveTrack(-1);
        _nextTrack.Click += (_, _) => MoveTrack(1);
        _prevSector.Click += (_, _) => MoveSector(-1);
        _nextSector.Click += (_, _) => MoveSector(1);
        ToolTip.SetTip(_physicalOrder, Lang.T("Disk.PhysicalOrderTip"));
        _physicalOrder.IsCheckedChanged += (_, _) =>
        {
            // the same sector stays chosen, at its place in the new order
            int index = Selected().Index;
            FillSectors(index);
        };
        _view.WriteByte += OnWriteByte;
        _view.PasteRequested += async () => await Paste();
        _view.DeleteRequested += async () => await DeleteSelection();
        _view.LineVisible += (top, height) =>
        {
            top += 4;                                // padding of the border
            double y = _scroll.Offset.Y, view = _scroll.Viewport.Height;
            if (top < y)
                _scroll.Offset = new Vector(_scroll.Offset.X, top);
            else if (top + height > y + view)
                _scroll.Offset = new Vector(_scroll.Offset.X, top + height - view);
        };

        Grid drives = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        drives.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _driveA, _driveB } });
        Grid.SetColumn(_searchButton, 1);
        drives.Children.Add(_searchButton);
        _searchButton.Click += (_, _) => ToggleSearch();
        Button previous = new() { Content = Lang.T("Disk.Previous") };
        Button next = new() { Content = Lang.T("Disk.Next") };
        previous.Click += async (_, _) => await Search(true);
        next.Click += async (_, _) => await Search(false);
        _searchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                e.Handled = true;
                await Search(e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift));
            }
            else if (e.Key == Avalonia.Input.Key.Escape)
            {
                e.Handled = true;
                ToggleSearch();
            }
        };
        _searchBox.TextChanged += (_, _) => _lastFound = null;
        _searchHex.IsCheckedChanged += (_, _) =>
        {
            _searchCase.IsEnabled = _searchText.IsChecked == true;
            _lastFound = null;
        };
        _searchPanel.Child = new StackPanel
        {
            Children =
            {
                new WrapPanel
                {
                    Children =
                    {
                        _searchBox,
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(12, 0, 12, 0), Children = { _searchText, _searchHex, _searchCase } },
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { previous, next } },
                    },
                },
                _searchStatus,
            },
        };
        KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.F && e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control))
            {
                e.Handled = true;
                if (!_searchPanel.IsVisible)
                    ToggleSearch();
                else
                    _searchBox.Focus();
            }
            else if (e.Key == Avalonia.Input.Key.F3)
            {
                e.Handled = true;
                await Search(e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift));
            }
        };
        // Piste, Secteur, and "Ordre physique" just above the list of the sectors; < and > on each side of the lists
        // (previous / next track or sector); the sectors under the tracks when the window is too narrow
        static Grid Group(string label, Button previous, ComboBox list, Button next, Control above)
        {
            Grid g = new()
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,8,Auto,Auto,Auto"),
                RowDefinitions = new RowDefinitions("Auto,Auto"),
                Margin = new Thickness(0, 0, 20, 4),
                VerticalAlignment = VerticalAlignment.Bottom,
            };
            void Cell(Control c, int row, int column)
            {
                Grid.SetRow(c, row);
                Grid.SetColumn(c, column);
                g.Children.Add(c);
            }
            if (above != null)
                Cell(above, 0, 3);
            Cell(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, 1, 0);
            Cell(previous, 1, 2);
            Cell(list, 1, 3);
            Cell(next, 1, 4);
            return g;
        }
        WrapPanel lists = new()
        {
            Margin = new Thickness(0, 12, 0, 0),
            ItemsAlignment = WrapPanelItemsAlignment.Start,
            Children =
            {
                Group(Lang.T("Disk.Track"), _prevTrack, _tracks, _nextTrack, null),
                Group(Lang.T("Disk.Sector"), _prevSector, _sectors, _nextSector, _physicalOrder),
            },
        };
        _scroll = new ScrollViewer
        {
            Content = new Border { Background = Brushes.Transparent, Padding = new Thickness(6, 4), Child = _view },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        TextBlock hint = new()
        {
            Text = Lang.T("Disk.DoubleClickByteTextModificationTab")
                 + Lang.T("Disk.DiskBecomesModifiedAsIfCPCHadWritten")
                 + " " + Lang.T("Disk.SelectionCopy"),
            Foreground = Dim,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        };
        // Désassembler, Lire le BASIC: the bytes of the sector in a window (ListingWindow)
        _disassemble.Click += async (_, _) => await OpenListing(false);
        _listBasic.Click += async (_, _) => await OpenListing(true);
        ToolTip.SetTip(_disassemble, Lang.T("Disk.DisassembleTip"));
        ToolTip.SetTip(_listBasic, Lang.T("Disk.ListBasicTip"));
        StackPanel listingButtons = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8, 0, 0, 4),
            Children = { _disassemble, _listBasic },
        };
        DockPanel sectorRow = new();
        DockPanel.SetDock(listingButtons, Dock.Right);
        sectorRow.Children.Add(listingButtons);
        sectorRow.Children.Add(_sectorInfo);
        StackPanel top = new() { Children = { drives, _searchPanel, _info, lists, sectorRow } };
        DockPanel root = new() { Margin = new Thickness(12) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(hint, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(hint);
        root.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), BorderThickness = new Thickness(1), Child = _scroll });
        Content = root;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, async (_, _) => await RefreshAsync());
        Opened += async (_, _) =>
        {
            await RefreshAsync();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Shows the disk of a drive.</summary>
    public void SelectDrive(DiskDrive drive)
    {
        _driveA.IsChecked = drive == DiskDrive.A;
        _driveB.IsChecked = drive == DiskDrive.B;
        if (drive == _drive && _disk != null)
            return;
        _drive = drive;
        _lastFound = null;
        _layout = null;
        _ = RefreshAsync();
    }

    /// <summary>
    /// Shows a sector given by its track, its side and its ID (a click in the map of Outils > Fichiers): in the
    /// drive asked, the first sector with this ID on the track (the first sector of the track when none has it).
    /// </summary>
    public async Task GoToSector(DiskDrive drive, int track, int side, byte id) => await GoToSector(drive, track, side, id, 0, 0);

    /// <summary>
    /// Shows a sector (as <see cref="GoToSector(DiskDrive, int, int, byte)"/>) with <paramref name="length"/> bytes from
    /// <paramref name="offset"/> highlighted (Outils > Modifications); 0: none.
    /// </summary>
    public async Task GoToSector(DiskDrive drive, int track, int side, byte id, int offset, int length)
    {
        DiskInfo info = await _runner.InvokeAsync(m => m.GetDiskInfo(drive));
        DiskTrackInfo t = info?.TrackList.FirstOrDefault(x => x.Track == track && x.Side == side);
        int index = t == null ? 0 : Math.Max(0, Array.FindIndex(t.Sectors, x => x.R == id));
        if (drive != _drive)
        {
            _driveA.IsChecked = drive == DiskDrive.A;
            _driveB.IsChecked = drive == DiskDrive.B;
            _drive = drive;
            _lastFound = null;
            _layout = null;
            _disk = null;
        }
        Activate();
        if (length > 0)
            _foundToShow = (new DiskPosition(track, side, index, offset), length);
        SelectSector(track, side, index);
    }

    /// <summary>Selects a sector (index in the list of the track) of a track and a side.</summary>
    public void SelectSector(int track, int side, int index)
    {
        int t = _disk == null || _layout == null ? -1 : Array.FindIndex(_disk.TrackList, x => x.Track == track && x.Side == side);
        if (t < 0)
        {
            _pending = (track, side, index);
            _ = RefreshAsync();
            return;
        }
        _filling = true;
        _tracks.SelectedIndex = t;
        _filling = false;
        FillSectors(index);
        _ = RefreshAsync();
    }

    /// <summary>
    /// Désassembler / Lire le BASIC: the bytes of the sector shown (without its AMSDOS header; the whole file when it
    /// is the first sector of a file of the catalogue) in a new window.
    /// </summary>
    async Task<ListingWindow> OpenListing(bool basic)
    {
        (int track, int side, int index) = _shown;
        if (track < 0)
            return null;
        DiskDrive drive = _drive;
        SectorContent content = await _runner.InvokeAsync(m => m.ReadSectorContent(drive, track, side, index));
        if (content == null)
            return null;
        string source = Lang.F("Listing.Source", drive, track, side, content.Id);
        ListingWindow window = new(_main, _runner, content, source, basic);
        window.Show(this);
        return window;
    }

    /// <summary>For the tests: Désassembler (false) or Lire le BASIC (true).</summary>
    public Task<ListingWindow> OpenListingForTest(bool basic) => OpenListing(basic);

    /// <summary>
    /// Ctrl+V or Coller in the bytes: the clipboard (hexadecimal values or text, after the column of the cursor)
    /// inserted at the cursor or replacing the bytes from there, as the user chooses; written in the sector.
    /// </summary>
    async Task Paste()
    {
        (int track, int side, int index) = _shown;
        if (track < 0 || _view.ByteCount == 0)
            return;
        string text = Clipboard == null ? null : await Clipboard.TryGetTextAsync();
        if (string.IsNullOrEmpty(text))
        {
            await Ask(Lang.T("SectorView.Paste"), Lang.T("Disk.PasteEmpty"), "OK");
            return;
        }
        (int offset, SectorView.EditMode column) = _view.PasteTarget;
        (byte[] bytes, string error) = SectorView.ParsePaste(text, column);
        if (bytes == null || bytes.Length == 0)
        {
            await Ask(Lang.T("SectorView.Paste"), column == SectorView.EditMode.Text
                ? Lang.F("Disk.CharacterDoesNotExistCPC", error)
                : Lang.F("Disk.PasteNotHex", error ?? ""), "OK");
            return;
        }
        int size = _view.ByteCount, fit = Math.Min(bytes.Length, size - offset);
        int answer = PasteChoiceForTest ?? await Ask(Lang.T("SectorView.Paste"),
            Lang.F("Disk.PasteQuestion", bytes.Length, column == SectorView.EditMode.Text ? Lang.T("Disk.Text") : Lang.T("Disk.Hex"), offset, fit),
            Lang.T("Disk.PasteInsert"), Lang.T("Disk.PasteReplace"), Lang.T("Main.Cancel"));
        if ((answer != 0 && answer != 1) || _shown != (track, side, index))
            return;
        DiskDrive drive = _drive;
        byte[] sector = await _runner.InvokeAsync(m => m.ReadDiskSector(drive, track, side, index));
        if (sector == null)
            return;
        byte[] result = SectorView.Pasted(sector, bytes, offset, answer == 0);
        await _runner.InvokeAsync(m => m.WriteDiskSector(drive, track, side, index, result));
        _view.ShowPasted(result, offset, fit, column);
    }

    /// <summary>
    /// Del or Supprimer: the selected bytes taken away after a confirmation; the next bytes move back and the
    /// sector, which keeps its size, ends with as many &amp;00.
    /// </summary>
    async Task DeleteSelection()
    {
        (int track, int side, int index) = _shown;
        int count = _view.SelectedCount;
        if (track < 0 || count == 0)
            return;
        bool[] mask = _view.SelectionMask;
        int answer = DeleteConfirmForTest ?? await Ask(Lang.T("SectorView.Delete"), Lang.F("Disk.DeleteQuestion", count),
            Lang.T("SectorView.Delete"), Lang.T("Main.Cancel"));
        if (answer != 0 || _shown != (track, side, index))
            return;
        DiskDrive drive = _drive;
        byte[] sector = await _runner.InvokeAsync(m => m.ReadDiskSector(drive, track, side, index));
        if (sector == null)
            return;
        byte[] result = SectorView.Deleted(sector, mask);
        await _runner.InvokeAsync(m => m.WriteDiskSector(drive, track, side, index, result));
        _view.ShowDeleted(result, Array.IndexOf(mask, true));
    }

    /// <summary>For the tests: the answer to the confirmation of Supprimer (0 = yes) without the dialog.</summary>
    public int? DeleteConfirmForTest { get; set; }

    /// <summary>For the tests: the answer to Insérer / Remplacer (0 / 1) without the dialog.</summary>
    public int? PasteChoiceForTest { get; set; }

    /// <summary>Dialog with buttons; the index of the button clicked (-1 when closed).</summary>
    Task<int> Ask(string title, string text, params string[] buttons)
    {
        TaskCompletionSource<int> tcs = new();
        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(20), MaxWidth = 520, Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, row } },
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            Button b = new() { Content = buttons[i], MinWidth = 90 };
            b.Click += (_, _) =>
            {
                tcs.TrySetResult(index);
                dlg.Close();
            };
            row.Children.Add(b);
        }
        dlg.Closed += (_, _) => tcs.TrySetResult(-1);
        dlg.ShowDialog(this);
        return tcs.Task;
    }

    void OnWriteByte(int offset, byte value)
    {
        (int track, int side, int index) = _shown;
        if (track < 0)
            return;
        DiskDrive drive = _drive;
        _runner.Post(m => m.WriteDiskSectorByte(drive, track, side, index, offset, value));
    }

    public async Task RefreshAsync()
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            DiskDrive drive = _drive;
            (int Track, int Side, int Index) sel = Selected();
            (DiskInfo disk, byte[] data, byte[] original) = await _runner.InvokeAsync(m =>
            {
                DiskInfo info = m.GetDiskInfo(drive);
                bool read = info != null && sel.Track >= 0;
                byte[] bytes = read ? m.ReadDiskSector(drive, sel.Track, sel.Side, sel.Index) : null;
                return (info, bytes, read ? m.ReadDiskSectorOriginal(drive, sel.Track, sel.Side, sel.Index) : null);
            });
            if (drive != _drive)
                return;
            ShowDisk(disk);
            (int Track, int Side, int Index) now = Selected();
            if (now != sel)
            {
                // the lists changed (other disk): read again the sector now selected
                sel = now;
                (data, original) = now.Track >= 0
                    ? await _runner.InvokeAsync(m => (m.ReadDiskSector(drive, now.Track, now.Side, now.Index), m.ReadDiskSectorOriginal(drive, now.Track, now.Side, now.Index)))
                    : (null, null);
            }
            ShowSector(sel, data, original);
        }
        catch (Exception)
        {
            // machine being replaced: next refresh
        }
        finally
        {
            _busy = false;
        }
    }

    (int Track, int Side, int Index) Selected()
    {
        if (_disk == null || _tracks.SelectedIndex < 0 || _tracks.SelectedIndex >= _disk.TrackList.Length)
            return (-1, -1, -1);
        DiskTrackInfo t = _disk.TrackList[_tracks.SelectedIndex];
        int s = _sectors.SelectedIndex;
        if (s < 0 || s >= _sectorOrder.Length || _sectorOrder[s] >= t.Sectors.Length)
            return (-1, -1, -1);
        return (t.Track, t.Side, _sectorOrder[s]);
    }

    void ShowDisk(DiskInfo disk)
    {
        _disk = disk;
        ShowInfo(disk);
        string layout = disk == null ? "" : disk.Name + "|" + disk.Tracks + "|" + disk.Sides + "|" + string.Join(";",
            disk.TrackList.Select(t => string.Join(",", t.Sectors.Select(s => $"{s.C:X2}{s.H:X2}{s.R:X2}{s.N:X2}{s.Size}"))));
        if (layout == _layout)
            return;
        bool first = _layout == null;
        _layout = layout;
        int track = first ? 0 : _tracks.SelectedIndex, sector = first ? -1 : Selected().Index;
        if (_pending is { } p && disk != null)
        {
            int i = Array.FindIndex(disk.TrackList, x => x.Track == p.Track && x.Side == p.Side);
            if (i >= 0)
            {
                track = i;
                sector = p.Index;
            }
        }
        _pending = null;
        _filling = true;
        _tracks.ItemsSource = disk?.TrackList.Select(t =>
            (disk.Sides > 1 ? Lang.F("Disk.TrackSide", t.Track, t.Side) : Lang.F("Disk.Track2", t.Track))
            + (t.Sectors.Length == 0 ? Lang.T("Disk.NotFormatted") : Lang.F("Disk.Sector2", t.Sectors.Length, (t.Sectors.Length > 1 ? "s" : "")))).ToList();
        _tracks.SelectedIndex = disk == null || disk.TrackList.Length == 0 ? -1 : Math.Clamp(track, 0, disk.TrackList.Length - 1);
        _filling = false;
        FillSectors(sector);
    }

    static Button NavButton(string text, string tip)
    {
        Button b = new()
        {
            Content = text,
            MinWidth = 32,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(text == "<" ? 0 : 4, 0, text == "<" ? 4 : 0, 0),
            IsEnabled = false,
        };
        ToolTip.SetTip(b, Lang.T(tip));
        return b;
    }

    /// <summary>The track before or after the one shown (the list of its sectors at its first line).</summary>
    void MoveTrack(int delta)
    {
        int t = _tracks.SelectedIndex + delta;
        if (_disk != null && t >= 0 && t < _disk.TrackList.Length)
            _tracks.SelectedIndex = t;
    }

    /// <summary>
    /// The sector before or after the one shown, in the order of the list; past the first or the last one, the last
    /// or the first sector of the previous or next track (not formatted tracks skipped).
    /// </summary>
    void MoveSector(int delta)
    {
        int line = _sectors.SelectedIndex + delta;
        if (line >= 0 && line < _sectorOrder.Length)
        {
            _sectors.SelectedIndex = line;
            return;
        }
        int t = NextFormattedTrack(delta);
        if (t < 0)
            return;
        _filling = true;
        _tracks.SelectedIndex = t;
        _filling = false;
        FillSectors(-1);
        _sectors.SelectedIndex = delta > 0 ? 0 : _sectorOrder.Length - 1;
        _ = RefreshAsync();
    }

    /// <summary>The track with sectors before (-1) or after (1) the one shown, -1 when none.</summary>
    int NextFormattedTrack(int delta)
    {
        if (_disk == null)
            return -1;
        for (int t = _tracks.SelectedIndex + delta; t >= 0 && t < _disk.TrackList.Length; t += delta)
            if (_disk.TrackList[t].Sectors.Length > 0)
                return t;
        return -1;
    }

    void UpdateNavButtons()
    {
        int t = _tracks.SelectedIndex, count = _disk?.TrackList.Length ?? 0, line = _sectors.SelectedIndex;
        _prevTrack.IsEnabled = t > 0;
        _nextTrack.IsEnabled = t >= 0 && t < count - 1;
        _prevSector.IsEnabled = line > 0 || (t >= 0 && NextFormattedTrack(-1) >= 0);
        _nextSector.IsEnabled = (line >= 0 && line < _sectorOrder.Length - 1) || (t >= 0 && NextFormattedTrack(1) >= 0);
    }

    /// <summary>For the tests: the lines of the list of the sectors, the line chosen, Ordre physique.</summary>
    public IReadOnlyList<string> SectorLinesForTest => _sectors.ItemsSource as IReadOnlyList<string> ?? [];
    public int SectorLineForTest => _sectors.SelectedIndex;
    public void SetPhysicalOrderForTest(bool on) => _physicalOrder.IsChecked = on;
    public string TrackLineForTest => _tracks.SelectedItem as string;
    public void MoveForTest(bool sector, int delta)
    {
        if (sector)
            MoveSector(delta);
        else
            MoveTrack(delta);
    }

    /// <summary>
    /// The list of the sectors of the track chosen: by ID (&amp;C1, &amp;C2...), or in the order they are on the track
    /// (Ordre physique: &amp;C1, &amp;C6, &amp;C2... for an interleaved format). <paramref name="select"/>: the index on the track
    /// (physical order) of the sector to choose, -1 for the first line.
    /// </summary>
    void FillSectors(int select)
    {
        _filling = true;
        DiskTrackInfo t = _disk != null && _tracks.SelectedIndex >= 0 && _tracks.SelectedIndex < _disk.TrackList.Length
            ? _disk.TrackList[_tracks.SelectedIndex] : null;
        int count = t?.Sectors.Length ?? 0;
        _sectorOrder = [.. Enumerable.Range(0, count)];
        if (_physicalOrder.IsChecked != true)
            _sectorOrder = [.. _sectorOrder.OrderBy(i => t.Sectors[i].R)];          // stable: the same IDs in the track order
        _sectors.ItemsSource = _sectorOrder.Select(i => t.Sectors[i]).Select(s => Lang.F("Disk.NoBytes", s.R, s.Index + 1, s.Size)).ToList();
        int line = Array.IndexOf(_sectorOrder, select);
        _sectors.SelectedIndex = count == 0 ? -1 : line >= 0 ? line : 0;
        _filling = false;
        UpdateNavButtons();
    }

    void ShowInfo(DiskInfo disk)
    {
        _info.Children.Clear();
        _info.RowDefinitions.Clear();
        void Row(string label, string value, IBrush brush = null)
        {
            int r = _info.RowDefinitions.Count;
            _info.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock l = new() { Text = label, Foreground = Dim, Margin = new Thickness(0, 1, 16, 1) };
            TextBlock v = new() { Text = value, Margin = new Thickness(0, 1), TextWrapping = TextWrapping.Wrap };
            if (brush != null)
                v.Foreground = brush;
            Grid.SetRow(l, r);
            Grid.SetRow(v, r);
            Grid.SetColumn(v, 1);
            _info.Children.Add(l);
            _info.Children.Add(v);
        }
        if (disk == null)
        {
            Row(Lang.T("Mixer.Drive"), Lang.F("Disk.EmptyNoDisk", _drive));
            return;
        }
        Row(Lang.T("Main.Disk2"), string.IsNullOrEmpty(disk.Name) ? Lang.T("Disk.NoName") : disk.Name);
        Row(Lang.T("Settings.Image"), disk.Extended ? Lang.T("Disk.ExtendedDSKEXTENDEDCPCDSK") : Lang.T("Disk.StandardDSKMVCPC"));
        Row(Lang.T("Disk.Geometry"), Lang.F("Disk.TracksSide", disk.Tracks, disk.Sides, (disk.Sides > 1 ? "s" : "")));
        Row(Lang.T("Disk.Format"), disk.Format);
        int free = 0, total = 0;
        foreach (DiskTrackInfo t in disk.TrackList)
            foreach (DiskSectorInfo s in t.Sectors)
            {
                total++;
                free += s.Size;
            }
        Row(Lang.T("Disk.Content"), Lang.F("Disk.SectorsKBData", total, free / 1024.0));
        StringBuilder state = new();
        state.Append(disk.WriteProtected ? Lang.T("Disk.WriteProtected") : Lang.T("Disk.WritingAllowed"));
        if (disk.Modified)
            state.Append(Lang.T("Disk.ModifiedNotSaved"));
        Row(Lang.T("Disk.State"), state.ToString(), disk.Modified ? Warning : null);
    }

    void ShowSector((int Track, int Side, int Index) sel, byte[] data, byte[] original = null)
    {
        bool same = sel == _shown;
        _shown = sel;
        if (sel.Track < 0 || _disk == null)
        {
            _sectorInfo.Text = _disk == null ? "" : Lang.T("Disk.NoSectorThisTrack");
            _view.SetContent(null, false);
            return;
        }
        DiskSectorInfo s = _disk.TrackList.First(t => t.Track == sel.Track && t.Side == sel.Side).Sectors[sel.Index];
        StringBuilder text = new();
        text.Append(Lang.F("Disk.IDCHRNST1ST2Bytes", s.C, s.H, s.R, s.N, s.St1, s.St2, s.Size));
        if (s.DeclaredSize != s.Size)
            text.Append(Lang.F("Disk.DeclaredSize", s.DeclaredSize));
        if (s.Copies > 1)
            text.Append(Lang.F("Disk.WeakSectorVersionsFirstOneShown", s.Copies));
        if ((s.St1 & 0x20) != 0 || (s.St2 & 0x20) != 0)
            text.Append(Lang.T("Disk.CRCError"));
        if ((s.St2 & 0x40) != 0)
            text.Append(Lang.T("Disk.DeletedData"));
        _sectorInfo.Text = text.ToString();
        if (!same)
            _scroll.Offset = default;
        // the edited byte is shown by the view at once; the refresh confirms it
        _view.SetContent(data, same, original);
        if (_foundToShow is { } found && found.Position.Track == sel.Track && found.Position.Side == sel.Side && found.Position.Index == sel.Index)
        {
            _foundToShow = null;
            _view.SetFound(found.Position.Offset, found.Length);
            // once the view has its size: the line of the result in the middle of the visible part
            Dispatcher.UIThread.Post(() =>
            {
                double top = _view.LineTop(found.Position.Offset) + 4 - _scroll.Viewport.Height / 2 + _view.LineHeight;
                _scroll.Offset = new Vector(_scroll.Offset.X, Math.Max(0, top));
            }, DispatcherPriority.Background);
        }
    }

    // ------------------------------------------------------------------ search
    void ToggleSearch()
    {
        _searchPanel.IsVisible = !_searchPanel.IsVisible;
        if (_searchPanel.IsVisible)
            Dispatcher.UIThread.Post(() =>
            {
                _searchBox.Focus();
                _searchBox.SelectAll();
            });
    }

    /// <summary>Fills the search (tests, or another window): text or hexadecimal bytes.</summary>
    public void SetSearch(string text, bool hex, bool matchCase = false)
    {
        if (!_searchPanel.IsVisible)
            ToggleSearch();
        _searchBox.Text = text;
        _searchHex.IsChecked = hex;
        _searchText.IsChecked = !hex;
        _searchCase.IsChecked = matchCase;
    }

    public string SearchStatus => _searchStatus.Text;

    /// <summary>Text typed: bytes to find (null = any byte), or null with an error message.</summary>
    (byte?[] Pattern, string Error) ParsePattern()
    {
        string s = _searchBox.Text ?? "";
        if (s.Length == 0)
            return (null, Lang.T("Disk.TypeTextBytesSearch"));
        if (_searchText.IsChecked == true)
        {
            byte?[] bytes = new byte?[s.Length];
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] > 255)
                    return (null, Lang.F("Disk.CharacterDoesNotExistCPC", s[i]));
                bytes[i] = (byte)s[i];
            }
            return (bytes, null);
        }
        // hexadecimal: "C3 00 BE", "C300BE", "&C3,&00", "0xC3", "??" for any byte
        System.Collections.Generic.List<string> tokens = [];
        foreach (string part in s.Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string p = part.TrimStart('&', '#', '$');
            if (p.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                p = p[2..];
            if (p.Length == 1)
                p = "0" + p;
            if (p.Length % 2 != 0)
                return (null, Lang.F("Disk.TwoHexadecimalDigitsAreNeededPerByte", part));
            for (int i = 0; i < p.Length; i += 2)
                tokens.Add(p.Substring(i, 2));
        }
        byte?[] result = new byte?[tokens.Count];
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i] == "??")
                continue;
            if (!byte.TryParse(tokens[i], System.Globalization.NumberStyles.HexNumber, null, out byte b))
                return (null, Lang.F("Disk.NotHexadecimalByte", tokens[i]));
            result[i] = b;
        }
        if (result.Length == 0 || Array.TrueForAll(result, b => b == null))
            return (null, Lang.T("Disk.GiveLeastOneByte"));
        return (result, null);
    }

    /// <summary>Next (or previous) place of the text or bytes on the disk, shown and highlighted.</summary>
    public async Task Search(bool backward)
    {
        if (!_searchPanel.IsVisible)
        {
            ToggleSearch();
            return;
        }
        (byte?[] pattern, string error) = ParsePattern();
        if (pattern == null)
        {
            _searchStatus.Text = error;
            _searchStatus.Foreground = Warning;
            return;
        }
        DiskDrive drive = _drive;
        bool text = _searchText.IsChecked == true, ignoreCase = text && _searchCase.IsChecked != true;
        // from the last result, else from the start of the sector shown (included)
        DiskPosition? from = _lastFound;
        bool include = false;
        (int Track, int Side, int Index) sel = Selected();
        if (from == null && sel.Track >= 0)
        {
            from = new DiskPosition(sel.Track, sel.Side, sel.Index, 0);
            include = !backward;
        }
        (DiskPosition Position, bool Wrapped)? res = await _runner.InvokeAsync(m => m.FindOnDisk(drive, pattern, text, ignoreCase, from, backward, include));
        if (drive != _drive)
            return;
        if (res == null)
        {
            _lastFound = null;
            _searchStatus.Text = _disk == null ? Lang.T("Disk.NoDiskThisDrive") : Lang.T("Disk.NotFoundDisk");
            _searchStatus.Foreground = Warning;
            return;
        }
        (DiskPosition pos, bool wrapped) = res.Value;
        _lastFound = pos;
        DiskSectorInfo sector = _disk?.TrackList.FirstOrDefault(t => t.Track == pos.Track && t.Side == pos.Side)?.Sectors.ElementAtOrDefault(pos.Index);
        _searchStatus.Foreground = Brushes.White;
        _searchStatus.Text = Lang.F("Disk.FoundTrack", pos.Track) + (_disk?.Sides > 1 ? Lang.F("Disk.Side", pos.Side) : "")
            + (sector != null ? Lang.F("Disk.Sector3", sector.R) : "") + Lang.F("Disk.Byte", pos.Offset)
            + (wrapped ? (backward ? Lang.T("Disk.SearchStartedAgainFromEnd") : Lang.T("Disk.SearchStartedAgainFromStart")) : "");
        _foundToShow = (pos, pattern.Length);
        (int Track, int Side, int Index) cur = Selected();
        if (cur == (pos.Track, pos.Side, pos.Index))
        {
            _shown = (-1, -1, -1);
            await RefreshAsync();
        }
        else
            SelectSector(pos.Track, pos.Side, pos.Index);
    }
}
