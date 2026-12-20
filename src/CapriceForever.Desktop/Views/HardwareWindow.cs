// Window showing the state of one CPC chip (CRTC, Gate Array, PPI, PSG, FDC, ASIC), refreshed 5 times a second.
// The values that changed since the previous different state are shown in colour (useful step by step).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class HardwareWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Changed = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40));

    public static string TitleOf(HardwareComponent c) => c switch
    {
        HardwareComponent.Crtc => "CRTC 6845",
        HardwareComponent.GateArray => "Gate Array",
        HardwareComponent.Ppi => "PPI 8255",
        HardwareComponent.Psg => "PSG AY-3-8912",
        HardwareComponent.Fdc => Lang.T("Hardware.PD765DiskController"),
        _ => "ASIC (CPC+)",
    };

    readonly EmulatorRunner _runner;
    readonly HardwareComponent _component;
    readonly StackPanel _content = new() { Margin = new Thickness(12), Spacing = 2 };
    readonly DispatcherTimer _timer;
    readonly List<(TextBlock Value, TextBlock Detail, Border Swatch)> _cells = [];
    // PSG voices or ASIC DMA channels muted while the window is open, vu-meters refreshed 25 times a second
    readonly bool[] _muted = new bool[3];
    // ASIC: sprites hidden on the screen while the window is open, images of the 16 sprites
    readonly bool[] _hidden = new bool[16];
    readonly ToggleButton[] _spriteButtons = new ToggleButton[16];
    readonly Image[] _spriteImages = new Image[16];
    readonly Border[] _spriteTiles = new Border[16];
    readonly WriteableBitmap[] _spriteBitmaps = new WriteableBitmap[16];
    byte[] _lastSpritePixels;
    int[] _lastSpriteColours;
    readonly ToggleButton[] _muteButtons = new ToggleButton[3];
    readonly Border[] _vuMasks = new Border[3];
    readonly double[] _vuLevels = new double[3];
    DispatcherTimer _vuTimer;
    const double VuWidth = 150;
    List<HardwareSection> _last;
    string _layout;
    bool _busy;

    public HardwareComponent Component => _component;

    public HardwareWindow(MainWindow main, EmulatorRunner runner, HardwareComponent component)
    {
        _runner = runner;
        _component = component;
        Title = TitleOf(component);
        Icon = main.Icon;
        Width = component == HardwareComponent.Asic ? 1040 : 760;
        Height = component switch
        {
            HardwareComponent.Ppi => 520,
            HardwareComponent.Fdc => 560,
            _ => 760,
        };
        Content = new ScrollViewer { Content = _content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, async (_, _) => await RefreshAsync());
        Opened += async (_, _) =>
        {
            await RefreshAsync();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
        if (component is HardwareComponent.Psg or HardwareComponent.Asic)
        {
            _vuTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Background, async (_, _) => await UpdateVuMeters());
            Opened += (_, _) => _vuTimer.Start();
            // the channels are heard again when the window closes; a new machine (model change) keeps the choice
            Closed += (_, _) =>
            {
                _vuTimer.Stop();
                _runner.MachineStarted -= ReapplyMutes;
                _runner.Post(m =>
                {
                    for (int c = 0; c < 3; c++)
                    {
                        if (_component == HardwareComponent.Psg)
                            m.SetPsgChannelMuted(c, false);
                        else
                            m.SetDmaMuted(c, false);
                    }
                    if (_component == HardwareComponent.Asic)
                        for (int sp = 0; sp < 16; sp++)
                            if (m.IsSpriteHidden(sp))
                                m.SetSpriteHidden(sp, false);
                });
            };
            _runner.MachineStarted += ReapplyMutes;
        }
    }

    public async Task RefreshAsync()
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            bool asic = _component == HardwareComponent.Asic;
            (List<HardwareSection> info, (byte[] Pixels, int[] Colours) sprites) = await _runner.InvokeAsync(m => (m.GetHardwareInfo(_component), asic ? m.GetSprites() : default));
            if (info == null)
                return;
            Show(info);
            if (sprites.Pixels != null)
                ShowSprites(sprites.Pixels, sprites.Colours);
        }
        finally
        {
            _busy = false;
        }
    }

    void Show(List<HardwareSection> info)
    {
        string layout = string.Join("|", info.Select(s => s.Title + ":" + string.Join(",", s.Rows.Select(r => r.Name))));
        if (layout != _layout)
        {
            Build(info);
            _layout = layout;
            _last = info;
            return;
        }
        List<HardwareRow> rows = info.SelectMany(s => s.Rows).ToList();
        List<HardwareRow> old = _last.SelectMany(s => s.Rows).ToList();
        if (rows.SequenceEqual(old))
            return;            // nothing new: the colours of the last change stay
        for (int i = 0; i < rows.Count; i++)
        {
            (TextBlock value, TextBlock detail, Border swatch) = _cells[i];
            bool changed = rows[i] != old[i];
            value.Text = rows[i].Value;
            detail.Text = rows[i].Detail;
            if (changed)
                value.Foreground = Changed;
            else
                value.ClearValue(TextBlock.ForegroundProperty);
            SetSwatch(swatch, rows[i].Color);
        }
        _last = info;
    }

    void Build(List<HardwareSection> info)
    {
        // one grid for all the sections: the columns are aligned in the whole window
        _content.Children.Clear();
        _cells.Clear();
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*,Auto") };
        int row = 0;
        void Add(Control c, int column)
        {
            Grid.SetRow(c, row);
            Grid.SetColumn(c, column);
            grid.Children.Add(c);
        }
        foreach (HardwareSection section in info)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock title = new()
            {
                Text = section.Title,
                FontWeight = FontWeight.SemiBold,
                FontSize = 14,
                Margin = new Thickness(0, row == 0 ? 0 : 12, 0, 4),
            };
            Control titleCell = title;
            if (section.ShowSprites)
            {
                // all the sprites shown or hidden in one click
                Button All(string text, bool hide)
                {
                    Button b = new() { Content = text, FontSize = 12, Padding = new Thickness(10, 1), MinHeight = 0, Height = 22, VerticalContentAlignment = VerticalAlignment.Center };
                    ToolTip.SetTip(b, hide ? Lang.T("Hardware.Hide16SpritesGameScreen") : Lang.T("Hardware.Show16SpritesGameScreen"));
                    b.Click += (_, _) => SetAllSpritesHidden(hide);
                    return b;
                }
                title.VerticalAlignment = VerticalAlignment.Center;
                titleCell = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = title.Margin,
                    Children = { title, All(Lang.T("Hardware.ShowAll"), false), All(Lang.T("Hardware.HideAll"), true) },
                };
                title.Margin = new Thickness(0, 0, 8, 0);
            }
            Grid.SetColumnSpan(titleCell, 5);
            Add(titleCell, 0);
            row++;
            int firstRow = row;
            foreach (HardwareRow r in section.Rows)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                TextBlock name = new() { Text = r.Name, FontFamily = Mono, FontSize = 13, Margin = new Thickness(0, 1, 16, 1), Opacity = 0.85 };
                Border swatch = new() { Width = 16, Height = 14, Margin = new Thickness(0, 1, 6, 1), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
                TextBlock value = new() { Text = r.Value, FontFamily = Mono, FontSize = 13, Margin = new Thickness(0, 1, 16, 1), VerticalAlignment = VerticalAlignment.Center };
                Control valueCell = value;
                bool sectionAdjustable = section.Rows.Any(x => x.Adjust.HasValue);
                if (sectionAdjustable)
                {
                    int register = r.Adjust ?? -1;
                    // "-" and "+" on each side of the value: the register changes at once (machine running or paused)
                    value.Margin = new Thickness(4, 1, 4, 1);
                    value.MinWidth = 190;
                    valueCell = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Margin = new Thickness(0, 0, 16, 0),
                        Children = { StepButton("−", register, -1), value, StepButton("+", register, +1) },
                    };
                    if (register < 0)
                    {
                        // read-only register (R16, R17): same place for the value, no buttons
                        foreach (Button button in ((StackPanel)valueCell).Children.OfType<Button>())
                        {
                            button.Opacity = 0;
                            button.IsEnabled = false;
                        }
                    }
                }
                TextBlock detail = new() { Text = r.Detail, FontSize = 12, Opacity = 0.7, Margin = new Thickness(0, 1, 0, 1), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                SetSwatch(swatch, r.Color);
                if (r.Ink is int pen)
                {
                    // click on the colour (or its value): choice among the 27 colours of the CPC
                    swatch.Width = 22;
                    swatch.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                    value.Cursor = swatch.Cursor;
                    value.Background = Brushes.Transparent;
                    ToolTip.SetTip(swatch, Lang.T("Hardware.ClickChooseColour"));
                    swatch.PointerPressed += (_, e) =>
                    {
                        e.Handled = true;
                        ShowInkPicker(swatch, pen);
                    };
                    value.PointerPressed += (_, e) =>
                    {
                        e.Handled = true;
                        ShowInkPicker(swatch, pen);
                    };
                }
                Control nameCell = name, detailCell = detail;
                if (r.AsicColour is int asicColour)
                {
                    // click on the colour (or its value): red, green and blue bars 0-15
                    swatch.Width = 22;
                    swatch.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                    value.Cursor = swatch.Cursor;
                    value.Background = Brushes.Transparent;
                    ToolTip.SetTip(swatch, Lang.T("Hardware.ClickChangeColour"));
                    swatch.PointerPressed += (_, e) =>
                    {
                        e.Handled = true;
                        ShowRgbPicker(swatch, asicColour);
                    };
                    value.PointerPressed += (_, e) =>
                    {
                        e.Handled = true;
                        ShowRgbPicker(swatch, asicColour);
                    };
                }
                int? meterChannel = r.Channel ?? r.Dma;
                if (meterChannel is int channel)
                {
                    string what = r.Channel.HasValue ? Lang.F("Hardware.Channel", (char)('A' + channel)) : Lang.F("Hardware.DMAChannel", channel);
                    ToggleButton toggle = MakeToggle(!_muted[channel], Lang.T("Hardware.On"), Lang.T("Hardware.Off"),
                        r.Channel.HasValue ? Lang.F("Hardware.TurnOffOnlySoundEmulator", what)
                                           : Lang.F("Hardware.TurnOffVolumeWritesPSGAreSet0", what),
                        on => SetMuted(channel, !on));
                    _muteButtons[channel] = toggle;
                    name.VerticalAlignment = VerticalAlignment.Center;
                    nameCell = new StackPanel { Orientation = Orientation.Horizontal, Children = { toggle, name } };
                    Grid cell = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    Border meter = BuildVuMeter(channel, Lang.F("Hardware.Level", what));
                    Grid.SetColumn(meter, 1);
                    cell.Children.Add(detail);
                    cell.Children.Add(meter);
                    detailCell = cell;
                }
                if (r.Sprite is int sprite)
                {
                    ToggleButton toggle = MakeToggle(!_hidden[sprite], Lang.T("Hardware.Visible"), Lang.T("Hardware.Hidden"), Lang.F("Hardware.HideShowSpriteGameScreen", sprite),
                        on => SetSpriteHidden(sprite, !on));
                    _spriteButtons[sprite] = toggle;
                    name.VerticalAlignment = VerticalAlignment.Center;
                    nameCell = new StackPanel { Orientation = Orientation.Horizontal, Children = { toggle, name } };
                }
                Add(nameCell, 0);
                Add(swatch, 1);
                Add(valueCell, 2);
                Add(detailCell, 3);
                _cells.Add((value, detail, swatch));
                row++;
            }
            if (section.ShowSprites)
            {
                Control sprites = BuildSpriteGrid();
                Grid.SetRow(sprites, firstRow);
                Grid.SetRowSpan(sprites, Math.Max(1, row - firstRow));
                Grid.SetColumn(sprites, 4);
                grid.Children.Add(sprites);
            }
        }
        _content.Children.Add(grid);
    }

    static ToggleButton MakeToggle(bool on, string onText, string offText, string tip, Action<bool> changed)
    {
        ToggleButton toggle = new()
        {
            IsChecked = on,
            Width = 74,
            Height = 22,
            MinHeight = 0,
            Padding = new Thickness(0),
            Tag = (onText, offText),
            FontSize = 12,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 1, 8, 1),
        };
        UpdateToggle(toggle);
        toggle.IsCheckedChanged += (_, _) =>
        {
            UpdateToggle(toggle);
            changed(toggle.IsChecked == true);
        };
        ToolTip.SetTip(toggle, tip);
        return toggle;
    }

    static void UpdateToggle(ToggleButton toggle)
    {
        bool on = toggle.IsChecked == true;
        (string onText, string offText) = ((string, string))toggle.Tag;
        toggle.Content = on ? onText : offText;
        if (on)
            toggle.ClearValue(ForegroundProperty);
        else
            toggle.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x60, 0x50));
    }

    Border BuildVuMeter(int channel, string tip)
    {
        // gradient white -> yellow -> red, the part above the level is hidden
        Border gradient = new()
        {
            Width = VuWidth,
            Height = 12,
            CornerRadius = new CornerRadius(2),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Colors.White, 0),
                    new GradientStop(Color.FromRgb(0xFF, 0xE0, 0x20), 0.55),
                    new GradientStop(Color.FromRgb(0xFF, 0x20, 0x10), 1),
                },
            },
        };
        Border mask = new()
        {
            Width = VuWidth,
            Height = 12,
            HorizontalAlignment = HorizontalAlignment.Right,
            Background = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30)),
            CornerRadius = new CornerRadius(0, 2, 2, 0),
        };
        _vuMasks[channel] = mask;
        Border meter = new()
        {
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Margin = new Thickness(12, 1, 0, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Grid { Width = VuWidth, Children = { gradient, mask } },
        };
        ToolTip.SetTip(meter, tip);
        return meter;
    }

    void SetMuted(int channel, bool muted)
    {
        _muted[channel] = muted;
        if (_component == HardwareComponent.Psg)
            _runner.Post(m => m.SetPsgChannelMuted(channel, muted));
        else
            _runner.Post(m => m.SetDmaMuted(channel, muted));
    }

    void SetSpriteHidden(int sprite, bool hidden)
    {
        _hidden[sprite] = hidden;
        if (_spriteTiles[sprite] is { } tile)
            tile.Opacity = hidden ? 0.3 : 1;
        _runner.Post(m => m.SetSpriteHidden(sprite, hidden));
    }

    /// <summary>For the tests: mutes a PSG voice or a DMA channel as the button does.</summary>
    public void SetMutedForTest(int channel, bool muted)
    {
        if (_muteButtons[channel] is { } toggle)
            toggle.IsChecked = !muted;
        else
            SetMuted(channel, muted);
    }

    /// <summary>Click on a sprite image: hidden &lt;-&gt; visible (its button follows).</summary>
    void ToggleSprite(int sprite)
    {
        if (_spriteButtons[sprite] is { } toggle)
            toggle.IsChecked = _hidden[sprite];
        else
            SetSpriteHidden(sprite, !_hidden[sprite]);
    }

    void SetAllSpritesHidden(bool hidden)
    {
        for (int sp = 0; sp < 16; sp++)
        {
            if (_hidden[sp] == hidden)
                continue;
            if (_spriteButtons[sp] is { } toggle)
                toggle.IsChecked = !hidden;
            else
                SetSpriteHidden(sp, hidden);
        }
    }

    /// <summary>For the tests: click on a sprite image, or on "Afficher tous" / "Cacher tous".</summary>
    public void ToggleSpriteForTest(int sprite) => ToggleSprite(sprite);
    public void SetAllSpritesHiddenForTest(bool hidden) => SetAllSpritesHidden(hidden);

    /// <summary>For the tests: hides a sprite as the button does.</summary>
    public void SetSpriteHiddenForTest(int sprite, bool hidden)
    {
        if (_spriteButtons[sprite] is { } toggle)
            toggle.IsChecked = !hidden;
        else
            SetSpriteHidden(sprite, hidden);
    }

    void ReapplyMutes(CpcMachine m)
    {
        for (int c = 0; c < 3; c++)
        {
            if (!_muted[c])
                continue;
            if (_component == HardwareComponent.Psg)
                m.SetPsgChannelMuted(c, true);
            else
                m.SetDmaMuted(c, true);
        }
        if (_component == HardwareComponent.Asic)
            for (int sp = 0; sp < 16; sp++)
                if (_hidden[sp])
                    m.SetSpriteHidden(sp, true);
    }

    // ------------------------------------------------------------------ sprites (ASIC)
    Control BuildSpriteGrid()
    {
        UniformGrid grid = new() { Columns = 4, Rows = 4 };
        for (int sp = 0; sp < 16; sp++)
        {
            _spriteBitmaps[sp] = new WriteableBitmap(new PixelSize(16, 16), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            Image image = new() { Source = _spriteBitmaps[sp], Width = 64, Height = 64, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            _spriteImages[sp] = image;
            Border tile = new()
            {
                Margin = new Thickness(3),
                Padding = new Thickness(2),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18)),
                Opacity = _hidden[sp] ? 0.3 : 1,
                Child = new Grid
                {
                    Children =
                    {
                        image,
                        new TextBlock
                        {
                            Text = sp.ToString(), FontSize = 10, Opacity = 0.6, Margin = new Thickness(1, 0, 0, 0),
                            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                        },
                    },
                },
            };
            ToolTip.SetTip(tile, Lang.F("Hardware.SpriteClickHideShowGameScreen", sp));
            int sprite = sp;
            tile.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
            tile.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                ToggleSprite(sprite);
            };
            _spriteTiles[sp] = tile;
            grid.Children.Add(tile);
        }
        _lastSpritePixels = null;
        return new StackPanel
        {
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Children = { grid, new TextBlock { Text = Lang.T("Hardware.SpriteImages16X16ColoursSprite"), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, MaxWidth = 290, Margin = new Thickness(3, 4, 0, 0) } },
        };
    }

    void ShowSprites(byte[] pixels, int[] colours)
    {
        if (_spriteBitmaps[0] == null)
            return;
        if (_lastSpritePixels != null && pixels.AsSpan().SequenceEqual(_lastSpritePixels) && colours.AsSpan().SequenceEqual(_lastSpriteColours))
            return;
        _lastSpritePixels = pixels;
        _lastSpriteColours = colours;
        int[] argb = new int[256];
        for (int sp = 0; sp < 16; sp++)
        {
            for (int i = 0; i < 256; i++)
            {
                int c = pixels[sp * 256 + i];
                argb[i] = c == 0 ? 0 : unchecked((int)0xFF000000) | colours[c];      // colour 0: transparent
            }
            using (ILockedFramebuffer fb = _spriteBitmaps[sp].Lock())
                for (int y = 0; y < 16; y++)
                    Marshal.Copy(argb, y * 16, fb.Address + y * fb.RowBytes, 16);
            _spriteImages[sp].InvalidateVisual();
        }
    }

    /// <summary>Red, green and blue bars (0-15) to change a colour of the ASIC palette; OK applies, Annuler closes.</summary>
    void ShowRgbPicker(Control target, int index)
    {
        HardwareRow row = _last?.SelectMany(x => x.Rows).FirstOrDefault(x => x.AsicColour == index);
        int start = row?.Color ?? 0;
        Flyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        Border preview = new() { Width = 64, Height = 64, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 12, 0) };
        TextBlock code = new() { FontFamily = Mono, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 12, 0) };
        (string Name, Slider Slider, TextBlock Value)[] bars = new (string Name, Slider Slider, TextBlock Value)[3];
        string[] names = [Lang.T("Hardware.Red"), Lang.T("Hardware.Green"), Lang.T("Hardware.Blue")];
        int[] initial = [((start >> 16) & 255) / 17, ((start >> 8) & 255) / 17, (start & 255) / 17];
        void Update()
        {
            int r = (int)bars[0].Slider.Value, g = (int)bars[1].Slider.Value, b = (int)bars[2].Slider.Value;
            preview.Background = new SolidColorBrush(Color.FromRgb((byte)(r * 17), (byte)(g * 17), (byte)(b * 17)));
            code.Text = $"&{g << 8 | r << 4 | b:X3}";
            foreach ((string Name, Slider Slider, TextBlock Value) bar in bars)
                bar.Value.Text = ((int)bar.Slider.Value).ToString();
        }
        Grid sliders = new() { ColumnDefinitions = new ColumnDefinitions("Auto,220,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        for (int i = 0; i < 3; i++)
        {
            TextBlock label = new() { Text = names[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            Slider slider = new()
            {
                Minimum = 0,
                Maximum = 15,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                TickPlacement = TickPlacement.BottomRight,
                SmallChange = 1,
                LargeChange = 1,
                Value = initial[i],
                VerticalAlignment = VerticalAlignment.Center,
            };
            TextBlock value = new() { FontFamily = Mono, Width = 24, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            slider.PropertyChanged += (_, e) =>
            {
                if (e.Property == RangeBase.ValueProperty)
                    Update();
            };
            bars[i] = (names[i], slider, value);
            Grid.SetRow(label, i);
            Grid.SetRow(slider, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(slider, 1);
            Grid.SetColumn(value, 2);
            sliders.Children.Add(label);
            sliders.Children.Add(slider);
            sliders.Children.Add(value);
        }
        Update();
        Button ok = new() { Content = "OK", Width = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), Width = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        ok.Click += async (_, _) =>
        {
            flyout.Hide();
            await SetAsicColourAsync(index, (int)bars[0].Slider.Value, (int)bars[1].Slider.Value, (int)bars[2].Slider.Value);
        };
        cancel.Click += (_, _) => flyout.Hide();
        string title = index < 16 ? Lang.F("Hardware.Pen", index) : index == 16 ? Lang.T("Hardware.Border") : Lang.F("Hardware.SpriteColour", index - 16);
        flyout.Content = new StackPanel
        {
            Margin = new Thickness(4),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = Lang.F("Hardware.ChooseColour", title), FontWeight = FontWeight.SemiBold },
                new StackPanel { Orientation = Orientation.Horizontal, Children = { new StackPanel { Children = { preview, code } }, sliders } },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } },
            },
        };
        flyout.ShowAt(target);
    }

    /// <summary>For the tests: opens the red/green/blue bars of a colour of the ASIC palette.</summary>
    public void ShowRgbPickerForTest(int index)
    {
        Border swatch = this.GetVisualDescendants().OfType<Border>().Where(b => b.Width == 22).ElementAt(index);
        ShowRgbPicker(swatch, index);
    }

    /// <summary>Changes a colour of the ASIC palette and shows the new state at once.</summary>
    public async Task SetAsicColourAsync(int index, int r, int g, int b)
    {
        await _runner.InvokeAsync(m =>
        {
            m.SetAsicColour(index, r, g, b);
            return 0;
        });
        while (_busy)
            await Task.Delay(10);
        await RefreshAsync();
    }

    bool _vuBusy;

    async Task UpdateVuMeters()
    {
        if (_vuBusy)
            return;
        _vuBusy = true;
        try
        {
            bool psg = _component == HardwareComponent.Psg;
            float[] levels = await _runner.InvokeAsync(m => psg ? m.ReadPsgLevels() : m.ReadDmaLevels());
            if (levels == null)
                return;
            for (int c = 0; c < 3; c++)
            {
                // fast rise, slow fall: the eye follows the average level, not each sample
                double target = levels[c];
                _vuLevels[c] = target > _vuLevels[c] ? _vuLevels[c] + (target - _vuLevels[c]) * 0.6 : Math.Max(target, _vuLevels[c] - 0.05);
                if (_vuMasks[c] is { } mask)
                    mask.Width = VuWidth * (1 - Math.Clamp(_vuLevels[c], 0, 1));
            }
        }
        finally
        {
            _vuBusy = false;
        }
    }

    /// <summary>For the tests: current position of the vu-meters (0 to 1).</summary>
    public double[] VuLevelsForTest => (double[])_vuLevels.Clone();

    /// <summary>The 27 colours of the CPC (in the order of the BASIC INK numbers) under the clicked colour.</summary>
    void ShowInkPicker(Control target, int pen)
    {
        int current = -1;
        HardwareRow row = _last?.SelectMany(s => s.Rows).FirstOrDefault(r => r.Ink == pen);
        if (row != null && row.Value.Length == 3)
            current = Convert.ToInt32(row.Value[1..], 16);
        Flyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        UniformGrid grid = new() { Columns = 9, Margin = new Thickness(4) };
        for (int fw = 0; fw < 27; fw++)
        {
            int hw = CpcMachine.FirmwareToHardware[fw];
            int c = CpcMachine.HardwareColors[hw];
            Color color = Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
            bool light = (color.R * 299 + color.G * 587 + color.B * 114) / 1000 > 128;
            bool selected = CpcMachine.HardwareToFirmware[current & 31] == fw && current >= 0;
            Button b = new()
            {
                Width = 40,
                Height = 34,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(color),
                BorderBrush = selected ? Changed : Brushes.Gray,
                BorderThickness = new Thickness(selected ? 3 : 1),
                Content = new TextBlock
                {
                    Text = fw.ToString(),
                    FontSize = 11,
                    Foreground = light ? Brushes.Black : Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            ToolTip.SetTip(b, Lang.F("Hardware.INKHardwareColour", fw, hw));
            b.Click += async (_, _) =>
            {
                flyout.Hide();
                await SetInkAsync(pen, hw);
            };
            grid.Children.Add(b);
        }
        flyout.Content = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = (pen == 16 ? Lang.T("Hardware.Border") : Lang.F("Hardware.Pen", pen)) + Lang.T("Hardware.ChooseColour2"), Margin = new Thickness(6, 2, 6, 2), FontWeight = FontWeight.SemiBold },
                grid,
            },
        };
        flyout.ShowAt(target);
    }

    /// <summary>For the tests: opens the colour choice of a pen.</summary>
    public void ShowInkPickerForTest(int pen)
    {
        Border swatch = this.GetVisualDescendants().OfType<Border>().Where(b => b.Width == 22).ElementAt(pen);
        ShowInkPicker(swatch, pen);
    }

    /// <summary>Gives a hardware colour to a pen of the Gate Array and shows the new state at once.</summary>
    public async Task SetInkAsync(int pen, int hardwareColor)
    {
        await _runner.InvokeAsync(m =>
        {
            m.SetInk(pen, hardwareColor);
            return 0;
        });
        while (_busy)
            await Task.Delay(10);
        await RefreshAsync();
    }

    Button StepButton(string text, int register, int delta)
    {
        Button b = new()
        {
            Content = text,
            FontFamily = Mono,
            FontSize = 12,
            Padding = new Thickness(7, 0),
            MinHeight = 0,
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(b, $"R{register} {(delta < 0 ? "- 1" : "+ 1")}");
        b.Click += async (_, _) => await AdjustAsync(register, delta);
        return b;
    }

    /// <summary>Changes a register by one step and shows the new state at once.</summary>
    public async Task AdjustAsync(int register, int delta)
    {
        if (_component != HardwareComponent.Crtc)
            return;
        await _runner.InvokeAsync(m => m.AdjustCrtcRegister(register, delta));
        while (_busy)
            await Task.Delay(10);
        await RefreshAsync();
    }

    static void SetSwatch(Border swatch, int? color)
    {
        swatch.IsVisible = color.HasValue;
        if (color is int c)
            swatch.Background = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
    }
}
