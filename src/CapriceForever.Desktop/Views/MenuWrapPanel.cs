// Panel of the titles of the menu bar: on one line when they fit in the window, else on two lines (the titles that
// do not fit on the first line go to the second). When even two lines are too narrow, the two lines are made as even
// as possible and the menu bar scrolls sideways with its < and > buttons (MainWindow.MenuScroll.cs).
// The width used is that of the ScrollViewer around the menu (which itself gives its content an infinite width).
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace CapriceForever.Desktop.Views;

public sealed class MenuWrapPanel : Panel
{
    const int MaxRows = 2;

    ScrollViewer _scroll;
    readonly List<int> _rowStarts = [];       // index of the first title of each line
    double _rowHeight;

    /// <summary>Number of lines of titles (1 or 2).</summary>
    public int Rows => _rowStarts.Count;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // the theme gives the Menu a fixed height (one line): its height follows the lines here
        Menu menu = this.FindAncestorOfType<Menu>();
        if (menu != null)
            menu.Height = double.NaN;
        _scroll = this.FindAncestorOfType<ScrollViewer>();
        if (_scroll != null)
            _scroll.SizeChanged += OnScrollSizeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_scroll != null)
            _scroll.SizeChanged -= OnScrollSizeChanged;
        _scroll = null;
        base.OnDetachedFromVisualTree(e);
    }

    void OnScrollSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5)
            InvalidateMeasure();
    }

    /// <summary>Width the titles must fit in (the visible width of the menu bar).</summary>
    double AvailableWidth(Size available)
    {
        double w = _scroll?.Bounds.Width ?? 0;
        if (w <= 1)
            w = double.IsInfinity(available.Width) ? double.PositiveInfinity : available.Width;
        // the Menu (and its border) around this panel takes a little of it
        if (_scroll != null && !double.IsInfinity(w))
        {
            Menu menu = this.FindAncestorOfType<Menu>();
            if (menu != null)
                w -= menu.Padding.Left + menu.Padding.Right + menu.BorderThickness.Left + menu.BorderThickness.Right;
        }
        return w;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        List<(int Index, double Width)> visible = [];
        _rowHeight = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            Control c = Children[i];
            c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (!c.IsVisible)
                continue;
            visible.Add((i, c.DesiredSize.Width));
            _rowHeight = Math.Max(_rowHeight, c.DesiredSize.Height);
        }
        _rowStarts.Clear();
        if (visible.Count == 0)
            return default;

        double width = AvailableWidth(availableSize);
        double total = visible.Sum(v => v.Width);
        _rowStarts.Add(0);
        if (total > width + 0.5 && visible.Count > 1)
        {
            // first line: as many titles as fit; if the rest does not fit on the second line either, two even lines
            double first = 0;
            int split = 0;
            while (split < visible.Count && first + visible[split].Width <= width + 0.5)
                first += visible[split++].Width;
            split = Math.Max(1, split);
            if (total - visible.Take(split).Sum(v => v.Width) > width + 0.5)
            {
                first = 0;
                split = 0;
                while (split < visible.Count - 1 && first + visible[split].Width / 2 < total / 2)
                    first += visible[split++].Width;
                split = Math.Max(1, split);
            }
            if (MaxRows > 1)
                _rowStarts.Add(split);
        }

        // rows in the indexes of Children
        List<int> starts = _rowStarts.Select(s => visible[s].Index).ToList();
        _rowStarts.Clear();
        _rowStarts.AddRange(starts);
        double maxRow = 0;
        for (int r = 0; r < _rowStarts.Count; r++)
        {
            int from = _rowStarts[r], to = r + 1 < _rowStarts.Count ? _rowStarts[r + 1] : Children.Count;
            double w = 0;
            for (int i = from; i < to; i++)
                if (Children[i].IsVisible)
                    w += Children[i].DesiredSize.Width;
            maxRow = Math.Max(maxRow, w);
        }
        // one line: the height of the menu bar of the theme; two lines: a little less each
        double barHeight = this.TryFindResource("MenuBarHeight", out object h) && h is double d && d > 0 ? d : 32;
        _rowHeight = Math.Max(_rowHeight, _rowStarts.Count == 1 ? barHeight : Math.Min(barHeight, _rowHeight + 9));
        return new Size(maxRow, _rowHeight * _rowStarts.Count);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int r = 0; r < _rowStarts.Count; r++)
        {
            int from = _rowStarts[r], to = r + 1 < _rowStarts.Count ? _rowStarts[r + 1] : Children.Count;
            double x = 0;
            for (int i = from; i < to; i++)
            {
                Control c = Children[i];
                if (!c.IsVisible)
                    continue;
                c.Arrange(new Rect(x, r * _rowHeight, c.DesiredSize.Width, _rowHeight));
                x += c.DesiredSize.Width;
            }
        }
        // children before the first visible one (hidden) get an empty place
        for (int i = 0; i < (_rowStarts.Count > 0 ? _rowStarts[0] : Children.Count); i++)
            Children[i].Arrange(default);
        return finalSize;
    }
}
