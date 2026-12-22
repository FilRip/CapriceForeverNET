// Outils > Explorateur graphique: the colours of the pens used to draw the tiles. Those of the CPC by default
// (followed as the program changes them); a click on a pen chooses another colour (the 27 of the CPC), and from
// then on the colours are those chosen, until "Couleurs du CPC". They are saved to and read from a .PAL file of The
// Advanced OCP Art Studio (the screen mode, the 16 pens and the border).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;
using CapriceForever.Core.Imaging;

namespace CapriceForever.Desktop.Views;

public sealed partial class GraphicsExplorerWindow
{
    int[] _hw = new int[16];                 // hardware colours (0-31) of the pens
    int _borderHw;
    bool _ownPalette;                        // the colours chosen (else those of the CPC)
    readonly Border[] _swatches = new Border[16];
    readonly TextBlock _paletteInfo = new() { Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };

    static readonly FilePickerFileType PalType = new(Lang.T("GraphicsExplorer.PalFiles")) { Patterns = ["*.pal", "*.PAL"] };

    Control PaletteRow()
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 3, Margin = new Thickness(0, 0, 0, 6) };
        row.Children.Add(new TextBlock { Text = Lang.T("GraphicsExplorer.Colours"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) });
        for (int i = 0; i < 16; i++)
        {
            int pen = i;
            Border swatch = new()
            {
                Width = 22,
                Height = 22,
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock { Text = pen.ToString(), FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            swatch.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(swatch).Properties.IsLeftButtonPressed)
                    InkPicker.Show(swatch, Lang.F("TileEditor.PenChooseColour", pen), _hw[pen], hw =>
                    {
                        SetOwnInk(pen, hw);
                        return Task.CompletedTask;
                    });
            };
            _swatches[i] = swatch;
            row.Children.Add(swatch);
        }
        Button cpc = new() { Content = Lang.T("GraphicsExplorer.CpcColours"), Margin = new Thickness(8, 0, 0, 0) };
        Button load = new() { Content = Lang.T("GraphicsExplorer.LoadPal") };
        Button save = new() { Content = Lang.T("GraphicsExplorer.SavePal") };
        ToolTip.SetTip(cpc, Lang.T("GraphicsExplorer.CpcColoursTip"));
        ToolTip.SetTip(load, Lang.T("GraphicsExplorer.LoadPalTip"));
        ToolTip.SetTip(save, Lang.T("GraphicsExplorer.SavePalTip"));
        cpc.Click += (_, _) => UseCpcColours();
        load.Click += async (_, _) => await LoadPal();
        save.Click += async (_, _) => await SavePal();
        row.Children.Add(cpc);
        row.Children.Add(load);
        row.Children.Add(save);
        row.Children.Add(_paletteInfo);
        ShowPalette();
        return row;
    }

    /// <summary>The colours of the CPC read with the tiles: taken while the colours are not chosen.</summary>
    void CpcColours(int[] pens, int[] hw, int border)
    {
        if (_ownPalette)
            return;
        _pens = pens;
        _hw = hw;
        _borderHw = border;
        ShowPalette();
    }

    void UseCpcColours()
    {
        _ownPalette = false;
        ShowPalette();
        Refresh();
    }

    static int[] HardwareRgb(int[] hw) => hw.Select(h => CpcMachine.HardwareColors[h & 31]).ToArray();

    /// <summary>A colour chosen for a pen: from then on the colours are those chosen.</summary>
    void SetOwnInk(int pen, int hw)
    {
        int[] colours = (int[])_hw.Clone();
        colours[pen] = hw & 31;
        SetOwnPalette(colours, _borderHw);
    }

    void SetOwnPalette(int[] hw, int border)
    {
        _ownPalette = true;
        _hw = hw;
        _borderHw = border & 31;
        _pens = HardwareRgb(hw);
        ShowPalette();
        if (_layout.Cols > 0)
            _grid.SetContent(_layout, Value(_zoom), _drawMode, _data, _pens, SelectedIndex());
    }

    /// <summary>A colour changed in the tile editor: in the colours chosen.</summary>
    Task<(int[] Pens, int[] Hw)> SetOwnInkForEditor(int pen, int hw)
    {
        SetOwnInk(pen, hw);
        return Task.FromResult((_pens, _hw));
    }

    void ShowPalette()
    {
        for (int i = 0; i < 16; i++)
        {
            Border s = _swatches[i];
            if (s == null)
                return;
            int c = i < _pens.Length ? _pens[i] : 0;
            Color color = Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
            s.Background = new SolidColorBrush(color);
            if (s.Child is TextBlock t)
                t.Foreground = (color.R * 299 + color.G * 587 + color.B * 114) / 1000 > 128 ? Brushes.Black : Brushes.White;
            ToolTip.SetTip(s, Lang.F("GraphicsExplorer.PenTip", i, CpcMachine.HardwareToFirmware[_hw[i] & 31], _hw[i] & 31));
        }
        _paletteInfo.Text = Lang.T(_ownPalette ? "GraphicsExplorer.PaletteOwn" : "GraphicsExplorer.PaletteCpc");
    }

    async Task LoadPal()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("GraphicsExplorer.LoadPal"),
            AllowMultiple = false,
            FileTypeFilter = [PalType, FilePickerFileTypes.All],
        });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path != null)
            LoadPalFile(path);
    }

    /// <summary>The colours of a .PAL file (and its screen mode).</summary>
    void LoadPalFile(string path)
    {
        PalPalette pal;
        try
        {
            pal = PalFile.Read(File.ReadAllBytes(path));
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            return;
        }
        if (pal == null)
        {
            _status.Text = Lang.F("GraphicsExplorer.PalNotValid", Path.GetFileName(path));
            return;
        }
        SetOwnPalette(pal.Pens, pal.Border);
        if (pal.Mode <= 2)
            _mode.SelectedIndex = pal.Mode + 1;           // Mode 0, 1, 2 (redraws)
        _status.Text = Lang.F("GraphicsExplorer.PalLoaded", Path.GetFileName(path), pal.Mode);
    }

    async Task SavePal()
    {
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("GraphicsExplorer.SavePal"),
            SuggestedFileName = "PALETTE.PAL",
            DefaultExtension = "pal",
            FileTypeChoices = [PalType],
            ShowOverwritePrompt = true,
        });
        string path = file?.LocalPath();
        if (path != null)
            SavePalFile(path);
    }

    /// <summary>The colours shown (those of the CPC or those chosen) and the mode of the drawing in a .PAL file.</summary>
    void SavePalFile(string path)
    {
        try
        {
            PalPalette pal = new(_drawMode == 3 ? 0 : _drawMode, (int[])_hw.Clone(), _borderHw);
            File.WriteAllBytes(path, PalFile.Write(pal, Path.GetFileNameWithoutExtension(path)));
            _status.Text = Lang.F("GraphicsExplorer.PalSaved", path);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
    }

    // ------------------------------------------------------------------ test helpers
    public (bool Own, int[] Hw, int Border, int[] Pens) PaletteForTest => (_ownPalette, _hw, _borderHw, _pens);
    public void SetOwnInkForTest(int pen, int hw) => SetOwnInk(pen, hw);
    public void LoadPalForTest(string path) => LoadPalFile(path);
    public void SavePalForTest(string path) => SavePalFile(path);
    public void UseCpcColoursForTest() => UseCpcColours();
}
