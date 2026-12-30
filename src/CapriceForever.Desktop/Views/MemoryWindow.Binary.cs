// Outils > Mémoire: "Importer un binaire..." writes the bytes of a file into a memory (the memory seen by the Z80, a
// block of the RAM, a ROM, a page of the cartridge), from an address chosen; a file with an AMSDOS header proposes
// its load address, and its header is left out unless asked (BinaryTransferWindow). "Exporter un binaire..." writes
// the bytes from an address to another of a memory into a file, with an AMSDOS header (binary, its entry address)
// or not. A ROM is changed only once the user agreed for it (asked at its first change, as the other writes); the
// bytes written are in the "modified" colour as the others (CpcMachine.UserEdits.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class MemoryWindow
{
    static bool _exportHeader;                       // the last choice of "Ajouter un en-tête AMSDOS" (the session)

    /// <summary>The names of the list "Mémoire :", as shown.</summary>
    List<string> BlockNames() => [.. _blockBox.ItemsSource?.Cast<object>().Select(o => o?.ToString() ?? "") ?? []];

    /// <summary>Importer un binaire...: the file chosen, then where it goes.</summary>
    async Task ImportBinary()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("Memory.BinaryImportTitle"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Lang.T("Memory.BinaryFiles")) { Patterns = ["*.bin", "*.rom", "*.scr", "*.dat", "*.raw"] }, FilePickerFileTypes.All],
        });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path == null)
            return;
        byte[] data;
        try
        {
            data = await File.ReadAllBytesAsync(path);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            return;
        }
        AmsdosHeader header = AmsdosHeader.Read(data);
        BinaryTransferWindow dlg = new(false, Path.GetFileName(path), data.Length, header, BlockNames(), _blockCodes, _block, _start);
        await dlg.ShowDialog(this);
        if (!dlg.Accepted)
            return;
        int skip = header != null && !dlg.WithHeader ? 128 : 0;
        _status.Text = await WriteBinary(Path.GetFileName(path), data.AsSpan(skip, dlg.End - dlg.Start + 1).ToArray(), dlg.Block, dlg.Start);
    }

    /// <summary>Writes bytes into a memory from an address (a ROM: asked first). Returns the status shown.</summary>
    async Task<string> WriteBinary(string name, byte[] bytes, int block, ushort start)
    {
        if (CpcMachine.IsRomBlock(block) && CpcMachine.BlockShowsRomAt(block, start)
            && !_main.RomWritesAllowed(block) && !await _main.ConfirmRomWrite(block, RomName(block)))
            return Lang.T("Memory.RomNotChanged");
        await _runner.InvokeAsync(m =>
        {
            for (int i = 0; i < bytes.Length; i++)
                m.PokeBlock(block, (ushort)(start + i), bytes[i]);
            return 0;
        });
        // the memory written shown
        if (block != _block)
            SetBlock(block);
        _start = Align(start);
        _memAddress.Text = $"&{start:X4}";
        _memory.Highlight = start;
        await RefreshAsync();
        return Lang.F("Memory.BinaryImported", name, bytes.Length, start, start + bytes.Length - 1, BlockLabel(block));
    }

    /// <summary>Exporter un binaire...: the file chosen, then what is written there.</summary>
    async Task ExportBinary()
    {
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("Memory.BinaryExportTitle"),
            SuggestedFileName = "memory.bin",
            DefaultExtension = "bin",
            FileTypeChoices = [new FilePickerFileType(Lang.T("Memory.BinaryFiles")) { Patterns = ["*.bin"] }, FilePickerFileTypes.All],
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        ushort from = _memory.Highlight is ushort h && (ushort)(h - _start) < _memory.ByteCount ? h : _start;
        BinaryTransferWindow dlg = new(true, Path.GetFileName(path), 0, null, BlockNames(), _blockCodes, _block, from, _exportHeader);
        await dlg.ShowDialog(this);
        if (!dlg.Accepted)
            return;
        _exportHeader = dlg.WithHeader;
        _status.Text = await ExportTo(path, dlg.Block, dlg.Start, dlg.End, dlg.WithHeader, dlg.Entry);
    }

    /// <summary>Writes the bytes of a memory from an address to another into a file (with an AMSDOS header or not).</summary>
    async Task<string> ExportTo(string path, int block, ushort start, ushort end, bool header, ushort entry)
    {
        int length = end - start + 1;
        byte[] bytes = await _runner.InvokeAsync(m =>
        {
            byte[] b = new byte[length];
            for (int i = 0; i < b.Length; i++)
                b[i] = m.PeekBlock(block, (ushort)(start + i));
            return b;
        });
        byte[] data = bytes;
        if (header)
        {
            (string name, string ext) = AmsdosName(Path.GetFileName(path));
            data = [.. AmsdosHeader.CreateBinary(name, ext, length, start, entry), .. bytes];
        }
        try
        {
            await File.WriteAllBytesAsync(path, data);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        return Lang.F(header ? "Memory.BinaryExportedHeader" : "Memory.BinaryExported", Path.GetFileName(path), length, start, end, BlockLabel(block));
    }

    /// <summary>The name of a file as AMSDOS writes it: 8 characters and 3 of extension, in capitals.</summary>
    static (string Name, string Ext) AmsdosName(string file)
    {
        static string Clean(string s, int max) =>
            new string(s.ToUpperInvariant().Where(c => c > ' ' && c < 0x7F && c != '.' && c != ':' && c != '*' && c != '?').Take(max).ToArray());
        string name = Clean(Path.GetFileNameWithoutExtension(file) ?? "", 8);
        string ext = Clean(Path.GetExtension(file)?.TrimStart('.') ?? "", 3);
        return (name.Length == 0 ? "MEMORY" : name, ext.Length == 0 ? "BIN" : ext);
    }

    /// <summary>The memory of a block in words: seen by the Z80, RAM from x KB, the name of the ROM.</summary>
    string BlockLabel(int block) => block == 0 ? Lang.T("Debugger.MemorySeenZ80")
        : block < 0 ? RomName(block)
        : Lang.F("Debugger.MemoryRAMKB", block * 64, block * 64 + 64);

    // ------------------------------------------------------------------ tests
    public Task<string> ImportBinaryForTest(byte[] data, int block, ushort start, bool withHeader)
    {
        int skip = AmsdosHeader.Read(data) != null && !withHeader ? 128 : 0;
        AmsdosHeader h = AmsdosHeader.Read(data);
        int length = skip > 0 ? Math.Min(h.Length, data.Length - 128) : data.Length;
        return WriteBinary("test.bin", data.AsSpan(skip, length).ToArray(), block, start);
    }

    public Task<string> ExportBinaryForTest(string path, int block, ushort start, ushort end, bool header, ushort entry) =>
        ExportTo(path, block, start, end, header, entry);
}
