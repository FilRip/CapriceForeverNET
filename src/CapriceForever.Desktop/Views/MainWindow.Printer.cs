// Imprimante > Rediriger la sortie: what the CPC prints (PRINT #8, the firmware printer port) is written in a text
// file. The menu item has a check mark: a click when it is active stops the redirection (the file is closed).
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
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

    void InitPrinter()
    {
        // new machine (model, profile, snapshot...): the redirection goes on
        _runner.MachineStarted += m => ApplyPrinter(m);
    }

    void ApplyPrinter(CpcMachine m)
    {
        bool on;
        lock (_printerLock) on = _printerFile != null;
        m.PrinterOutput = on ? WritePrinter : null;
        m.SetPrinterOnline(on);
    }

    async void OnPrinterRedirect(object sender, RoutedEventArgs e)
    {
        if (_printerFile != null) StopPrinter();
        else
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Rediriger la sortie de l'imprimante vers",
                SuggestedFileName = "imprimante.txt",
                DefaultExtension = "txt",
                FileTypeChoices = new[] { new FilePickerFileType("Fichier texte") { Patterns = new[] { "*.txt" } } },
                ShowOverwritePrompt = true,
            });
            string path = file?.TryGetLocalPath();
            if (path != null) StartPrinter(path);
        }
        UpdatePrinterMenu();       // the check mark shows the real state (the click toggled it)
    }

    /// <summary>Creates the file and sends it all that the CPC prints from now.</summary>
    public bool StartPrinter(string path)
    {
        try
        {
            var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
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
            ShowMessage("Imprimante", $"Impossible de créer le fichier :\n{ex.Message}");
            return false;
        }
    }

    /// <summary>Stops the redirection: the printer is offline again, the file is closed.</summary>
    public void StopPrinter()
    {
        _runner.Post(m =>
        {
            m.PrinterOutput = null;
            m.SetPrinterOnline(false);
        });
        lock (_printerLock)
        {
            _printerFile?.Dispose();
            _printerFile = null;
        }
        UpdatePrinterMenu();
    }

    /// <summary>Characters received by the printer (emulation thread): 7 bits, as sent by the CPC (CR LF...).</summary>
    void WritePrinter(byte[] data)
    {
        lock (_printerLock)
        {
            if (_printerFile == null) return;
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
                    ShowMessage("Imprimante", $"Écriture impossible, redirection arrêtée :\n{ex.Message}");
                });
            }
        }
    }

    void UpdatePrinterMenu()
    {
        bool on;
        lock (_printerLock) on = _printerFile != null;
        PrinterRedirectItem.IsChecked = on;
        PrinterFileItem.IsVisible = on;
        PrinterFileItem.Header = on ? $"→ {_printerPath}" : "";
    }

    /// <summary>For the tests.</summary>
    public long PrinterBytesForTest { get { lock (_printerLock) return _printerBytes; } }
}
