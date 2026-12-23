// Map of the sectors of a disk (Outils > Fichiers): one column per track, one line per sector (in the logical
// order of AMSDOS, &C1 to &C9 or &41 to &49; &11 to &1A for ROMDOS D10, whose two sides are shown: a column for
// each side of a track, the side under the track number). Grey: free, white: used by a file, yellow: the file selected,
// orange: the catalogue, blue: reserved tracks (before the catalogue), dark: sector missing.
// A click on a sector of a file selects this file; a click on any sector gives its track, side and ID (the window
// Disquette goes there).
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CapriceForever.Core.Disk;

namespace CapriceForever.Desktop.Views;

public sealed class SectorMapView : Control
{
    public const double Cell = 22, HeaderHeight = 22, HeaderWidth = 34;

    static readonly IBrush FreeBrush = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C));
    static readonly IBrush FileBrush = Brushes.White;
    static readonly IBrush SelectedBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x30));
    static readonly IBrush DirectoryBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xA0, 0x30));
    static readonly IBrush ReservedBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x78, 0xC0));
    static readonly IBrush MissingBrush = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30));
    static readonly IBrush HeaderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2A));
    static readonly IBrush HeaderText = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8));
    static readonly Typeface Font = new(new FontFamily("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace"));

    public static (IBrush Brush, string Text)[] Legend => new[]
    {
        (FreeBrush, Lang.T("SectorMapView.Free")), (FileBrush, Lang.T("SectorMapView.File")), (SelectedBrush, Lang.T("SectorMapView.SelectedFile")),
        (DirectoryBrush, Lang.T("SectorMapView.Catalogue")), (ReservedBrush, Lang.T("SectorMapView.ReservedTracks")), (MissingBrush, Lang.T("SectorMapView.MissingSector")),
    };

    SectorUse[] _map = [];
    int[] _owner = [];
    int _tracks;                                         // logical tracks (columns)
    int _sides = 1;
    int _sectorsPerTrack = 9;
    byte _firstId;
    int _selected = -1;

    /// <summary>A sector of a file was clicked: index of the file in the catalogue.</summary>
    public event Action<int> FileClicked;

    /// <summary>A sector was clicked: its track, its side and its ID.</summary>
    public event Action<int, int, byte> SectorClicked;

    public void SetMap(SectorUse[] map, int[] owner, int tracks, byte firstId, int sectorsPerTrack = 9, int sides = 1)
    {
        bool resized = tracks != _tracks || sectorsPerTrack != _sectorsPerTrack || sides != _sides;
        _map = map ?? [];
        _owner = owner ?? [];
        _tracks = map == null ? 0 : tracks;
        _firstId = firstId;
        _sectorsPerTrack = sectorsPerTrack;
        _sides = Math.Max(1, sides);
        if (resized)
            InvalidateMeasure();
        InvalidateVisual();
    }

    public int Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            InvalidateVisual();
        }
    }

    double Top => _sides > 1 ? HeaderHeight * 2 : HeaderHeight;

    protected override Size MeasureOverride(Size availableSize) =>
        new(HeaderWidth + Math.Max(1, _tracks) * Cell + 1, Top + _sectorsPerTrack * Cell + 1);

    FormattedText Text(string s, IBrush brush, double size = 11) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size, brush);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_tracks == 0)
            return;
        Pen grid = new(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18)), 1);
        // track numbers (and sides)
        for (int t = 0; t < _tracks; t += _sides)
        {
            int track = t / _sides;
            Rect r = new(HeaderWidth + t * Cell, 0, Cell * Math.Min(_sides, _tracks - t), HeaderHeight);
            context.FillRectangle(HeaderBrush, r);
            context.DrawRectangle(grid, r);
            FormattedText txt = Text(track.ToString(), HeaderText, track >= 100 ? 9 : 11);
            context.DrawText(txt, new Point(r.X + (r.Width - txt.Width) / 2, (HeaderHeight - txt.Height) / 2));
            for (int side = 0; _sides > 1 && side < _sides && t + side < _tracks; side++)
            {
                Rect rs = new(HeaderWidth + (t + side) * Cell, HeaderHeight, Cell, HeaderHeight);
                context.FillRectangle(HeaderBrush, rs);
                FormattedText st = Text(side.ToString(), HeaderText, 9);
                context.DrawText(st, new Point(rs.X + (Cell - st.Width) / 2, rs.Y + (HeaderHeight - st.Height) / 2));
            }
        }
        // sector IDs
        for (int s = 0; s < _sectorsPerTrack; s++)
        {
            Rect r = new(0, Top + s * Cell, HeaderWidth, Cell);
            context.FillRectangle(HeaderBrush, r);
            FormattedText txt = Text("&" + (_firstId + s).ToString("X2"), HeaderText);
            context.DrawText(txt, new Point(r.X + (HeaderWidth - txt.Width) / 2, r.Y + (Cell - txt.Height) / 2));
        }
        for (int t = 0; t < _tracks; t++)
            for (int s = 0; s < _sectorsPerTrack; s++)
            {
                int i = t * _sectorsPerTrack + s;
                if (i >= _map.Length)
                    continue;
                IBrush brush = _map[i] switch
                {
                    SectorUse.File => _owner[i] == _selected && _selected >= 0 ? SelectedBrush : FileBrush,
                    SectorUse.Directory => DirectoryBrush,
                    SectorUse.Reserved => ReservedBrush,
                    SectorUse.Missing => MissingBrush,
                    _ => FreeBrush,
                };
                Rect r = new(HeaderWidth + t * Cell, Top + s * Cell, Cell, Cell);
                context.FillRectangle(brush, r);
                context.DrawRectangle(grid, r);
            }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point p = e.GetPosition(this);
        int t = (int)((p.X - HeaderWidth) / Cell), s = (int)((p.Y - Top) / Cell);
        if (p.X < HeaderWidth || p.Y < Top || t >= _tracks || s >= _sectorsPerTrack)
            return;
        int i = t * _sectorsPerTrack + s;
        if (i < _owner.Length && _owner[i] >= 0)
            FileClicked?.Invoke(_owner[i]);
        // the columns: one per track, or one per side of each track (the side under the track number)
        SectorClicked?.Invoke(t / _sides, t % _sides, (byte)(_firstId + s));
    }

    /// <summary>For the tests: a click on a column and a line of the map.</summary>
    public void ClickForTest(int column, int row) => SectorClicked?.Invoke(column / _sides, column % _sides, (byte)(_firstId + row));
}
