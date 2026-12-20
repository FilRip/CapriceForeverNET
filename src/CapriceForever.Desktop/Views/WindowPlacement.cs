// Position and size of the windows (main window, Outils windows, dialogs), kept in settings.json from one start
// to the next, one entry per window. The size in the normal state is kept even when the window is closed maximized
// or in full screen; the windows that size themselves on their content keep only their position. A position
// outside the screens of now (screen unplugged...) is not used: the window is then centred on the main screen.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace CapriceForever.Desktop.Views;

public static class WindowPlacement
{
    static readonly List<string> s_open = [];
    static readonly Dictionary<string, Window> s_windows = [];

    /// <summary>The window open now with this key (null if none).</summary>
    public static Window Find(string key) => s_windows.TryGetValue(key, out Window w) ? w : null;

    /// <summary>Keys of the windows open now, in the order of their opening.</summary>
    public static IReadOnlyList<string> OpenKeys => s_open;

    /// <summary>
    /// Gives <paramref name="window"/> its saved placement (to call before showing it), and saves it again when
    /// it closes (in the settings, written to disk at once).
    /// </summary>
    public static void Attach(Window window, string key, AppSettings settings)
    {
        settings.Windows ??= [];
        window.Opened += (_, _) =>
        {
            if (!s_open.Contains(key))
                s_open.Add(key);
            s_windows[key] = window;
        };
        window.Closed += (_, _) =>
        {
            s_open.Remove(key);
            if (Find(key) == window)
                s_windows.Remove(key);
        };
#if !MOBILE
        // (Android, iOS: no position nor size, the windows are in a tab of the main view)
        bool sizeFromContent = window.SizeToContent != SizeToContent.Manual;
        PixelPoint? position = null;
        Size? size = null;
        if (settings.Windows.TryGetValue(key, out WindowBounds b))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = new PixelPoint(b.X, b.Y);
            position = window.Position;
            if (!sizeFromContent && window.CanResize && b.Width >= Math.Max(100, window.MinWidth) && b.Height >= Math.Max(80, window.MinHeight))
            {
                window.Width = b.Width;
                window.Height = b.Height;
                size = new Size(b.Width, b.Height);
            }
            if (b.Maximized && window.CanResize)
                window.WindowState = WindowState.Maximized;
            window.Opened += (_, _) => KeepOnScreen(window);
        }
        window.PositionChanged += (_, _) =>
        {
            if (window.WindowState == WindowState.Normal)
                position = window.Position;
        };
        window.SizeChanged += (_, _) =>
        {
            if (window.WindowState == WindowState.Normal)
                size = new Size(window.Width, window.Height);
        };
        window.Closing += (_, _) =>
        {
            if (window.WindowState == WindowState.Normal)
            {
                position = window.Position;
                size = new Size(window.Bounds.Width > 0 ? window.Bounds.Width : window.Width, window.Bounds.Height > 0 ? window.Bounds.Height : window.Height);
            }
            if (position is not PixelPoint p)
                return;
            Size s = size ?? new Size(window.Width, window.Height);
            settings.Windows[key] = new WindowBounds
            {
                X = p.X,
                Y = p.Y,
                Width = Math.Round(s.Width),
                Height = Math.Round(s.Height),
                Maximized = window.WindowState == WindowState.Maximized,
            };
            settings.Save();
        };
#endif
    }

#if !MOBILE
    /// <summary>The title bar must be on a screen of now; otherwise the window is centred on the main screen.</summary>
    static void KeepOnScreen(Window window)
    {
        Screens screens = window.Screens;
        if (screens.All.Count == 0)
            return;
        PixelRect title = new(window.Position.X + 40, window.Position.Y + 5, 100, 20);
        if (screens.All.Any(s => s.WorkingArea.Intersects(title)))
            return;
        Screen main = screens.Primary ?? screens.All[0];
        PixelRect area = main.WorkingArea;
        window.Position = new PixelPoint(
            area.X + Math.Max(0, (area.Width - (int)(window.Bounds.Width * main.Scaling)) / 2),
            area.Y + Math.Max(0, (area.Height - (int)(window.Bounds.Height * main.Scaling)) / 2));
    }
#endif
}
