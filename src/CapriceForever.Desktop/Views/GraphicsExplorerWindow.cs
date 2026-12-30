// Outils > Explorateur graphique (TFormGraphicsExplorer of the original, "Tiles" tab): the memory drawn as tiles,
// to find the sprites, fonts and tiles of a game.
// - Mode: that of the screen now, or mode 0, 1, 2 (2, 4 or 8 pixels per byte); colours of the pens of the CPC.
// - Adressage: linear (the bytes of a tile follow each other, the tiles column after column) or screen (lines of a
//   tile &800 bytes apart, as the CPC screen: 40 × 25 tiles from &C000).
// - Mémoire: the banks read by the Z80, the banks written by the Z80, or the whole RAM (extensions included).
// - Source: the memory of the CPC, a file of a disk in drive A or B, or a file of the PC (their data, without the
//   AMSDOS header), a whole disk of drive A or B (its sectors track after track, side 0 then 1, by ID), or the
//   cartridge of the CPC+ (all its banks); these bytes are a copy (an edited tile changes the copy only).
// - Zoom, size of a tile (bytes × lines), size of the grid (or "Ajuster" to fill the window).
// The scroll bar, the wheel, the buttons -1 / +1 and the address field move the address of the top-left tile.
// Couleurs: the colours of the pens, those of the CPC (followed as they change), or chosen by a click on a pen, or
// read from a .PAL file of The Advanced OCP Art Studio (GraphicsExplorerWindow.Palette.cs).
// A click selects a tile (drawn in negative); "Tuile en haut à gauche" makes it the first tile; "Voir en mémoire"
// shows its bytes in the debugger. "Surveiller" refreshes the tiles at each frame.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;
using SkiaSharp;

namespace CapriceForever.Desktop.Views;

