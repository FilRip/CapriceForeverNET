// Outils > Mémoire: copy and paste of the selection of the dump (MemoryView.Selection.cs). Copier puts the bytes of
// the selection into the clipboard in hexadecimal separated by spaces ("C3 00 BB"). Coller reads hexadecimal values
// in the clipboard (separated by spaces or not: "C3 00 BB", "C300BB", "&C3,&00", "0xC3", on several lines) and
// writes them in place of the selection (a selection of several bytes: what goes past it is left out) or from the
// cursor (the edited byte, else the byte clicked); a ROM is changed only once the user agreed for it. The bytes
// pasted are then selected. Copier le texte / Coller le texte: the same with the characters (ASCII): copied as the
// text column shows them (without bit 7, a dot for a byte that is not printable), pasted as they are (Latin-1 codes,
// line breaks left out).
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input.Platform;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class MemoryWindow
{
    void InitClipboard()
    {
        _memory.CopyRequested += async asText => _status.Text = await CopySelection(asText);
        _memory.PasteRequested += async asText =>
        {
            string text = Clipboard == null ? null : await Clipboard.TryGetTextAsync();
            _status.Text = await Paste(text, asText);
        };
        _memory.SelectionChanged += () =>
        {
            if (_memory.Selection is (ushort start, int length))
                _status.Text = Lang.F("Memory.Selection", start, start + length - 1, length);
        };
    }

    /// <summary>
    /// The bytes from an address (read in the memory shown): hexadecimal values separated by spaces, or the characters
    /// as the text column shows them.
    /// </summary>
    async Task<string> TextOf(int block, ushort start, int length, bool asText)
    {
        byte[] bytes = await _runner.InvokeAsync(m => Enumerable.Range(0, length).Select(i => m.PeekBlock(block, (ushort)(start + i))).ToArray());
        if (asText)
            return new string([.. bytes.Select(Printable)]);
        return string.Join(" ", bytes.Select(b => b.ToString("X2")));
    }

    static char Printable(byte b)
    {
        char c = (char)(b & 0x7F);
        return c >= 32 && c < 127 ? c : '.';
    }

    /// <summary>Copier (le texte): the selection (else the edited byte) into the clipboard. Returns the status shown.</summary>
    async Task<string> CopySelection(bool asText)
    {
        (ushort start, int length) = _memory.Selection ?? (_memory.IsEditing ? (_memory.PasteTarget.Address, 1) : ((ushort)0, 0));
        if (length == 0)
            return "";
        string text = await TextOf(_block, start, length, asText);
        if (Clipboard != null)
            await Clipboard.SetTextAsync(text);
        LastCopiedForTest = text;
        return Lang.F(asText ? "Memory.CopiedText" : "Memory.Copied", length, start, start + length - 1);
    }

    /// <summary>
    /// Coller (le texte): the hexadecimal values (the characters) of a text written from the cursor or in the
    /// selection. Returns the status shown.
    /// </summary>
    async Task<string> Paste(string text, bool asText = false)
    {
        if (string.IsNullOrEmpty(text) || (!asText && string.IsNullOrWhiteSpace(text)))
            return Lang.T("Disk.PasteEmpty");
        (byte[] bytes, string error) = SectorView.ParsePaste(text, asText ? SectorView.EditMode.Text : SectorView.EditMode.Hex);
        if (bytes == null || bytes.Length == 0)
            return asText ? Lang.F("Memory.PasteNotCharacter", error ?? "") : Lang.F("Memory.PasteNotHex", error ?? "");
        (ushort start, int? limit) = _memory.PasteTarget;
        int count = Math.Min(Math.Min(bytes.Length, limit ?? bytes.Length), 0x10000 - start);
        int block = _block;
        if (CpcMachine.IsRomBlock(block) && Enumerable.Range(start, count).Any(a => CpcMachine.BlockShowsRomAt(block, (ushort)a))
            && !_main.RomWritesAllowed(block) && !await _main.ConfirmRomWrite(block, RomName(block)))
            return Lang.T("Memory.RomNotChanged");
        await _runner.InvokeAsync(m =>
        {
            for (int i = 0; i < count; i++)
                m.PokeBlock(block, (ushort)(start + i), bytes[i]);
            return 0;
        });
        _memory.StopEditing();
        _memory.Select(start, count);
        await RefreshAsync();
        return count < bytes.Length
            ? Lang.F("Memory.PastedCut", count, start, start + count - 1, bytes.Length)
            : Lang.F("Memory.Pasted", count, start, start + count - 1);
    }

    // ------------------------------------------------------------------ tests
    public string LastCopiedForTest { get; private set; }
    public Task<string> CopyForTest(bool asText = false) => CopySelection(asText);
    public Task<string> PasteForTest(string text, bool asText = false) => Paste(text, asText);
    public void SelectForTest(ushort start, int length)
    {
        if (length <= 0)
            _memory.ClearSelection();
        else
            _memory.Select(start, length);
    }
}
