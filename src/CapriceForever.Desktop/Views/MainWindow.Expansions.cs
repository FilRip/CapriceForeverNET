// X-Mem, X-Mass, Albireo and Symbiface II on the side of the window: Outils > Opérations Albireo (monitoring), the
// X-Mem and Symbiface II messages, the X-Mass activity in the status bar.
using System;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    AlbireoWindow _albireoWindow;
    volatile bool _albireoMonitor, _albireoVerbose;
    string _albireoFolder;

    /// <summary>Lines of the Albireo monitoring (emulation thread).</summary>
    public event Action<string> AlbireoLine;

    /// <summary>Shared folder of the Albireo of the current machine, null without Albireo.</summary>
    public string AlbireoFolder => _albireoFolder;

    void InitExpansions()
    {
        // new machine: monitoring, messages of the X-Mem
        _runner.MachineStarted += m =>
        {
            m.AlbireoLog += line => AlbireoLine?.Invoke(line);
            m.XMemSaved += error =>
            {
                if (error != null)
                    Dispatcher.UIThread.Post(() => Flash(error));
            };
            // Symbiface II: its ROMs that cannot be saved, its disk that cannot be written back (not each file written)
            m.Symbiface2RomsSaved += error =>
            {
                if (error != null)
                    Dispatcher.UIThread.Post(() => Flash(error));
            };
            m.Symbiface2Log += line =>
            {
                if (!line.StartsWith("Symbiface II: + ", StringComparison.Ordinal) && !line.StartsWith("Symbiface II: - ", StringComparison.Ordinal)
                    && !line.StartsWith("Symbiface II: * ", StringComparison.Ordinal))
                    Dispatcher.UIThread.Post(() => Flash(line));
            };
            // RSF3: the errors of its folders (not each ROM or file written)
            m.Rsf3Log += line =>
            {
                if (!line.EndsWith(" *", StringComparison.Ordinal) && !line.EndsWith(" -", StringComparison.Ordinal) && !line.StartsWith("RSF3: + ", StringComparison.Ordinal)
                    && !line.StartsWith("RSF3: - ", StringComparison.Ordinal) && !line.StartsWith("RSF3: * ", StringComparison.Ordinal))
                    Dispatcher.UIThread.Post(() => Flash(line));
            };
            m.AlbireoMonitor = _albireoMonitor;
            m.AlbireoVerbose = _albireoVerbose;
            string folder = m.AlbireoFolder;
            Dispatcher.UIThread.Post(() =>
            {
                _albireoFolder = folder;
                _albireoWindow?.UpdateState();
            });
        };
    }

    public void SetAlbireoMonitor(bool on)
    {
        _albireoMonitor = on;
        _runner.Post(m => m.AlbireoMonitor = on);
    }

    public void SetAlbireoVerbose(bool on)
    {
        _albireoVerbose = on;
        _runner.Post(m => m.AlbireoVerbose = on);
    }

    void OnAlbireoOperations(object sender, RoutedEventArgs e) => OpenAlbireoWindow();

    /// <summary>Outils > Opérations Albireo (or brings it to the front).</summary>
    public AlbireoWindow OpenAlbireoWindow()
    {
        if (_albireoWindow != null)
        {
            _albireoWindow.Activate();
            return _albireoWindow;
        }
        _albireoWindow = new AlbireoWindow(this);
        WindowPlacement.Attach(_albireoWindow, "Albireo", _settings);
        _albireoWindow.Closed += (_, _) =>
        {
            _albireoWindow = null;
            SetAlbireoMonitor(false);
        };
        SetAlbireoMonitor(true);
        _albireoWindow.Show(this);
        return _albireoWindow;
    }
}
