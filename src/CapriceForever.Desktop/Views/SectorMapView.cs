// Map of the sectors of a disk (Outils > Fichiers): one column per track, one line per sector (in the logical
// order of AMSDOS, &C1 to &C9 or &41 to &49). Grey: free, white: used by a file, yellow: the file selected,
// orange: the catalogue, blue: reserved tracks (before the catalogue), dark: sector missing.
// A click on a sector of a file selects this file.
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
    const int SectorsPerTrack = 9;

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

    SectorUse[] _map = Array.Empty<SectorUse>();
    int[] _owner = Array.Empty<int>();
    int _tracks;
    byte _firstId;
    int _selected = -1;

    /// <summary>A sector of a file was clicked: index of the file in the catalogue.</summary>
    public event Action<int> FileClicked;

    public void SetMap(SectorUse[] map, int[] owner, int tracks, byte firstId)
    {
        bool resized = tracks != _tracks;
        _map = map ?? Array.Empty<SectorUse>();
        _owner = owner ?? Array.Empty<int>();
        _tracks = map == null ? 0 : tracks;
        _firstId = firstId;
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

    protected override Size MeasureOverride(Size availableSize) =>
        new(HeaderWidth + Math.Max(1, _tracks) * Cell + 1, HeaderHeight + SectorsPerTrack * Cell + 1);

    FormattedText Text(string s, IBrush brush, double size = 11) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size, brush);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_tracks == 0)
            return;
        Pen grid = new(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18)), 1);
        // track numbers
        for (int t = 0; t < _tracks; t++)
        {
            Rect r = new(HeaderWidth + t * Cell, 0, Cell, HeaderHeight);
            context.FillRectangle(HeaderBrush, r);
            FormattedText txt = Text(t.ToString(), HeaderText, t >= 100 ? 9 : 11);
            context.DrawText(txt, new Point(r.X + (Cell - txt.Width) / 2, (HeaderHeight - txt.Height) / 2));
        }
        // sector IDs
        for (int s = 0; s < SectorsPerTrack; s++)
        {
            Rect r = new(0, HeaderHeight + s * Cell, HeaderWidth, Cell);
            context.FillRectangle(HeaderBrush, r);
            FormattedText txt = Text("&" + (_firstId + s).ToString("X2"), HeaderText);
            context.DrawText(txt, new Point(r.X + (HeaderWidth - txt.Width) / 2, r.Y + (Cell - txt.Height) / 2));
        }
        for (int t = 0; t < _tracks; t++)
            for (int s = 0; s < SectorsPerTrack; s++)
            {
                int i = t * SectorsPerTrack + s;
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
                Rect r = new(HeaderWidth + t * Cell, HeaderHeight + s * Cell, Cell, Cell);
                context.FillRectangle(brush, r);
                context.DrawRectangle(grid, r);
            }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point p = e.GetPosition(this);
        int t = (int)((p.X - HeaderWidth) / Cell), s = (int)((p.Y - HeaderHeight) / Cell);
        if (p.X < HeaderWidth || p.Y < HeaderHeight || t >= _tracks || s >= SectorsPerTrack)
            return;
        int i = t * SectorsPerTrack + s;
        if (i < _owner.Length && _owner[i] >= 0)
            FileClicked?.Invoke(_owner[i]);
    }
}