public sealed partial class GraphicsExplorerWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly ComboBox _mode = new() { ItemsSource = new[] { Lang.T("GraphicsExplorer.ScreenMode"), "Mode 0", "Mode 1", "Mode 2" }, SelectedIndex = 0, MinWidth = 150 };
    readonly ComboBox _addressing = new() { ItemsSource = new[] { Lang.T("GraphicsExplorer.Linear"), Lang.T("GraphicsExplorer.Screen") }, SelectedIndex = 0, MinWidth = 110 };
    readonly ComboBox _memory = new() { ItemsSource = new[] { Lang.T("GraphicsExplorer.ReadZ80"), Lang.T("GraphicsExplorer.WrittenZ80"), Lang.T("GraphicsExplorer.DirectRAM") }, SelectedIndex = 0, MinWidth = 160 };
    // block of 64 KB of the RAM (top right): 0 - 64, 64 - 128 (6128)... the Z80 sees only the first one
    readonly ComboBox _blockBox = new() { ItemsSource = new[] { "0 - 64" }, SelectedIndex = 0, MinWidth = 120 };
    int _block, _blocks = 1;
    // source of the bytes: the memory of the CPC, or a file of a disk (A or B)
    readonly ComboBox _source = new() { ItemsSource = new[] { Lang.T("GraphicsExplorer.SourceRam"), Lang.T("GraphicsExplorer.SourceDiskFile"), Lang.T("GraphicsExplorer.SourcePcFile"), Lang.T("GraphicsExplorer.SourceWholeDisk"), Lang.T("GraphicsExplorer.SourceCartridge") }, SelectedIndex = 0, MinWidth = 160 };
    readonly ComboBox _drive = new() { ItemsSource = new[] { "A", "B" }, SelectedIndex = 0, MinWidth = 60 };
    readonly ComboBox _file = new() { MinWidth = 200 };
    readonly TextBlock _sourceInfo = new() { Foreground = Dim, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _diskFilePanel = new() { Orientation = Orientation.Horizontal, Spacing = 6, IsVisible = false };
    readonly Button _pcFileButton = new() { Content = Lang.T("GraphicsExplorer.ChooseFile") };
    readonly TextBlock _pcFileName = new() { VerticalAlignment = VerticalAlignment.Center, FontFamily = Mono };
    readonly StackPanel _pcFilePanel = new() { Orientation = Orientation.Horizontal, Spacing = 6, IsVisible = false };
    string _pcPath;
    readonly TextBlock _fileLabel = new() { Text = Lang.T("GraphicsExplorer.File"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    DiskDumpSector[] _diskSectors;       // where the sectors are, for a whole disk
    const int PcFileMax = 4 * 1024 * 1024;   // 64 blocks of 64 KB
    string[] _fileKeys = [];
    byte[] _buffer;                      // bytes of the source when it is not the memory of the CPC
    bool _fillingFiles;
    bool _fillingBlocks;
    readonly NumericUpDown _zoom = Number(1, 8, 2);
    readonly NumericUpDown _tileX = Number(1, 64, 2);
    readonly NumericUpDown _tileY = Number(1, 128, 8);
    readonly NumericUpDown _gridX = Number(1, 256, 16);
    readonly NumericUpDown _gridY = Number(1, 256, 8);
    readonly TextBox _address = new() { FontFamily = Mono, Width = 100 };
    readonly CheckBox _hex = new() { Content = Lang.T("GraphicsExplorer.Hexadecimal"), IsChecked = true };
    readonly CheckBox _lines = new() { Content = Lang.T("GraphicsExplorer.Grid"), IsChecked = true };
    readonly NumericUpDown _step = Number(1, 0xFFFFF, 16);
    readonly Button _stepMinus = new();
    readonly Button _stepPlus = new();
    readonly CheckBox _monitor = new() { Content = Lang.T("GraphicsExplorer.WatchEachFrame") };
    readonly ScrollBar _scroll = new() { Orientation = Orientation.Vertical, Minimum = 0, Maximum = 0xFFFF, AllowAutoHide = false };
    readonly TileGridView _grid = new();
    readonly ScrollViewer _viewer;
    readonly TextBlock _cursor = new() { FontFamily = Mono, MinWidth = 260, Margin = new Thickness(0, 0, 16, 0) };
    readonly TextBlock _tile = new() { FontFamily = Mono, MinWidth = 300, Margin = new Thickness(0, 0, 16, 0) };
    readonly TextBlock _screenMode = new() { Foreground = Dim };
    readonly TextBlock _status = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    readonly DispatcherTimer _timer;
    readonly TextBlock _addressLabel = new() { Text = Lang.T("GraphicsExplorer.TopLeft"), VerticalAlignment = VerticalAlignment.Center };
    readonly TabControl _tabs = new();
    readonly Button _topButton = new() { Content = Lang.T("GraphicsExplorer.TileTopLeft") };

    // Mapper (map preview)
    readonly TextBox _firstBox = new() { FontFamily = Mono, Width = 100 };
    readonly TextBox _lastBox = new() { FontFamily = Mono, Width = 100 };
    readonly TextBox _startBox = new() { FontFamily = Mono, Width = 100 };
    readonly NumericUpDown _nbTiles = Number(1, 65536, 1);
    readonly NumericUpDown _mapX = Number(1, 256, 32);
    readonly NumericUpDown _mapY = Number(1, 256, 8);
    readonly CheckBox _reverseX = new() { Content = Lang.T("GraphicsExplorer.RightLeft") };
    readonly CheckBox _reverseY = new() { Content = Lang.T("GraphicsExplorer.BottomTop") };
    readonly ComboBox _indexing = new()
    {
        ItemsSource = new[] { Lang.T("GraphicsExplorer.LinearBytes"), Lang.T("GraphicsExplorer.RL0Compression"), Lang.T("GraphicsExplorer.BigEndianWords"), Lang.T("GraphicsExplorer.CompressionLinear") },
        SelectedIndex = 0,
        MinWidth = 200,
    };
    readonly ToggleButton _previewButton = new() { Content = Lang.T("GraphicsExplorer.MapPreview") };
    int _first, _last, _mapStart;
    bool _preview;
    int _selectedCell = -1;
    int[] _mapTiles = [], _mapAddresses = [];

    int _topLeft = 0xC000;
    int _max = 0xFFFF;
    int? _selectedTile;                  // address of the tile selected
    short[] _data = [];
    int[] _pens = new int[16];
    int _drawMode = 1;
    GraphicsLayout _layout;
    bool _busy, _again, _filling;

    public GraphicsExplorerWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = Lang.T("GraphicsExplorer.GraphicsExplorer");
        Icon = main.Icon;
        Width = 1000;
        Height = 700;
        MinWidth = 640;
        MinHeight = 400;

        _viewer = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
            Content = new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = _grid },
        };

        _mode.SelectionChanged += (_, _) => Changed();
        _source.SelectionChanged += async (_, _) =>
        {
            if (!_quietSource)
                await SourceChanged();
        };
        _drive.SelectionChanged += async (_, _) =>
        {
            if (_source.SelectedIndex == 1)
                await FillFiles();
            else if (_source.SelectedIndex == 3)
                await LoadWholeDisk();
        };
        _file.DropDownOpened += async (_, _) => await FillFiles(true);
        _file.SelectionChanged += async (_, _) =>
        {
            if (!_fillingFiles)
                await LoadDiskFile();
        };
        ToolTip.SetTip(_file, Lang.T("GraphicsExplorer.DiskFileTip"));
        _pcFileButton.Click += async (_, _) => await ChoosePcFile();
        ToolTip.SetTip(_pcFileButton, Lang.T("GraphicsExplorer.PcFileTip"));
        _memory.SelectionChanged += (_, _) => Changed();
        ToolTip.SetTip(_memory, Lang.T("GraphicsExplorer.ReadWrittenZ80MemoryAsZ80SeesROMRAM")
                                + Lang.T("GraphicsExplorer.DirectRAMRAMItself64KBBlockChosen"));
        ToolTip.SetTip(_blockBox, Lang.T("GraphicsExplorer.64KBBlockRAM064464064641286128More")
                                  + Lang.T("GraphicsExplorer.Beyond64KBRAMReadDirectly"));
        _blockBox.SelectionChanged += (_, _) =>
        {
            if (_fillingBlocks)
                return;
            SetBlock(Math.Max(0, _blockBox.SelectedIndex));
            Changed();
        };
        _addressing.SelectionChanged += (_, _) =>
        {
            if (_filling)
                return;
            if (_addressing.SelectedIndex == 1)
            {
                // the CPC screen: 40 × 25 characters of 2 bytes × 8 lines (mode 1) from &C000
                _filling = true;
                _gridX.Value = 40;
                _gridY.Value = 25;
                _tileX.Value = 2;
                _tileY.Value = 8;
                _filling = false;
                _topLeft = _buffer != null ? 0 : 0xC000;
            }
            Changed();
        };
        foreach (NumericUpDown n in new[] { _zoom, _tileX, _tileY, _gridX, _gridY })
            n.ValueChanged += (_, _) => Changed();
        foreach (NumericUpDown n in new[] { _tileX, _tileY })
            n.ValueChanged += (_, _) =>
            {
                if (!_filling)
                    SetLast(_last);
            };   // number of tiles
        _hex.IsCheckedChanged += (_, _) =>
        {
            ShowAddress();
            ShowSelection();
            ShowStep();
            ShowMapFields();
        };
        _scroll.Scroll += (_, _) =>
        {
            if (!_filling)
                SetTopLeft((int)_scroll.Value);
        };
        _address.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyAddress();
                e.Handled = true;
            }
        };
        _address.LostFocus += (_, _) => ApplyAddress();
        _monitor.IsCheckedChanged += (_, _) =>
        {
            if (_monitor.IsChecked == true)
                _timer.Start();
            else
                _timer.Stop();
        };

        _grid.PointerOverByte += ShowCursor;
        _grid.TileClicked += (c, r) => SelectCell(c, r);
        _grid.KeyDown += OnGridKey;
        _grid.TileDoubleClicked += async (c, r) =>
        {
            SelectCell(c, r);
            await EditTile();
        };
        _viewer.AddHandler(PointerWheelChangedEvent, OnWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Button minus = new() { Content = "−1" };
        Button plus = new() { Content = "+1" };
        minus.Click += (_, _) => SetTopLeft(ScrollAddress - 1);
        plus.Click += (_, _) => SetTopLeft(ScrollAddress + 1);
        ToolTip.SetTip(minus, Lang.T("GraphicsExplorer.Address1Byte"));
        ToolTip.SetTip(plus, Lang.T("GraphicsExplorer.Address1Byte2"));
        _stepMinus.Click += (_, _) => SetTopLeft(ScrollAddress - Value(_step));
        _stepPlus.Click += (_, _) => SetTopLeft(ScrollAddress + Value(_step));
        _step.ValueChanged += (_, _) => ShowStep();
        ShowStep();
        _lines.IsCheckedChanged += (_, _) => _grid.ShowLines = _lines.IsChecked == true;
        ToolTip.SetTip(_lines, Lang.T("GraphicsExplorer.LinesAroundEachTile"));
        Button fit = new() { Content = Lang.T("GraphicsExplorer.Fit") };
        fit.Click += (_, _) => AutoSize();
        ToolTip.SetTip(fit, Lang.T("GraphicsExplorer.AsManyTilesAsWindowCanShow"));
        Button refresh = new() { Content = Lang.T("BasicDebugger.Refresh") };
        refresh.Click += async (_, _) =>
        {
            if (_source.SelectedIndex == 3)
                await LoadWholeDisk();      // the disk may have changed
            else if (_source.SelectedIndex == 4)
                await LoadCartridge();      // the cartridge may have changed
            else
                Refresh();
        };
        Button top = _topButton;
        top.Click += (_, _) =>
        {
            if (_selectedTile is int a && !_preview)
                SetTopLeft(a);
        };
        ToolTip.SetTip(top, Lang.T("GraphicsExplorer.SelectedTileBecomesFirstGrid"));
        Button memoryButton = new() { Content = Lang.T("ActionReplay.ShowMemory") };
        memoryButton.Click += async (_, _) => await ShowInDebugger();
        ToolTip.SetTip(memoryButton, Lang.T("GraphicsExplorer.BytesSelectedTileDebugger"));
        Button edit = new() { Content = Lang.T("GraphicsExplorer.EditTile") };
        edit.Click += async (_, _) => await EditTile();
        ToolTip.SetTip(edit, Lang.T("GraphicsExplorer.EditorSelectedTileDoubleClickTile"));
        Button save = new() { Content = Lang.T("GraphicsExplorer.SaveImage") };
        save.Click += async (_, _) => await SaveImage();
        Button copy = new() { Content = Lang.T("GraphicsExplorer.CopyImage") };
        copy.Click += async (_, _) => await CopyImage();

        WrapPanel options = new() { Margin = new Thickness(0, 0, 0, 2) };
        StackPanel Labeled(string label, Control c, double margin = 16) => new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, margin, 6),
            Children = { new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, c },
        };
        StackPanel Row(params Control[] c)
        {
            StackPanel p = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (Control x in c)
                p.Children.Add(x);
            return p;
        }
        TextBlock Text(string t) => new()
        {
            Text = t,
            VerticalAlignment = VerticalAlignment.Center
        };
        void Add(string label, Control c) => options.Children.Add(Labeled(label, c));
        Add(Lang.T("GraphicsExplorer.Mode"), _mode);
        Add(Lang.T("GraphicsExplorer.Addressing"), _addressing);
        Add(Lang.T("GraphicsExplorer.Access"), _memory);
        Add(Lang.T("GraphicsExplorer.Zoom"), _zoom);
        Add(Lang.T("GraphicsExplorer.Tile"), Row(_tileX, Text(Lang.T("GraphicsExplorer.Bytes")), _tileY, Text(Lang.T("GraphicsExplorer.Lines"))));
        options.Children.Add(new Border { Margin = new Thickness(0, 0, 16, 6), VerticalAlignment = VerticalAlignment.Center, Child = _lines });
        options.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 16, 6),
            Children = { _addressLabel, Row(_address, minus, plus, _hex) },
        });
        Add(Lang.T("GraphicsExplorer.Step"), Row(_step, Text(Lang.T("GraphicsExplorer.Bytes2")), _stepMinus, _stepPlus));

        // tab "Tuiles": the size of the grid
        WrapPanel tilesTab = new() { Margin = new Thickness(0, 6, 0, 0) };
        tilesTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.Grid2"), Row(_gridX, Text("×"), _gridY, fit)));

        // tab "Carte" (Mapper): the tiles of the map, its data and its size
        Button setFirst = new() { Content = Lang.T("GraphicsExplorer.ChosenTile") };
        Button setLast = new() { Content = Lang.T("GraphicsExplorer.ChosenTile") };
        Button setStart = new() { Content = Lang.T("GraphicsExplorer.ChosenTile") };
        setFirst.Click += (_, _) =>
        {
            if (_selectedTile is int a && !_preview)
                SetFirst(a);
        };
        setLast.Click += (_, _) =>
        {
            if (_selectedTile is int a && !_preview)
                SetLast(a);
        };
        setStart.Click += (_, _) =>
        {
            if (_selectedTile is int a && !_preview)
                SetMapStart(a);
        };
        ToolTip.SetTip(setFirst, Lang.T("GraphicsExplorer.SelectedTileTileNo0Map"));
        ToolTip.SetTip(setLast, Lang.T("GraphicsExplorer.SelectedTileLastTileMap"));
        ToolTip.SetTip(setStart, Lang.T("GraphicsExplorer.DataMapStartAddressSelectedTile"));
        WrapPanel mapTab = new() { Margin = new Thickness(0, 6, 0, 0) };
        mapTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.FirstTile"), Row(_firstBox, setFirst)));
        mapTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.LastTile"), Row(_lastBox, setLast)));
        mapTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.NumberTiles"), _nbTiles));
        mapTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.StartMap"), Row(_startBox, setStart)));
        mapTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.Size"), Row(_mapX, Text("×"), _mapY, Text(Lang.T("GraphicsExplorer.Cells")))));
        mapTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.Filling"), Row(_reverseX, _reverseY)));
        mapTab.Children.Add(Labeled(Lang.T("GraphicsExplorer.Indexing"), _indexing));
        mapTab.Children.Add(new Border { Margin = new Thickness(0, 0, 16, 6), Child = _previewButton });
        ToolTip.SetTip(_previewButton, Lang.T("GraphicsExplorer.ShowsMapEachCellTileWhoseNumberRead"));

        // the headers look like the buttons (grey background, as in the original)
        TabItem Tab(string header, Control content)
        {
            Border face = new()
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(14, 5),
                Child = new TextBlock { Text = header, FontSize = 14 },
            };
            face.Bind(Border.BackgroundProperty, face.GetResourceObservable("ButtonBackground"));
            return new TabItem { Header = face, Content = content, Padding = new Thickness(0, 0, 8, 0), MinHeight = 0 };
        }
        _tabs.ItemsSource = null;
        _tabs.Items.Add(Tab(Lang.T("GraphicsExplorer.Tiles"), tilesTab));
        _tabs.Items.Add(Tab(Lang.T("GraphicsExplorer.Map"), mapTab));
        _tabs.Margin = new Thickness(0, 0, 0, 6);
        _tabs.SelectionChanged += (_, e) =>
        {
            if (e.Source != _tabs)
                return;
            if (_tabs.SelectedIndex == 0 && _preview)
                SetPreview(false);
        };

        _firstBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyMapField(_firstBox);
                e.Handled = true;
            }
        };
        _lastBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyMapField(_lastBox);
                e.Handled = true;
            }
        };
        _startBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyMapField(_startBox);
                e.Handled = true;
            }
        };
        foreach (TextBox b in new[] { _firstBox, _lastBox, _startBox })
        {
            TextBox box = b;
            box.LostFocus += (_, _) => ApplyMapField(box);
        }
        _nbTiles.ValueChanged += (_, _) =>
        {
            if (_filling)
                return;
            SetLast(_first + (Value(_nbTiles) - 1) * TileBytes);
        };
        foreach (NumericUpDown n in new[] { _mapX, _mapY })
            n.ValueChanged += (_, _) =>
            {
                if (_preview)
                {
                    _selectedCell = -1;
                    Changed();
                }
            };
        _reverseX.IsCheckedChanged += (_, _) =>
        {
            if (_preview)
                Changed();
        };
        _reverseY.IsCheckedChanged += (_, _) =>
        {
            if (_preview)
                Changed();
        };
        _indexing.SelectionChanged += (_, _) =>
        {
            if (_preview)
                Changed();
        };
        _previewButton.Click += (_, _) => SetPreview(_previewButton.IsChecked == true);
        ShowMapFields();

        StackPanel blockPanel = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(16, 0, 0, 6),
            VerticalAlignment = VerticalAlignment.Top,
            Children = { new TextBlock { Text = Lang.T("Debugger.Memory"), VerticalAlignment = VerticalAlignment.Center }, _blockBox },
        };
        DockPanel firstRow = new();
        DockPanel.SetDock(blockPanel, Dock.Right);
        firstRow.Children.Add(blockPanel);
        firstRow.Children.Add(options);
        _diskFilePanel.Children.Add(new TextBlock { Text = Lang.T("GraphicsExplorer.Drive"), VerticalAlignment = VerticalAlignment.Center });
        _diskFilePanel.Children.Add(_drive);
        _diskFilePanel.Children.Add(_fileLabel);
        _diskFilePanel.Children.Add(_file);
        _pcFilePanel.Children.Add(_pcFileButton);
        _pcFilePanel.Children.Add(_pcFileName);
        StackPanel sourceRow = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 6),
            Children =
            {
                new TextBlock { Text = Lang.T("GraphicsExplorer.Source"), VerticalAlignment = VerticalAlignment.Center },
                _source,
                _diskFilePanel,
                _pcFilePanel,
                _sourceInfo,
            },
        };
        _sourceInfo.Margin = new Thickness(10, 0, 0, 0);
        StackPanel header = new() { Children = { sourceRow, PaletteRow(), firstRow, _tabs } };

        StackPanel info = new()
        {
            Margin = new Thickness(0, 6, 0, 0),
            Spacing = 6,
            Children =
            {
                new WrapPanel { Children = { _cursor, _tile, _screenMode } },
                new WrapPanel { Children = { refresh, _monitor, top, memoryButton, edit, save, copy } },
                _status,
            },
        };
        foreach (Control b in new Control[] { refresh, _monitor, top, memoryButton, edit, save, copy })
            b.Margin = new Thickness(0, 0, 8, 0);

        DockPanel root = new() { Margin = new Thickness(10) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(info, Dock.Bottom);
        DockPanel.SetDock(_scroll, Dock.Right);
        root.Children.Add(header);
        root.Children.Add(info);
        root.Children.Add(_scroll);
        root.Children.Add(_viewer);
        Content = root;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(20), DispatcherPriority.Background, (_, _) => Refresh());
        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            AutoSize();
            Refresh();
        }, DispatcherPriority.Loaded);
        // the colours given during the frame are noted while the window is open (choice of the lines)
        _runner.Post(m => m.WatchPaletteLines(true));
        Closed += (_, _) =>
        {
            _timer.Stop();
            _runner.Post(m => m.WatchPaletteLines(false));
        };
        ShowAddress();
    }

    /// <summary>The buttons of the step show it ("−16", "+16") in the base chosen.</summary>
    void ShowStep()
    {
        int n = Value(_step);
        string text = _hex.IsChecked == true ? $"&{n:X}" : n.ToString(CultureInfo.InvariantCulture);
        _stepMinus.Content = "−" + text;
        _stepPlus.Content = "+" + text;
        ToolTip.SetTip(_stepMinus, Lang.F("GraphicsExplorer.AddressFirstTileBytes", n));
        ToolTip.SetTip(_stepPlus, Lang.F("GraphicsExplorer.AddressFirstTileBytes2", n));
    }

    static NumericUpDown Number(int min, int max, int value) => new()
    {
        Minimum = min,
        Maximum = max,
        Value = value,
        Increment = 1,
        FormatString = "0",
        Width = 118,
    };

    static int Value(NumericUpDown n) => n.Value is decimal v ? (int)v : (int)n.Minimum;

    GraphicsLayout CurrentLayout() => new(_addressing.SelectedIndex == 1, Value(_tileX), Value(_tileY), Value(_gridX), Value(_gridY));

    GraphicsMemory Memory => (GraphicsMemory)Math.Max(0, _memory.SelectedIndex);

    // ------------------------------------------------------------------ test helpers
    public int TopLeftForTest => _topLeft;
    public int? SelectedTileForTest => _selectedTile;
    public GraphicsLayout LayoutForTest => _layout;
    public short[] DataForTest => _data;
    public void SetOptionsForTest(int mode, int addressing, int memory)
    {
        _mode.SelectedIndex = mode;
        _addressing.SelectedIndex = addressing;
        _memory.SelectedIndex = memory;
    }
    public void SetSizesForTest(int zoom, int tileX, int tileY, int gridX, int gridY)
    {
        _filling = true;
        _zoom.Value = zoom;
        _tileX.Value = tileX;
        _tileY.Value = tileY;
        _gridX.Value = gridX;
        _gridY.Value = gridY;
        _filling = false;
        Changed();
    }
    public void ClickTileForTest(int col, int row) => SelectCell(col, row);
    public void SetTopLeftForTest(int address) => SetTopLeft(address);
    public void SetLinesForTest(bool on) => _lines.IsChecked = on;
    public void SetMapForTest(int first, int tiles, int start, int mapX, int mapY, MapIndexing indexing, bool revX, bool revY)
    {
        _filling = true;
        _mapX.Value = mapX;
        _mapY.Value = mapY;
        _indexing.SelectedIndex = (int)indexing;
        _reverseX.IsChecked = revX;
        _reverseY.IsChecked = revY;
        _filling = false;
        _first = first;
        _mapStart = start;
        ShowMapFields();
        _nbTiles.Value = tiles;
    }
    public void SetPreviewForTest(bool on) => SetPreview(on);
    public void SetBlockForTest(int block) => _blockBox.SelectedIndex = block;
    public void SetSourceForTest(int source) => _source.SelectedIndex = source;
    public void SetDriveForTest(int drive) => _drive.SelectedIndex = drive;
    public void SelectFileForTest(int index) => _file.SelectedIndex = index;
    public Task LoadPcFileForTest(string path) => LoadPcFile(path);
    public (string[] Files, int Selected, int Length, string Info) SourceStateForTest =>
        ((string[])_file.ItemsSource ?? [], _file.SelectedIndex, _buffer?.Length ?? -1, _sourceInfo.Text);
    public (int Block, string[] Items, bool AccessEnabled, int Access) BlockStateForTest => (_block, (string[])_blockBox.ItemsSource, _memory.IsEnabled, _memory.SelectedIndex);
    public void SelectCellForTest(int c, int r) => SelectCell(c, r);
    public int[] MapTilesForTest => _mapTiles;
    public (int First, int Last, int Start, int Tiles) MapFieldsForTest => (_first, _last, _mapStart, Value(_nbTiles));
    public void StepForTest(int step, bool forward)
    {
        _step.Value = step;
        (forward ? _stepPlus : _stepMinus).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }
    public void ShowCursorForTest(int c, int r, int x, int y) => ShowCursor(c, r, x, y);
    public string InfoForTest => $"{_cursor.Text} | {_tile.Text} | {_screenMode.Text} | {_status.Text}";
    public Task WaitIdleForTest() => Task.Run(async () =>
    {
        while (_busy)
            await Task.Delay(10);
    });
    public (uint[] Pixels, int Width, int Height) ImageForTest() => TileGridView.RenderImage(_layout, _drawMode, _data, _pens);

    // ------------------------------------------------------------------ refresh
    void Changed()
    {
        if (_filling)
            return;
        Refresh();
    }

    /// <summary>Reads the tiles on the emulation thread and draws them (again at once if asked meanwhile).</summary>
    void Refresh()
    {
        if (_busy)
        {
            _again = true;
            return;
        }
        _busy = true;
        GraphicsLayout layout = CurrentLayout();
        GraphicsMemory memory = Memory;
        int choice = _mode.SelectedIndex;
        int topLeft = _topLeft;
        bool preview = _preview;
        if (preview)
            layout = layout with
            {
                Cols = Value(_mapX),
                Rows = Value(_mapY)
            };
        int first = _first, tiles = Math.Max(1, Value(_nbTiles)), start = _mapStart;
        bool revX = _reverseX.IsChecked == true, revY = _reverseY.IsChecked == true;
        MapIndexing indexing = (MapIndexing)Math.Max(0, _indexing.SelectedIndex);
        int block = _block;
        byte[] buffer = _buffer;
        int span = PaletteSpanIndex;
        _runner.InvokeAsync(m =>
        {
            int blocks = Blocks(m, buffer);
            (int[] Rgb, int[] Hw, int Border) colours = m.PaletteOfSpan(span);
            int b = block < blocks ? block : 0;
            (Func<int, byte> read, int sourceMax) = Reader(m, memory, b, buffer);
            int max = Math.Max(0, sourceMax);
            int top = Math.Clamp(topLeft, 0, max);
            GraphicsMap map = preview ? GraphicsReader.ReadMap(read, sourceMax, layout, first, tiles, start, revX, revY, indexing) : null;
            return (Data: map?.Data ?? GraphicsReader.ReadTiles(read, sourceMax, layout, top), Map: map, Pens: colours.Rgb, Mode: m.ScreenMode,
                    Max: max, Top: top, Blocks: blocks, Hw: colours.Hw, Border: colours.Border, Spans: m.PaletteSpans());
        }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
        {
            _busy = false;
            if (!ReferenceEquals(buffer, _buffer))
            {
                // the source changed meanwhile: its blocks are not those read
                _again = false;
                Refresh();
                return;
            }
            if (t.IsCompletedSuccessfully && t.Result.Data != null)
            {
                (short[] Data, GraphicsMap Map, int[] Pens, int Mode, int Max, int Top, int Blocks, int[] Hw, int Border, List<PaletteSpan> Spans) r = t.Result;
                UpdateBlocks(r.Blocks);
                ShowPaletteLines(r.Spans);
                _data = r.Data;
                CpcColours(r.Pens, r.Hw, r.Border);
                _max = r.Max;
                if (_topLeft == topLeft)
                    _topLeft = r.Top;
                if (preview != _preview)
                {
                    _busy = false;
                    Refresh();
                    return;
                }       // mode changed meanwhile
                _mapTiles = r.Map?.Tiles ?? [];
                _mapAddresses = r.Map?.Addresses ?? [];
                _layout = layout;
                _drawMode = choice <= 0 ? r.Mode : choice - 1;
                _screenMode.Text = Lang.F("GraphicsExplorer.ScreenMode2", r.Mode);
                _grid.SetContent(layout, Value(_zoom), _drawMode, _data, _pens, SelectedIndex());
                UpdateScroll();
                ShowAddress();
                ShowSelection();
            }
            else
                _status.Text = Lang.T("ActionReplay.NoMachineRunning");
            if (_again)
            {
                _again = false;
                Refresh();
            }
        }));
    }

    /// <summary>Index in the grid of the tile selected, -1 if it is not shown.</summary>
    int SelectedIndex()
    {
        if (_preview)
            return _selectedCell < _layout.Cols * _layout.Rows ? _selectedCell : -1;
        if (_selectedTile is not int a)
            return -1;
        for (int r = 0; r < _layout.Rows; r++)
            for (int c = 0; c < _layout.Cols; c++)
                if (_layout.TileAddress(_topLeft, c, r) == a)
                    return r * _layout.Cols + c;
        return -1;
    }

    void UpdateScroll()
    {
        _filling = true;
        _scroll.Maximum = _max;
        int page = _preview ? _layout.Cols * _layout.Rows : _layout.PageSize;
        _scroll.ViewportSize = Math.Max(1, page);
        _scroll.SmallChange = Math.Max(1, _preview ? _layout.Cols : _layout.SmallChange);
        _scroll.LargeChange = Math.Max(1, page);
        _scroll.Value = Math.Clamp(ScrollAddress, 0, _max);
        _filling = false;
    }

    /// <summary>Address moved by the scroll bar and the buttons: top-left tile, or start of the map in preview.</summary>
    int ScrollAddress => _preview ? _mapStart : _topLeft;

    void SetTopLeft(int address)
    {
        address = Math.Clamp(address, 0, _max);
        if (address == ScrollAddress)
            return;
        if (_preview)
        {
            _mapStart = address;
            ShowMapFields();
        }
        else
            _topLeft = address;
        ShowAddress();
        Refresh();
    }

    /// <summary>As many tiles as the window can show (PanelButtonGridAutoSizeClick).</summary>
    void AutoSize()
    {
        Size size = _viewer.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
            return;
        int border = _lines.IsChecked == true ? 2 : 0;
        int cw = 8 * Value(_zoom) * Value(_tileX) + border, ch = 2 * Value(_zoom) * Value(_tileY) + border;
        _filling = true;
        _gridX.Value = Math.Clamp((int)(size.Width / cw), 1, 256);
        _gridY.Value = Math.Clamp((int)(size.Height / ch), 1, 256);
        _filling = false;
        Refresh();
    }

    // ------------------------------------------------------------------ addresses
    string Format(int value) => _hex.IsChecked == true ? (_max > 0xFFFF ? $"&{value:X5}" : $"&{value:X4}") : value.ToString(CultureInfo.InvariantCulture);

    void ShowAddress()
    {
        if (!_address.IsFocused)
            _address.Text = Format(ScrollAddress);
    }

    void ApplyAddress()
    {
        if (TryParse(_address.Text, out int a))
            SetTopLeft(a);
        else
            _status.Text = Lang.T("Debugger.InvalidAddress");
        _address.Text = Format(ScrollAddress);
    }

    bool TryParse(string text, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string t = text.Trim();
        bool hex = _hex.IsChecked == true;
        if (t.StartsWith('&') || t.StartsWith('#') || t.StartsWith('$'))
        {
            t = t[1..];
            hex = true;
        }
        else if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            t = t[2..];
            hex = true;
        }
        return int.TryParse(t, hex ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
               && value >= 0 && value <= _max;
    }

    void ShowCursor(int col, int row, int x, int y)
    {
        if (col < 0 || x < 0 || col >= _layout.Cols || row >= _layout.Rows)
        {
            _cursor.Text = "";
            return;
        }
        int cell = row * _layout.Cols + col;
        int tile = _preview ? (cell < _mapTiles.Length && _mapTiles[cell] >= 0 ? _first + _mapTiles[cell] * _layout.TileBytes : -1)
                            : _layout.TileAddress(_topLeft, col, row);
        if (tile < 0)
        {
            _cursor.Text = "";
            return;
        }
        int address = _layout.ByteAddress(tile, x, y);
        int i = ((row * _layout.Cols + col) * _layout.TileY + y) * _layout.TileX + x;
        short d = i < _data.Length ? _data[i] : (short)-1;
        _cursor.Text = (d < 0 ? Lang.F("GraphicsExplorer.Cursor", Format(address)) : Lang.F("GraphicsExplorer.Cursor2", Format(address), Format8(d)))
                       + SectorText(address) + BankText(address);
    }

    string Format8(int value) => _hex.IsChecked == true ? $"&{value:X2} ({value})" : $"{value} (&{value:X2})";

    void ShowSelection()
    {
        if (_preview)
        {
            int c = _selectedCell;
            if (c < 0 || c >= _mapTiles.Length)
            {
                _tile.Text = Lang.T("GraphicsExplorer.CellClickCell");
                return;
            }
            int cols = Math.Max(1, _layout.Cols);
            _tile.Text = _mapTiles[c] < 0
                ? Lang.F("GraphicsExplorer.CellEmpty", c % cols, c / cols)
                : Lang.F("GraphicsExplorer.CellTileNoData", c % cols, c / cols, _mapTiles[c], Format(_first + _mapTiles[c] * _layout.TileBytes), Format(_mapAddresses[c]));
            return;
        }
        if (_selectedTile is not int a)
        {
            _tile.Text = Lang.T("GraphicsExplorer.TileClickTile");
            return;
        }
        // number from the first tile of the map (TFormGraphicsExplorer::SetTileAddress)
        int index = TileBytes > 0 && a >= _first ? (a - _first) / TileBytes : -1;
        _tile.Text = (index >= 0 ? Lang.F("GraphicsExplorer.TileNo", Format(a), index) : Lang.F("GraphicsExplorer.Tile2", Format(a)))
                     + SectorText(a) + BankText(a);
    }

    /// <summary>Selects a cell of the grid: a tile, or in preview a cell of the map (and the tile it shows).</summary>
    void SelectCell(int c, int r)
    {
        int cell = r * _layout.Cols + c;
        if (_preview)
        {
            _selectedCell = cell;
            _selectedTile = cell < _mapTiles.Length && _mapTiles[cell] >= 0 ? _first + _mapTiles[cell] * _layout.TileBytes : null;
        }
        else
            _selectedTile = _layout.TileAddress(_topLeft, c, r);
        _grid.Selected = cell;
        ShowSelection();
    }

    // ------------------------------------------------------------------ sources
    /// <summary>Reads a byte of the source (on the emulation thread), and the highest address of the block.</summary>
    static (Func<int, byte> Read, int Max) Reader(CpcMachine m, GraphicsMemory memory, int block, byte[] buffer)
    {
        if (buffer != null)
            return (a => GraphicsReader.Read(buffer, block, a), GraphicsReader.Max(buffer, block));
        return (a => m.ReadGraphics(memory, a, block), m.GraphicsMemoryMax(memory, block));
    }

    static int Blocks(CpcMachine m, byte[] buffer) => buffer != null ? GraphicsReader.Blocks(buffer) : m.RamBlocks;

    async Task SourceChanged()
    {
        int source = _source.SelectedIndex;
        _diskFilePanel.IsVisible = source == 1 || source == 3;
        _fileLabel.IsVisible = _file.IsVisible = source == 1;
        _pcFilePanel.IsVisible = source == 2;
        switch (source)
        {
            case 3:
                await LoadWholeDisk();
                break;
            case 4:
                await LoadCartridge();
                break;
            case 1:
                await FillFiles();
                break;
            case 2:
                if (_pcPath == null)
                {
                    SetBuffer([], "");
                    await ChoosePcFile();
                }
                else
                    await LoadPcFile(_pcPath);
                break;
            default:
                SetBuffer(null, "");
                break;
        }
    }

    async Task ChoosePcFile()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("GraphicsExplorer.SourcePcFile"),
            AllowMultiple = false,
        });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path != null)
            await LoadPcFile(path);
    }

    /// <summary>
    /// Loads a file of the PC: its data without the AMSDOS header when it has one (checksum right), the whole file
    /// otherwise (at most 4 MB).
    /// </summary>
    async Task LoadPcFile(string path)
    {
        if (_source.SelectedIndex != 2)
            return;
        byte[] raw;
        try
        {
            if (new FileInfo(path).Length > PcFileMax)
            {
                SetBuffer([], Lang.F("GraphicsExplorer.FileTooBig", PcFileMax / (1024 * 1024)));
                return;
            }
            raw = await File.ReadAllBytesAsync(path);
        }
        catch (Exception ex)
        {
            SetBuffer([], ex.Message);
            return;
        }
        _pcPath = path;
        _pcFileName.Text = Path.GetFileName(path);
        ToolTip.SetTip(_pcFileName, path);
        AmsdosHeader header = AmsdosHeader.Read(raw);
        if (header != null)
        {
            byte[] data = raw[128..(128 + Math.Min(header.Length, raw.Length - 128))];
            SetBuffer(data, Lang.F("GraphicsExplorer.FileInfoHeader", data.Length, Format(header.Load), header.TypeName));
        }
        else
            SetBuffer(raw, Lang.F("GraphicsExplorer.FileInfoRaw", raw.Length));
    }

    /// <summary>
    /// Lists the files of the disk of the drive chosen, read with the format of the disk (DATA, SYSTEM, ROMDOS D10),
    /// then loads the one chosen (the same as before when it is still there).
    /// </summary>
    async Task FillFiles(bool keepBuffer = false)
    {
        DiskDrive drive = (DiskDrive)Math.Max(0, _drive.SelectedIndex);
        (string Error, string[] Keys, string[] Names) r = await _runner.InvokeAsync(m =>
        {
            if (!m.IsDiskInserted(drive))
                return (Lang.F("GraphicsExplorer.NoDiskInDrive", drive), (string[])[], (string[])[]);
            AmsdosFileSystem fs = m.OpenFileSystem(drive, m.DetectAmsdosFormat(drive));
            if (fs == null)
                return (Lang.T("GraphicsExplorer.DiskFormatUnknown"), [], []);
            AmsdosFile[] files = fs.Files.OrderBy(f => f.User).ThenBy(f => f.FullName, StringComparer.Ordinal).ToArray();
            return (files.Length == 0 ? Lang.T("GraphicsExplorer.NoFileOnDisk") : null,
                files.Select(f => f.Key).ToArray(),
                files.Select(f => (f.User != 0 ? $"{f.User}:" : "") + $"{f.FullName}  ({f.SizeKB} K)").ToArray());
        });
        if (r.Keys == null)
        {
            _sourceInfo.Text = Lang.T("ActionReplay.NoMachineRunning");
            return;
        }
        string previous = _file.SelectedIndex >= 0 && _file.SelectedIndex < _fileKeys.Length ? _fileKeys[_file.SelectedIndex] : null;
        _fillingFiles = true;
        _fileKeys = r.Keys;
        _file.ItemsSource = r.Names;
        int index = previous != null ? Array.IndexOf(r.Keys, previous) : -1;
        _file.SelectedIndex = index >= 0 ? index : r.Keys.Length > 0 ? 0 : -1;
        _fillingFiles = false;
        if (r.Error != null)
        {
            SetBuffer([], r.Error);
            return;
        }
        if (!keepBuffer || index < 0 || _buffer == null)
            await LoadDiskFile();
    }

    /// <summary>Loads the bytes of the file chosen (without its AMSDOS header).</summary>
    async Task LoadDiskFile()
    {
        int i = _file.SelectedIndex;
        if (_source.SelectedIndex != 1 || i < 0 || i >= _fileKeys.Length)
            return;
        string key = _fileKeys[i];
        DiskDrive drive = (DiskDrive)Math.Max(0, _drive.SelectedIndex);
        (byte[] Data, AmsdosHeader Header) r = await _runner.InvokeAsync(m =>
        {
            AmsdosFileSystem fs = m.OpenFileSystem(drive, m.DetectAmsdosFormat(drive));
            AmsdosFile f = fs?.Files.FirstOrDefault(x => x.Key == key);
            if (f == null)
                return (null, null);
            return (fs.ReadFile(f, false), fs.ReadHeader(f));
        });
        if (r.Data == null)
        {
            SetBuffer([], Lang.T("GraphicsExplorer.FileNotFound"));
            return;
        }
        string info = r.Header != null
            ? Lang.F("GraphicsExplorer.FileInfoHeader", r.Data.Length, Format(r.Header.Load), r.Header.TypeName)
            : Lang.F("GraphicsExplorer.FileInfo", r.Data.Length);
        SetBuffer(r.Data, info);
    }

    /// <summary>The whole disk of the drive chosen: its sectors track after track, side 0 then 1, sorted by ID.</summary>
    async Task LoadWholeDisk()
    {
        if (_source.SelectedIndex != 3)
            return;
        DiskDrive drive = (DiskDrive)Math.Max(0, _drive.SelectedIndex);
        (DiskDump Dump, bool Ok) r = await _runner.InvokeAsync(m => (m.ReadWholeDisk(drive), true));
        if (!r.Ok)
        {
            SetBuffer([], Lang.T("ActionReplay.NoMachineRunning"));
            return;
        }
        if (r.Dump == null)
        {
            SetBuffer([], Lang.F("GraphicsExplorer.NoDiskInDrive", drive));
            return;
        }
        SetBuffer(r.Dump.Data, Lang.F("GraphicsExplorer.WholeDiskInfo", r.Dump.Data.Length, r.Dump.Tracks, r.Dump.Sides, r.Dump.Sectors.Length));
        _diskSectors = r.Dump.Sectors;
    }

    bool _quietSource;

    /// <summary>
    /// The source Cartouche from a byte of it (the button of the explorer of the cartridge): its block of 64 KB, the
    /// first tile there.
    /// </summary>
    public async Task ShowCartridge(int offset)
    {
        _quietSource = true;
        _source.SelectedIndex = 4;
        _quietSource = false;
        await SourceChanged();
        if (_buffer == null || offset >= _buffer.Length)
            return;
        SetBlock(offset >> 16);
        _topLeft = offset & 0xFFFF;
        ShowAddress();
        Refresh();
    }

    /// <summary>The cartridge of the CPC+: all its banks one after the other (those of all its blocks or groups).</summary>
    async Task LoadCartridge()
    {
        if (_source.SelectedIndex != 4)
            return;
        (byte[] Data, string Path, bool Ok) r = await _runner.InvokeAsync(m => (m.ReadCartridgeBanks(), m.CartridgePath, true));
        if (!r.Ok)
        {
            SetBuffer([], Lang.T("ActionReplay.NoMachineRunning"));
            return;
        }
        if (r.Data == null)
        {
            SetBuffer([], Lang.T("GraphicsExplorer.NoCartridge"));
            return;
        }
        string name = Cartridge.BuiltInLabel(r.Path) ?? System.IO.Path.GetFileName(MediaArchive.DisplayName(r.Path ?? ""));
        SetBuffer(r.Data, Lang.F("GraphicsExplorer.CartridgeInfo", name, r.Data.Length / 16384, r.Data.Length / 1024));
    }

    /// <summary>For a cartridge, the bank of a byte of the source: " · banque 3 + &amp;1234".</summary>
    string BankText(int address)
    {
        if (_source.SelectedIndex != 4 || _buffer == null)
            return "";
        int offset = _block * 0x10000 + address;
        return " · " + Lang.F("GraphicsExplorer.BankPosition", offset / 16384, Format8Short(offset % 16384));
    }

    /// <summary>For a whole disk, where a byte of the source is: " · piste 3, face 0, secteur &amp;C4 + &amp;12".</summary>
    string SectorText(int address)
    {
        if (_diskSectors == null || _diskSectors.Length == 0)
            return "";
        int offset = _block * 0x10000 + address;
        int lo = 0, hi = _diskSectors.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_diskSectors[mid].Offset <= offset)
                lo = mid;
            else
                hi = mid - 1;
        }
        DiskDumpSector s = _diskSectors[lo];
        if (offset < s.Offset || offset >= s.Offset + s.Size)
            return "";
        return " · " + Lang.F("GraphicsExplorer.SectorPosition", s.Track, s.Side, $"&{s.R:X2}", Format8Short(offset - s.Offset));
    }

    string Format8Short(int value) => _hex.IsChecked == true ? $"&{value:X}" : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Bytes of the source (null: the memory of the CPC); the grid starts again at their beginning.</summary>
    void SetBuffer(byte[] buffer, string info)
    {
        _diskSectors = null;
        bool wasRam = _buffer == null;
        _buffer = buffer;
        _sourceInfo.Text = info;
        _selectedTile = null;
        _selectedCell = -1;
        _blocks = -1;                    // the list of the blocks follows the source
        SetBlock(0);
        if (buffer != null)
            _topLeft = 0;
        else if (!wasRam)
            _topLeft = _addressing.SelectedIndex == 1 ? 0xC000 : 0;
        Refresh();
    }

    // ------------------------------------------------------------------ blocks of 64 KB
    /// <summary>Block of 64 KB chosen; beyond the first one the RAM is read directly (the Z80 does not see it).</summary>
    void SetBlock(int block)
    {
        _block = block;
        _fillingBlocks = true;
        _blockBox.SelectedIndex = block;
        if (block > 0)
            _memory.SelectedIndex = 2;
        _memory.IsEnabled = block == 0 && _buffer == null;
        _fillingBlocks = false;
    }

    /// <summary>The list follows the RAM of the machine (464: 0 - 64; 6128: 0 - 64, 64 - 128; extensions: more).</summary>
    void UpdateBlocks(int blocks)
    {
        if (blocks == _blocks)
            return;
        _blocks = blocks;
        _fillingBlocks = true;
        _blockBox.ItemsSource = Enumerable.Range(0, blocks).Select(i => $"{i * 64} - {i * 64 + 64}").ToArray();
        _fillingBlocks = false;
        bool lost = _block >= blocks;
        SetBlock(lost ? 0 : _block);
        if (lost)
            Refresh();
    }

    // ------------------------------------------------------------------ mapper
    int TileBytes => Math.Max(1, Value(_tileX) * Value(_tileY));

    void ShowMapFields()
    {
        _filling = true;
        if (!_firstBox.IsFocused)
            _firstBox.Text = Format(_first);
        if (!_lastBox.IsFocused)
            _lastBox.Text = Format(_last);
        if (!_startBox.IsFocused)
            _startBox.Text = Format(_mapStart);
        _nbTiles.Value = _last >= _first ? 1 + (_last - _first) / TileBytes : 1;
        _filling = false;
    }

    void SetFirst(int address)
    {
        _first = Math.Clamp(address, 0, _max);
        MapChanged();
    }
    void SetLast(int address)
    {
        _last = Math.Clamp(address, 0, _max);
        MapChanged();
    }

    void SetMapStart(int address)
    {
        _mapStart = Math.Clamp(address, 0, _max);
        if (_preview)
            ShowAddress();
        MapChanged();
    }

    void MapChanged()
    {
        ShowMapFields();
        ShowSelection();
        if (_preview)
            Refresh();
    }

    void ApplyMapField(TextBox box)
    {
        int current = box == _firstBox ? _first : box == _lastBox ? _last : _mapStart;
        if (!TryParse(box.Text, out int a))
        {
            if (box.Text != Format(current))
                _status.Text = Lang.T("Debugger.InvalidAddress");
            box.Text = Format(current);
            return;
        }
        if (a == current)
            return;
        if (box == _firstBox)
            SetFirst(a);
        else if (box == _lastBox)
            SetLast(a);
        else
            SetMapStart(a);
    }

    /// <summary>Map preview on or off (PanelButtonMapPreviewClick): the grid shows the map, the scroll bar moves its start.</summary>
    void SetPreview(bool on)
    {
        _preview = on;
        _previewButton.IsChecked = on;
        if (on)
            _tabs.SelectedIndex = 1;
        _selectedCell = -1;
        if (on)
            _selectedTile = null;
        _grid.Selected = -1;
        _addressLabel.Text = on ? Lang.T("GraphicsExplorer.StartMap") : Lang.T("GraphicsExplorer.TopLeft");
        _topButton.IsEnabled = !on;
        Title = on ? Lang.T("GraphicsExplorer.GraphicsExplorerMapPreview") : Lang.T("GraphicsExplorer.GraphicsExplorer");
        ShowAddress();
        ShowSelection();
        Refresh();
    }

    // ------------------------------------------------------------------ keyboard and wheel
    void OnWheel(object sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Delta.Y == 0)
            return;
        int step = Math.Max(1, _layout.SmallChange) * (e.Delta.Y > 0 ? -1 : 1);
        SetTopLeft(ScrollAddress + step);
        e.Handled = true;
    }

    void OnGridKey(object sender, KeyEventArgs e)
    {
        int page = Math.Max(1, _preview ? _layout.Cols * _layout.Rows : _layout.PageSize);
        switch (e.Key)
        {
            case Key.PageUp:
                SetTopLeft(ScrollAddress - page);
                break;
            case Key.PageDown:
                SetTopLeft(ScrollAddress + page);
                break;
            case Key.Left:
            case Key.Right:
            case Key.Up:
            case Key.Down:
                {
                    int i = Math.Max(0, SelectedIndex());
                    int c = i % Math.Max(1, _layout.Cols), r = i / Math.Max(1, _layout.Cols);
                    if (e.Key == Key.Left)
                        c--;
                    if (e.Key == Key.Right)
                        c++;
                    if (e.Key == Key.Up)
                        r--;
                    if (e.Key == Key.Down)
                        r++;
                    c = Math.Clamp(c, 0, _layout.Cols - 1);
                    r = Math.Clamp(r, 0, _layout.Rows - 1);
                    SelectCell(c, r);
                    break;
                }
            default:
                return;
        }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ actions
    async Task ShowInDebugger()
    {
        if (_buffer != null)
        {
            _status.Text = Lang.T("GraphicsExplorer.DebuggerCpcMemoryOnly");
            return;
        }
        if (_preview)
        {
            // as the original: the data of the cell in the map
            if (_selectedCell < 0 || _selectedCell >= _mapAddresses.Length || _mapAddresses[_selectedCell] < 0)
            {
                _status.Text = Lang.T("GraphicsExplorer.SelectCellFirst");
                return;
            }
            int m = _mapAddresses[_selectedCell];
            if (m > 0xFFFF)
            {
                _status.Text = Lang.F("GraphicsExplorer.Beyond64KBDebuggerShowsMemorySeenZ80", Format(m));
                return;
            }
            await _main.OpenMemory().ShowMemory((ushort)m, Lang.T("GraphicsExplorer.CellMap"), _block);
            return;
        }
        if (_selectedTile is not int a)
        {
            _status.Text = Lang.T("GraphicsExplorer.SelectTileFirst");
            return;
        }
        if (a > 0xFFFF)
        {
            _status.Text = Lang.F("GraphicsExplorer.Beyond64KBDebuggerShowsMemorySeenZ80", Format(a));
            return;
        }
        await _main.OpenMemory().ShowMemory((ushort)a, Lang.T("GraphicsExplorer.Tile3"), _block);
    }

    /// <summary>For the tests: the editor of the tile selected, opened (not modal) and the way to finish it.</summary>
    public TileEditorWindow OpenEditorForTest(out Func<byte[], Task> apply)
    {
        TileEditorWindow editor = null;
        Func<byte[], Task> a = null;
        _editorForTest = (w, ap) =>
        {
            editor = w;
            a = ap;
        };
        _ = EditTile();
        while (editor == null)
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        apply = a;
        return editor;
    }
    Action<TileEditorWindow, Func<byte[], Task>> _editorForTest;

    /// <summary>
    /// Opens the editor of the tile selected (TFormGraphicsExplorer::EditTile): its bytes are read, edited, and
    /// written in the same memory with "Appliquer" (bytes beyond the memory left as they are).
    /// </summary>
    async Task EditTile()
    {
        if (_selectedTile is not int tile)
        {
            _status.Text = Lang.T("GraphicsExplorer.SelectTileFirst");
            return;
        }
        GraphicsLayout layout = _layout;
        GraphicsMemory memory = Memory;
        int block = _block;
        byte[] buffer = _buffer;
        int span = PaletteSpanIndex;
        (byte[] Bytes, int[] Pens, int[] Hw) r = await _runner.InvokeAsync(m =>
        {
            (Func<int, byte> read, int max) = Reader(m, memory, block, buffer);
            byte[] bytes = new byte[layout.TileBytes];
            for (int y = 0; y < layout.TileY; y++)
                for (int x = 0; x < layout.TileX; x++)
                {
                    int a = layout.ByteAddress(tile, x, y);
                    bytes[y * layout.TileX + x] = a <= max ? read(a) : (byte)0;
                }
            (int[] Rgb, int[] Hw, int Border) colours = m.PaletteOfSpan(span);
            return (Bytes: bytes, Pens: colours.Rgb, Hw: colours.Hw);
        });
        if (r.Bytes == null)
        {
            _status.Text = Lang.T("ActionReplay.NoMachineRunning");
            return;
        }
        // with the colours chosen, the editor changes them (not those of the CPC)
        TileEditorWindow editor = _ownPalette
            ? new(_runner, Format(tile), r.Bytes, _drawMode, layout.TileX, layout.TileY, _pens, _hw, SetOwnInkForEditor) { Icon = Icon }
            : new(_runner, Format(tile), r.Bytes, _drawMode, layout.TileX, layout.TileY, r.Pens, r.Hw) { Icon = Icon };
        async Task Apply(byte[] result)
        {
            if (result == null)
                return;
            await _runner.InvokeAsync(m =>
            {
                int max = buffer != null ? GraphicsReader.Max(buffer, block) : m.GraphicsMemoryMax(memory, block);
                for (int y = 0; y < layout.TileY; y++)
                    for (int x = 0; x < layout.TileX; x++)
                    {
                        int a = layout.ByteAddress(tile, x, y);
                        if (a > max)
                            continue;
                        if (buffer != null)
                            buffer[block * 0x10000 + a] = result[y * layout.TileX + x];
                        else
                            m.WriteGraphics(memory, a, result[y * layout.TileX + x], block);
                    }
                return 0;
            });
            _status.Text = Lang.F(buffer != null ? "GraphicsExplorer.TileWrittenCopy" : "GraphicsExplorer.TileWrittenBytes", Format(tile), layout.TileBytes);
            Refresh();
        }
        if (_editorForTest != null)
        {
            _editorForTest(editor, Apply);
            _editorForTest = null;
            return;
        }
        byte[] result = await editor.ShowDialog<byte[]>(this);
        await Apply(result);
        Refresh();          // the colours may have changed
    }

    SKBitmap ToBitmap()
    {
        (uint[] pixels, int w, int h) = TileGridView.RenderImage(_layout, _drawMode, _data, _pens);
        return ToBitmap(pixels, w, h);
    }

    /// <summary>An image 0x00RRGGBB as a bitmap of Skia (null if empty).</summary>
    internal static SKBitmap ToBitmap(uint[] pixels, int w, int h)
    {
        if (w == 0 || h == 0)
            return null;
        SKBitmap bitmap = new(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        unsafe
        {
            Span<uint> span = new((void*)bitmap.GetPixels(), w * h);
            for (int i = 0; i < span.Length; i++)
                span[i] = pixels[i] | 0xFF000000;
        }
        return bitmap;
    }

    /// <summary>
    /// Puts an image in the clipboard; returns the message to show. On Windows the image goes as a DIB (and PNG),
    /// the format of Paint and the other programs; elsewhere through Avalonia (PNG).
    /// </summary>
    static Bitmap s_clipboardImage;

    internal static async Task<string> CopyToClipboard(Visual owner, uint[] pixels, int w, int h)
    {
        try
        {
            // (the window, or on Android the view in the main view: the clipboard is that of its TopLevel)
            TopLevel window = TopLevel.GetTopLevel(owner);
            if (window == null)
                return Lang.T("GraphicsExplorer.ClipboardUnavailable");
            using SKBitmap bitmap = ToBitmap(pixels, w, h);
            if (bitmap == null)
                return Lang.T("GraphicsExplorer.NothingCopy");
            using SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            byte[] png = data.ToArray();
            if (OperatingSystem.IsWindows())
            {
                IntPtr handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                WindowsClipboard.SetImage(handle, pixels, w, h, png);
            }
            else
            {
                if (window.Clipboard == null)
                    return Lang.T("GraphicsExplorer.ClipboardUnavailable");
                // Linux (X11): the image is read when another program asks for it, so it is kept (not disposed)
                // until the next copy
                using MemoryStream stream = new(png);
                Bitmap image = new(stream);
                await window.Clipboard.SetBitmapAsync(image);
                Bitmap previous = s_clipboardImage;
                s_clipboardImage = image;
                previous?.Dispose();
            }
            return Lang.F("GraphicsExplorer.ImageCopiedClipboard", w, h);
        }
        catch (Exception ex)
        {
            return Lang.F("GraphicsExplorer.CannotCopyImage", ex.Message);
        }
    }

    async Task SaveImage()
    {
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("GraphicsExplorer.SaveImageTiles"),
            SuggestedFileName = Lang.F("GraphicsExplorer.TilesPng", _topLeft),
            DefaultExtension = "png",
            FileTypeChoices = new[] { new FilePickerFileType(Lang.T("Main.PNGImage")) { Patterns = new[] { "*.png" } } },
            ShowOverwritePrompt = true,
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        try
        {
            using SKBitmap bitmap = ToBitmap();
            if (bitmap == null)
                return;
            using SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            await File.WriteAllBytesAsync(path, data.ToArray());
            _status.Text = Lang.F("GraphicsExplorer.ImageSaved", bitmap.Width, bitmap.Height, path);
        }
        catch (Exception ex)
        {
            _status.Text = Lang.F("GraphicsExplorer.CannotSaveImage", ex.Message);
        }
    }

    async Task CopyImage()
    {
        (uint[] pixels, int w, int h) = TileGridView.RenderImage(_layout, _drawMode, _data, _pens);
        _status.Text = await CopyToClipboard(this, pixels, w, h);
    }
}
