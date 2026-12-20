// Outils > Opérations Albireo (TFormAlbireo of the original): monitoring of the Albireo, the commands sent by the
// CPC to its CH376 and the operations done on the shared folder, with their result. The monitoring can be paused.
using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace CapriceForever.Desktop.Views;

public sealed class AlbireoWindow : Window
{
    const int MaxLines = 3000;

    readonly MainWindow _main;
    readonly TextBox _log = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        FontFamily = new FontFamily("Consolas, Menlo, DejaVu Sans Mono, monospace"),
        FontSize = 12,
    };
    readonly ToggleButton _monitor = new() { Content = Lang.T("Albireo.Tracking"), IsChecked = true, MinWidth = 110 };
    readonly CheckBox _verbose = new() { Content = Lang.T("Albireo.ShowEverythingCommandsBytes"), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };
    readonly LinkedList<string> _lines = new();
    readonly List<string> _pending = [];
    readonly DispatcherTimer _timer;

    public AlbireoWindow(MainWindow main)
    {
        _main = main;
        Title = Lang.T("Albireo.AlbireoOperations");
        Width = 640;
        Height = 420;
        Icon = main.Icon;

        Button clear = new() { Content = Lang.T("Albireo.Clear") };
        clear.Click += (_, _) =>
        {
            _lines.Clear();
            _log.Text = "";
        };
        _verbose.IsCheckedChanged += (_, _) => _main.SetAlbireoVerbose(_verbose.IsChecked == true);
        _monitor.IsCheckedChanged += (_, _) =>
        {
            _monitor.Content = _monitor.IsChecked == true ? Lang.T("Albireo.Tracking") : Lang.T("Albireo.PausedTracking");
            _main.SetAlbireoMonitor(_monitor.IsChecked == true);
            UpdateState();
        };

        Content = new DockPanel
        {
            Margin = new Thickness(8),
            Children =
            {
                Dock(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(0, 0, 0, 4),
                    Children = { _monitor, clear, _verbose },
                }, Avalonia.Controls.Dock.Top),
                Dock(new Border { Margin = new Thickness(0, 0, 0, 6), Child = _state }, Avalonia.Controls.Dock.Top),
                _log,
            },
        };

        // the lines come from the emulation thread: shown 10 times per second
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Flush());
        _timer.Start();
        _main.AlbireoLine += OnLine;
        Closed += (_, _) =>
        {
            _timer.Stop();
            _main.AlbireoLine -= OnLine;
            _main.SetAlbireoVerbose(false);
        };
        UpdateState();
    }

    static Control Dock(Control c, Avalonia.Controls.Dock d)
    {
        DockPanel.SetDock(c, d);
        return c;
    }

    public bool Monitoring => _monitor.IsChecked == true;

    /// <summary>The machine changed (Albireo connected or not, shared folder).</summary>
    public void UpdateState()
    {
        string folder = _main.AlbireoFolder;
        _state.Text = folder == null
            ? Lang.T("Albireo.NoAlbireoThisMachineMachineMachine")
            : Lang.F("Albireo.SharedFolder", folder);
    }

    void OnLine(string line)
    {
        lock (_pending)
            _pending.Add(line);
    }

    void Flush()
    {
        List<string> lines;
        lock (_pending)
        {
            if (_pending.Count == 0)
                return;
            lines = new List<string>(_pending);
            _pending.Clear();
        }
        string time = DateTime.Now.ToString("HH:mm:ss");
        foreach (string l in lines)
        {
            _lines.AddLast($"{time}  {l}");
            if (_lines.Count > MaxLines)
                _lines.RemoveFirst();
        }
        StringBuilder sb = new();
        foreach (string l in _lines)
            sb.Append(l).Append('\n');
        _log.Text = sb.ToString();
        _log.CaretIndex = _log.Text.Length;
    }
}
