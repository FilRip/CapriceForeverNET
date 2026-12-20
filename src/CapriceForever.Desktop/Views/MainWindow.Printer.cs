// Imprimante > Rediriger la sortie: what the CPC prints (PRINT #8, the firmware printer port) is written in a text
// file. The menu item has a check mark: a click when it is active stops the redirection (the file is closed).
// Imprimante > Voir la sortie: a window shows the text printed (since the start of the emulator). The printer is
// online while the redirection is active or the window is open.
using System;
using System.IO;
using System.Text;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    readonly object _printerLock = new();
    FileStream _printerFile;               // written on the emulation thread, under _printerLock
    string _printerPath;
    long _printerBytes;
    readonly StringBuilder _printed = new();     // text printed since the start (UI thread)
    PrinterWindow _printerWindow;

    /// <summary>Text printed (UI thread), for the Voir la sortie window.</summary>
    public event Action<string> PrinterText;
    public string PrintedText => _printed.ToString();
    public void ClearPrinted() => _printed.Clear();

    void InitPrinter()
    {
        // new machine (model, profile, snapshot...): the redirection goes on
        _runner.MachineStarted += m => ApplyPrinter(m);
    }

    void ApplyPrinter(CpcMachine m)
    {
        bool on;
        lock (_printerLock)
            on = _printerFile != null || _printerViewing;
        m.PrinterOutput = on ? WritePrinter : null;
        m.SetPrinterOnline(on);
    }

    async void OnPrinterRedirect(object sender, RoutedEventArgs e)
    {
        if (_printerFile != null)
            StopPrinter();
        else
        {
            IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
            {
                Title = Lang.T("Main.RedirectOutputPrinter"),
                SuggestedFileName = "imprimante.txt",
                DefaultExtension = "txt",
                FileTypeChoices = new[] { new FilePickerFileType(Lang.T("Main.TextFile")) { Patterns = new[] { "*.txt" } } },
                ShowOverwritePrompt = true,
            });
            string path = file?.LocalPath();
            if (path != null)
                StartPrinter(path);
        }
        UpdatePrinterMenu();       // the check mark shows the real state (the click toggled it)
    }

    /// <summary>Creates the file and sends it all that the CPC prints from now.</summary>
    public bool StartPrinter(string path)
    {
        try
        {
            FileStream fs = new(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            lock (_printerLock)
            {
                _printerFile?.Dispose();
                _printerFile = fs;
                _printerPath = path;
                _printerBytes = 0;
            }
            _runner.Post(ApplyPrinter);
            UpdatePrinterMenu();
            return true;
        }
        catch (Exception ex)
        {
            ShowMessage(Lang.T("Main.Printer"), Lang.F("Main.CannotCreateFileN", ex.Message));
            return false;
        }
    }

    /// <summary>Stops the redirection: the printer is offline again, the file is closed.</summary>
    public void StopPrinter()
    {
        lock (_printerLock)
        {
            _printerFile?.Dispose();
            _printerFile = null;
        }
        _runner.Post(ApplyPrinter);          // still online if the Voir la sortie window is open
        UpdatePrinterMenu();
    }

    bool _printerViewing;                    // the Voir la sortie window is open (read on the emulation thread)

    void OnPrinterView(object sender, RoutedEventArgs e) => OpenPrinterWindow();

    /// <summary>Opens Imprimante > Voir la sortie (or brings it to the front).</summary>
    public PrinterWindow OpenPrinterWindow()
    {
        if (_printerWindow != null)
        {
            _printerWindow.Activate();
            return _printerWindow;
        }
        _printerWindow = new PrinterWindow(this);
        WindowPlacement.Attach(_printerWindow, "Imprimante", _settings);
        _printerWindow.Closed += (_, _) =>
        {
            _printerWindow = null;
            lock (_printerLock)
                _printerViewing = false;
            _runner.Post(ApplyPrinter);
        };
        lock (_printerLock)
            _printerViewing = true;
        _runner.Post(ApplyPrinter);
        _printerWindow.Show(this);
        return _printerWindow;
    }

    /// <summary>The characters of the printer as text: CR LF and LF are new lines, the other control codes are left out.</summary>
    static string PrinterToText(byte[] data)
    {
        StringBuilder sb = new(data.Length);
        foreach (byte b in data)
        {
            char c = (char)(b & 0x7F);
            if (c == '\n' || c == '\t' || c >= ' ' && c < (char)0x7F)
                sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Characters received by the printer (emulation thread): 7 bits, as sent by the CPC (CR LF...).</summary>
    void WritePrinter(byte[] data)
    {
        string text = PrinterToText(data);
        if (text.Length > 0)
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _printed.Append(text);
                if (_printed.Length > 4_000_000)
                    _printed.Remove(0, _printed.Length - 3_000_000);   // a long session
                PrinterText?.Invoke(text);
            });
        lock (_printerLock)
        {
            if (_printerFile == null)
                return;
            try
            {
                _printerFile.Write(data, 0, data.Length);
                _printerFile.Flush();            // readable at once by another program
                _printerBytes += data.Length;
            }
            catch (Exception ex)
            {
                _printerFile.Dispose();
                _printerFile = null;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    UpdatePrinterMenu();
                    ShowMessage(Lang.T("Main.Printer"), Lang.F("Main.CannotWriteRedirectionStoppedN", ex.Message));
                });
            }
        }
    }

    void UpdatePrinterMenu()
    {
        bool on;
        lock (_printerLock)
            on = _printerFile != null;
        PrinterRedirectItem.IsChecked = on;
        PrinterFileItem.IsVisible = on;
        PrinterFileItem.Header = on ? $"→ {_printerPath}" : "";
    }

    /// <summary>For the tests.</summary>
    public long PrinterBytesForTest
    {
        get
        {
            lock (_printerLock)
                return _printerBytes;
        }
    }
}
