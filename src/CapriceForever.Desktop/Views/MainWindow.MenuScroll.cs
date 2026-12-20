// Menu bar too wide for the window even on two lines (MenuWrapPanel): buttons < and > (and the mouse wheel) show the hidden menu titles.
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    void InitMenuScroll()
    {
        MenuScroll.ScrollChanged += (_, _) => UpdateMenuScrollButtons();
        MenuScroll.SizeChanged += (_, _) => UpdateMenuScrollButtons();
        MainMenu.SizeChanged += (_, _) => UpdateMenuScrollButtons();
        // the wheel over the menu bar scrolls it sideways
        MenuScroll.PointerWheelChanged += (_, e) =>
        {
            if (!MenuScrollButtons.IsVisible)
                return;
            ScrollMenu(e.Delta.Y > 0 || e.Delta.X > 0 ? -1 : 1);
            e.Handled = true;
        };
    }

    void UpdateMenuScrollButtons()
    {
        double extent = MenuScroll.Extent.Width, viewport = MenuScroll.Viewport.Width, offset = MenuScroll.Offset.X;
        bool needed = extent > viewport + 0.5 || offset > 0.5;
        if (MenuScrollButtons.IsVisible != needed)
            MenuScrollButtons.IsVisible = needed;
        MenuLeft.IsEnabled = offset > 0.5;
        MenuRight.IsEnabled = offset + viewport < extent - 0.5;
    }

    void OnMenuLeft(object sender, RoutedEventArgs e) => ScrollMenu(-1);
    void OnMenuRight(object sender, RoutedEventArgs e) => ScrollMenu(+1);

    /// <summary>Shows the previous (-1) or next (+1) menu title that is not entirely visible.</summary>
    public void ScrollMenu(int direction)
    {
        double offset = MenuScroll.Offset.X, viewport = MenuScroll.Viewport.Width;
        System.Collections.Generic.List<(double Left, double Right)> items = MainMenu.Items.OfType<MenuItem>().Where(i => i.IsVisible)
            .Select(i => (Left: i.TranslatePoint(new Point(0, 0), MainMenu)?.X ?? 0, i.Bounds.Width))
            .Select(i => (i.Left, Right: i.Left + i.Width)).ToList();
        double target = offset;
        if (direction > 0)
        {
            // the first title cut on the right comes entirely into view
            (double Left, double Right) next = items.FirstOrDefault(i => i.Right > offset + viewport + 0.5);
            if (next != default)
                target = next.Right - viewport;
        }
        else
        {
            // the last title cut on the left comes entirely into view, at the left edge
            (double Left, double Right) previous = items.LastOrDefault(i => i.Left < offset - 0.5);
            if (previous != default)
                target = previous.Left;
        }
        target = Math.Clamp(target, 0, Math.Max(0, MenuScroll.Extent.Width - viewport));
        MenuScroll.Offset = new Vector(target, 0);
        UpdateMenuScrollButtons();
    }

    /// <summary>For the tests: first and last menu titles entirely visible.</summary>
    public string VisibleMenusForTest
    {
        get
        {
            double offset = MenuScroll.Offset.X, viewport = MenuScroll.Viewport.Width;
            System.Collections.Generic.List<string> visible = MainMenu.Items.OfType<MenuItem>().Where(i =>
            {
                double left = i.TranslatePoint(new Point(0, 0), MainMenu)?.X ?? 0;
                return left >= offset - 0.5 && left + i.Bounds.Width <= offset + viewport + 0.5;
            }).Select(i => (i.Header as string)?.Replace("_", "")).ToList();
            int rows = MainMenu.GetVisualDescendants().OfType<MenuWrapPanel>().FirstOrDefault()?.Rows ?? 0;
            return $"{rows} ligne(s), boutons {(MenuScrollButtons.IsVisible ? "visibles" : "cachés")} : {string.Join(", ", visible)}";
        }
    }
}
