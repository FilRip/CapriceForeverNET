// Entrées > Saisir le contenu du presse-papiers (Ctrl+Maj+V): the text of the clipboard typed on the CPC keyboard,
// key after key (as the auto-type of the command line). A long text is typed in turbo, the speed coming back to
// normal at the end. The same menu item stops a typing in progress.
using System;
using System.Threading.Tasks;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    bool _pasting;          // a text of the clipboard is being typed
    bool _pasteTurbo;       // the turbo was turned on for it
    DateTime _pasteStart;

    async void OnPasteClipboard(object sender, RoutedEventArgs e)
    {
        if (_pasting) { StopPaste(); return; }
        await PasteClipboard();
    }

    /// <summary>Types the text of the clipboard on the CPC; false if there is no text.</summary>
    public async Task<bool> PasteClipboard()
    {
        string text = null;
        try { text = Clipboard != null ? await Clipboard.TryGetTextAsync() : null; }
        catch (Exception) { }
        if (string.IsNullOrEmpty(text))
        {
            Flash("Le presse-papiers ne contient pas de texte");
            return false;
        }
        // converted for the keyboard of the running CPC (its language), on the emulation thread
        var (keys, skipped) = await _runner.InvokeAsync(m => (m.TextForKeyboard(text, out int s), s));
        int count = keys.Length - keys.Split(CpcMachine.AutoTypeShortPause).Length + 1;
        if (count == 0)
        {
            Flash("Aucun caractère du presse-papiers ne peut être tapé sur le CPC");
            return false;
        }
        _runner.Post(m => m.AutoType(keys));
        _pasting = true;
        _pasteStart = DateTime.Now;
        // a long text: typed in turbo
        if (count > 40 && !_runner.Turbo)
        {
            _runner.Turbo = true;
            _pasteTurbo = true;
            TurboItem.IsChecked = true;
        }
        Flash($"Saisie de {count} caractère{(count > 1 ? "s" : "")}" +
              (skipped > 0 ? $" ({skipped} caractère{(skipped > 1 ? "s" : "")} sans touche sur le CPC, ignoré{(skipped > 1 ? "s" : "")})" : ""));
        PasteItem.Header = "Arrêter la _saisie du presse-papiers";
        Screen.Focus();
        return true;
    }

    void StopPaste()
    {
        _runner.Post(m => m.CancelAutoType());
        EndPaste();
        Flash("Saisie du presse-papiers arrêtée");
    }

    void EndPaste()
    {
        _pasting = false;
        if (_pasteTurbo && _runner.Turbo) _runner.Turbo = false;
        _pasteTurbo = false;
        PasteItem.Header = "_Saisir le contenu du presse-papiers";
        TurboItem.IsChecked = _runner.Turbo;
    }

    /// <summary>Status timer: end of the typing (turbo back to normal), characters left in the status bar.</summary>
    string PasteStatus()
    {
        if (!_pasting) return "";
        int left = _runner.AutoTypeRemaining;
        // (the typing starts on the emulation thread a little after the click)
        if (!_runner.IsAutoTyping && DateTime.Now - _pasteStart > TimeSpan.FromSeconds(1)) { EndPaste(); return ""; }
        return $"Saisie : {left} car.   ";
    }
}
