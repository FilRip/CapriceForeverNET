// Drive light of the status bar: the icon of the disk drive, with the letter of the drive, while the CPC reads
// a disk (the letter in red while it writes). Looked at 20 times a second.
using System;
using Avalonia.Media;
using Avalonia.Threading;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    static readonly IBrush LedReadBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0));
    static readonly IBrush LedWriteBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x50, 0x50));
    DispatcherTimer _ledTimer;
    int _ledShown = -1;

    void InitDiskLed()
    {
        _ledTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => UpdateDiskLed());
        _ledTimer.Start();
        Closed += (_, _) => _ledTimer.Stop();
    }

    void UpdateDiskLed()
    {
        int led = _runner.Paused ? 0 : _runner.DiskLed;
        if (led == _ledShown)
            return;
        _ledShown = led;
        DiskLedPanel.IsVisible = led != 0;
        if (led == 0)
            return;
        bool write = (led & 4) != 0;
        string drive = (led & 3) == 2 ? "B" : "A";
        DiskLedDrive.Text = drive;
        DiskLedDrive.Foreground = write ? LedWriteBrush : LedReadBrush;
        Avalonia.Controls.ToolTip.SetTip(DiskLedPanel, (write ? Lang.T("Debugger.Write") : Lang.T("Debugger.Read")) + Lang.F("Main.DiskDrive", drive));
    }
}
