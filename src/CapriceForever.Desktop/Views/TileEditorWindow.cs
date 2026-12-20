// Tile editor of the graphics explorer (TFormGraphicsEditor of the original), opened by a double-click on a tile.
// Tools: pipette (takes the pen of a pixel), pencil, fill (the pixels of the same pen that touch each other).
// Left button: left colour, right button: right colour. Palette: the pens of the mode (16, 4 or 2); a click
// chooses the colour of a button, or with "Modifier la palette" changes the colour of the pen in the CPC (the 27
// colours, applied at once as INK). Added: undo (Ctrl+Z), lines on or off, a preview at the real size, the pixel
// and the byte under the mouse. Appliquer (Entrée) writes the tile in the memory, Annuler (Échap) leaves it.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed partial class TileEditorWindow : Window
{

    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
    static readonly IBrush Selected = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x30));

    readonly EmulatorRunner _runner;
    readonly string _where;
    readonly byte[] _data;
    readonly int _mode, _tileX, _tileY;
    int[] _pens;
    int[] _hwPens;
    readonly Stack<byte[]> _undo = new();
    readonly PixelEditView _pixels = new();
    readonly TileGridView _preview = new();
    readonly ToggleButton _pipette = new() { Content = Lang.T("TileEditor.Picker") };
    readonly ToggleButton _pencil = new() { Content = Lang.T("TileEditor.Pen"), IsChecked = true };
    readonly ToggleButton _fill = new() { Content = Lang.T("TileEditor.Fill") };
    readonly ToggleButton _editPalette = new() { Content = Lang.T("TileEditor.EditPalette") };
    readonly NumericUpDown _zoom = new() { Minimum = 1, Maximum = 32, Value = 8, Increment = 1, FormatString = "0", Width = 118 };
    readonly CheckBox _lines = new() { Content = Lang.T("GraphicsExplorer.Grid"), IsChecked = true };
    readonly Button _undoButton = new() { Content = Lang.T("TileEditor.Undo"), IsEnabled = false };
    readonly Border _leftColour = Swatch(44, 30);
    readonly Border _rightColour = Swatch(44, 30);
    readonly WrapPanel _palette = new() { MaxWidth = 200 };
    readonly TextBlock _status = new() { FontFamily = Mono, Foreground = Dim };
    readonly TextBlock _message = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    int _leftPen, _rightPen = 1;
    Tool _tool = Tool.Pencil;
    bool _changedSinceUndo;

    /// <param name="data">Bytes of the tile (TileX × TileY, line after line); changed by the editor.</param>
    public TileEditorWindow(EmulatorRunner runner, string where, byte[] data, int mode, int tileX, int tileY, int[] pens, int[] hwPens)
    {
        _runner = runner;
        _where = where;
        _data = (byte[])data.Clone();
        _mode = mode == 3 ? 0 : mode;
        _tileX = tileX;
        _tileY = tileY;
        _pens = pens;
        _hwPens = hwPens;
        Width = 900;
        Height = 620;
        MinWidth = 560;
        MinHeight = 380;

        _pipette.Click += (_, _) => SetTool(Tool.Pipette);
        _pencil.Click += (_, _) => SetTool(Tool.Pencil);
        _fill.Click += (_, _) => SetTool(Tool.Fill);
        ToolTip.SetTip(_pipette, Lang.T("TileEditor.LeftRightClickTakesColourPixel"));
        ToolTip.SetTip(_pencil, Lang.T("TileEditor.DrawsWithLeftRightColour"));
        ToolTip.SetTip(_fill, Lang.T("TileEditor.FillsTouchingPixelsSameColour"));
        ToolTip.SetTip(_editPalette, Lang.T("TileEditor.ClickPenChangesColourCPCLikeINK"));
        _zoom.ValueChanged += (_, _) => Draw();
        _lines.IsCheckedChanged += (_, _) => Draw();
        _undoButton.Click += (_, _) => Undo();
        ToolTip.SetTip(_undoButton, Lang.T("TileEditor.UndoesLastChangeCtrlZ"));

        _pixels.PixelPressed += (x, y, right) =>
        {
            BeginChange();
            Use(x, y, right);
        };
        _pixels.PixelDragged += (x, y, right) =>
        {
            if (_tool == Tool.Pencil)
                Use(x, y, right);
        };
        _pixels.PixelHover += ShowPixel;
        _pixels.PointerReleased += (_, _) => _changedSinceUndo = false;

        Button copy = new() { Content = Lang.T("GraphicsExplorer.CopyImage") };
        copy.Click += async (_, _) =>
        {
            (uint[] p, int w, int h) = TileGridView.RenderImage(new GraphicsLayout(false, _tileX, _tileY, 1, 1), _mode, Shorts(), _pens);
            _message.Text = await GraphicsExplorerWindow.CopyToClipboard(this, p, w, h);
        };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button apply = new() { Content = Lang.T("CdtViewer.Apply"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => Close(null);
        apply.Click += (_, _) => Close(_data);

        StackPanel tools = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 8),
            Children =
            {
                _pipette, _pencil, _fill, _undoButton,
                new TextBlock { Text = Lang.T("GraphicsExplorer.Zoom"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }, _zoom,
                new Border { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = _lines },
            },
        };

        StackPanel side = new()
        {
            Width = 210,
            Spacing = 8,
            Margin = new Thickness(0, 0, 12, 0),
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
                {
                    new StackPanel { Spacing = 2, Children = { new TextBlock { Text = Lang.T("TileEditor.Left"), FontSize = 12 }, _leftColour } },
                    new StackPanel { Spacing = 2, Children = { new TextBlock { Text = Lang.T("TileEditor.Right"), FontSize = 12 }, _rightColour } },
                } },
                new TextBlock { Text = Lang.T("TileEditor.Palette"), Margin = new Thickness(0, 4, 0, 0) },
                _palette,
                _editPalette,
                new TextBlock { Text = Lang.T("TileEditor.Preview"), Margin = new Thickness(0, 6, 0, 0) },
                new Border { HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Black, Child = _preview },
            },
        };

        DockPanel bottom = new() { Margin = new Thickness(0, 8, 0, 0) };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copy, cancel, apply } };
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.Add(buttons);
        bottom.Children.Add(new StackPanel { Children = { _status, _message }, VerticalAlignment = VerticalAlignment.Center });

        DockPanel root = new() { Margin = new Thickness(10) };
        DockPanel.SetDock(tools, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(side, Dock.Left);
        root.Children.Add(tools);
        root.Children.Add(bottom);
        root.Children.Add(side);
        root.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
            Content = new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = _pixels },
        });
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && FocusManager?.GetFocusedElement() is not NumericUpDown and not TextBox)
            {
                Close(_data);
                e.Handled = true;
            }
            else if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                Undo();
                e.Handled = true;
            }
        };

        // zoom: the tile fills the space of the pixels (about 620 × 470 points)
        int ppb = CpcMachine.PixelsPerByte(_mode);
        int fit = Math.Min(620 / Math.Max(1, _tileX * ppb * (8 / ppb)), 470 / Math.Max(1, _tileY * 2));
        _zoom.Value = Math.Clamp(fit, 1, 32);

        BuildPalette();
        SetTool(Tool.Pencil);
        Draw();
    }

    static Border Swatch(double w, double h) => new()
    {
        Width = w,
        Height = h,
        BorderBrush = Brushes.Gray,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(2),
    };

    static IBrush Brush(int rgb) => new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    int PenCount => _mode == 2 ? 2 : _mode == 1 ? 4 : 16;

    short[] Shorts()
    {
        short[] s = new short[_data.Length];
        for (int i = 0; i < s.Length; i++)
            s[i] = _data[i];
        return s;
    }

    // ------------------------------------------------------------------ test helpers
    public byte[] DataForTest => _data;
    public void SetToolForTest(Tool tool) => SetTool(tool);
    public void ChoosePenForTest(int pen, bool right) => ChoosePen(pen, right);
    public void PressForTest(int x, int y, bool right)
    {
        BeginChange();
        Use(x, y, right);
        _changedSinceUndo = false;
    }
    public void DragForTest(int x, int y, bool right) => Use(x, y, right);
    public void UndoForTest() => Undo();
    public (int Left, int Right) PensForTest => (_leftPen, _rightPen);
    public Task SetInkForTest(int pen, int hardware) => SetInk(pen, hardware);
    public int[] PenColoursForTest => _pens;

    // ------------------------------------------------------------------ drawing
    void Draw()
    {
        int zoom = _zoom.Value is decimal z ? (int)z : 8;
        _pixels.SetContent(_data, _mode, _tileX, _tileY, _pens, zoom, _lines.IsChecked == true);
        GraphicsLayout layout = new(false, _tileX, _tileY, 1, 1);
        _preview.ShowLines = false;
        _preview.SetContent(layout, Math.Clamp(190 / (8 * _tileX), 1, 4), _mode, Shorts(), _pens, -1);
        _leftColour.Background = Brush(_pens[_leftPen]);
        _rightColour.Background = Brush(_pens[_rightPen]);
        ToolTip.SetTip(_leftColour, Lang.F("TileEditor.PenLeftButton", _leftPen));
        ToolTip.SetTip(_rightColour, Lang.F("TileEditor.PenRightButton", _rightPen));
        int i = 0;
        foreach (Control child in _palette.Children)
            if (child is Border b)
            {
                b.Background = Brush(_pens[i]);
                int c = _pens[i];
                if (b.Child is TextBlock t)
                    t.Foreground = (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000 > 128 ? Brushes.Black : Brushes.White;
                b.BorderBrush = i == _leftPen || i == _rightPen ? Selected : Brushes.Gray;
                b.BorderThickness = new Thickness(i == _leftPen || i == _rightPen ? 2 : 1);
                i++;
            }
    }

    void BuildPalette()
    {
        for (int pen = 0; pen < PenCount; pen++)
        {
            int p = pen;
            int c = _pens[p];
            bool light = (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000 > 128;
            Border b = new()
            {
                Width = 44,
                Height = 30,
                Margin = new Thickness(0, 0, 4, 4),
                CornerRadius = new CornerRadius(2),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock
                {
                    Text = p.ToString(),
                    FontSize = 11,
                    Foreground = light ? Brushes.Black : Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            b.PointerPressed += (_, e) =>
            {
                PointerPointProperties props = e.GetCurrentPoint(b).Properties;
                if (_editPalette.IsChecked == true)
                    ShowInkPicker(b, p);
                else
                    ChoosePen(p, props.IsRightButtonPressed);
                e.Handled = true;
            };
            ToolTip.SetTip(b, Lang.F("TileEditor.PenLeftRightClickChoose", p));
            _palette.Children.Add(b);
        }
    }

    void ChoosePen(int pen, bool right)
    {
        if (right)
            _rightPen = pen;
        else
            _leftPen = pen;
        Draw();
    }

    void SetTool(Tool tool)
    {
        _tool = tool;
        _pipette.IsChecked = tool == Tool.Pipette;
        _pencil.IsChecked = tool == Tool.Pencil;
        _fill.IsChecked = tool == Tool.Fill;
        string name = tool switch
        {
            Tool.Pipette => Lang.T("TileEditor.Picker"),
            Tool.Fill => Lang.T("TileEditor.Fill"),
            _ => Lang.T("TileEditor.Pen")
        };
        Title = Lang.F("TileEditor.TileEditor", _where, name);
    }

    /// <summary>Keeps the tile for "Défaire" at the start of a change (a click, or a stroke of the pencil).</summary>
    void BeginChange()
    {
        if (_tool == Tool.Pipette || _changedSinceUndo)
            return;
        _undo.Push((byte[])_data.Clone());
        _changedSinceUndo = true;
        _undoButton.IsEnabled = true;
    }

    void Undo()
    {
        if (_undo.Count == 0)
            return;
        _undo.Pop().CopyTo(_data, 0);
        _undoButton.IsEnabled = _undo.Count > 0;
        Draw();
    }

    void Use(int x, int y, bool right)
    {
        int pen = right ? _rightPen : _leftPen;
        switch (_tool)
        {
            case Tool.Pipette:
                ChoosePen(_pixels.PenAt(x, y), right);
                return;
            case Tool.Pencil:
                SetPixel(x, y, pen);
                break;
            case Tool.Fill:
                Fill(x, y, pen);
                break;
        }
        Draw();
        ShowPixel(x, y);
    }

    void SetPixel(int x, int y, int pen)
    {
        int ppb = CpcMachine.PixelsPerByte(_mode);
        int i = y * _tileX + x / ppb;
        _data[i] = CpcMachine.EncodePixel(_data[i], _mode, x % ppb, pen);
    }

    /// <summary>The pixels of the same pen as (x, y) that touch it (up, down, left, right) get <paramref name="pen"/>.</summary>
    void Fill(int x, int y, int pen)
    {
        int old = _pixels.PenAt(x, y);
        if (old == pen)
            return;
        Stack<(int, int)> todo = new();
        todo.Push((x, y));
        while (todo.Count > 0)
        {
            (int px, int py) = todo.Pop();
            if (px < 0 || py < 0 || px >= _pixels.Columns || py >= _pixels.Rows || _pixels.PenAt(px, py) != old)
                continue;
            SetPixel(px, py, pen);
            todo.Push((px - 1, py));
            todo.Push((px + 1, py));
            todo.Push((px, py - 1));
            todo.Push((px, py + 1));
        }
    }

    void ShowPixel(int x, int y)
    {
        if (x < 0)
        {
            _status.Text = "";
            return;
        }
        int ppb = CpcMachine.PixelsPerByte(_mode);
        int i = y * _tileX + x / ppb;
        _status.Text = Lang.F("TileEditor.PixelPenByteNo", x, y, _pixels.PenAt(x, y), i, _data[i]);
    }

    // ------------------------------------------------------------------ palette of the CPC
    void ShowInkPicker(Control target, int pen)
    {
        Flyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        UniformGrid grid = new() { Columns = 9, Margin = new Thickness(4) };
        for (int fw = 0; fw < 27; fw++)
        {
            int hw = CpcMachine.FirmwareToHardware[fw];
            int c = CpcMachine.HardwareColors[hw];
            bool light = (((c >> 16) & 255) * 299 + ((c >> 8) & 255) * 587 + (c & 255) * 114) / 1000 > 128;
            bool selected = CpcMachine.HardwareToFirmware[_hwPens[pen] & 31] == fw;
            Button b = new()
            {
                Width = 40,
                Height = 34,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Background = Brush(c),
                BorderBrush = selected ? Selected : Brushes.Gray,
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
                await SetInk(pen, hw);
            };
            grid.Children.Add(b);
        }
        flyout.Content = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = Lang.F("TileEditor.PenChooseColour", pen), Margin = new Thickness(6, 2, 6, 2), FontWeight = FontWeight.SemiBold },
                grid,
            },
        };
        flyout.ShowAt(target);
    }

    /// <summary>Gives a colour to a pen in the CPC (as INK), then reads the colours again.</summary>
    async Task SetInk(int pen, int hardware)
    {
        (int[], int[]) r = await _runner.InvokeAsync(m =>
        {
            m.SetInk(pen, hardware);
            return (m.GetPenColours(), m.GetPenHardwareColours());
        });
        if (r.Item1 == null)
            return;
        _pens = r.Item1;
        _hwPens = r.Item2;
        _message.Text = Lang.F("TileEditor.PenINK", pen, CpcMachine.HardwareToFirmware[hardware & 31]);
        Draw();
    }
}
