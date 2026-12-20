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
        if (_pasting)
        {
            StopPaste();
            return;
        }
        await PasteClipboard();
    }

    /// <summary>Types the text of the clipboard on the CPC; false if there is no text.</summary>
    public async Task<bool> PasteClipboard()
    {
        string text = null;
        try
        {
            text = Clipboard != null ? await Clipboard.TryGetTextAsync() : null;
        }
        catch (Exception)
        {
        }
        if (string.IsNullOrEmpty(text))
        {
            Flash(Lang.T("Main.ClipboardContainsNoText"));
            return false;
        }
        // converted for the keyboard of the running CPC (its language), on the emulation thread
        (string keys, int skipped) = await _runner.InvokeAsync(m => (m.TextForKeyboard(text, out int s), s));
        int count = keys.Length - keys.Split(CpcMachine.AutoTypeShortPause).Length + 1;
        if (count == 0)
        {
            Flash(Lang.T("Main.NoCharacterClipboardCanTypedCPC"));
            return false;
        }
        _runner.Post(m => m.AutoType(keys));
        _pasting = true;
        _pasteStart = DateTime.Now;
        // a long text: typed in turbo
        if (count > 40 && !_runner.Turbo && !InNetGame)
        {
            _runner.Turbo = true;
            _pasteTurbo = true;
            TurboItem.IsChecked = true;
        }
        Flash(Lang.F("Main.TypingCharacter", count, (count > 1 ? "s" : "")) +
              (skipped > 0 ? Lang.F("Main.CharacterWithoutKeyCPCIgnored", skipped, (skipped > 1 ? "s" : ""), (skipped > 1 ? "s" : "")) : ""));
        PasteItem.Header = Lang.T("Main.StopTypingClipboard");
        Screen.Focus();
        return true;
    }

    void StopPaste()
    {
        _runner.Post(m => m.CancelAutoType());
        EndPaste();
        Flash(Lang.T("Main.TypingClipboardStopped"));
    }

    void EndPaste()
    {
        _pasting = false;
        if (_pasteTurbo && _runner.Turbo)
            _runner.Turbo = false;
        _pasteTurbo = false;
        PasteItem.Header = Lang.T("Main.TypeContentClipboard");
        TurboItem.IsChecked = _runner.Turbo;
    }

    /// <summary>Status timer: end of the typing (turbo back to normal), characters left in the status bar.</summary>
    string PasteStatus()
    {
        if (!_pasting)
            return "";
        int left = _runner.AutoTypeRemaining;
        // (the typing starts on the emulation thread a little after the click)
        if (!_runner.IsAutoTyping && DateTime.Now - _pasteStart > TimeSpan.FromSeconds(1))
        {
            EndPaste();
            return "";
        }
        return Lang.F("Main.TypingChar", left);
    }
}
