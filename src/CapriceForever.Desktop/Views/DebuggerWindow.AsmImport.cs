// Z80 debugger: "Importer .asm..." (next to "Exporter .asm..."): a source file assembled (CapriceForever.Core.Debug.
// AsmImport, two passes: org, labels, equ, db / dw / ds, run, the instructions of the assembler of the debugger) and
// written into the memory chosen in the list "Mémoire" (where the Z80 sees a ROM in the memory it sees: into that ROM,
// asked once per ROM), when the machine is paused or the disassembly does not follow the PC; nothing is written when
// the source has an error (their list: line, text, message). Its labels and its comments become those of the
// debugger; its entry point (run): the disassembly goes there, or the PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    /// <summary>The button "Importer .asm...", under the disassembly.</summary>
    Control BuildImportButton()
    {
        Button import = new() { Content = Lang.T("Debugger.AsmImportMenu"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 4, 0, 0) };
        ToolTip.SetTip(import, Lang.T("Debugger.AsmImportTip"));
        import.Click += async (_, _) => await ImportAsm();
        return import;
    }

    async Task ImportAsm()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("Debugger.AsmImport"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Lang.T("Disassembler.AsmFiles")) { Patterns = ["*.asm", "*.s", "*.z80", "*.txt"] }, FilePickerFileTypes.All],
        });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path == null)
            return;
        string source;
        try
        {
            source = await File.ReadAllTextAsync(path);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            return;
        }
        await ImportSource(source, Path.GetFileName(path));
    }

    /// <summary>Assembles a source and writes it (the errors listed, nothing written then). Returns the status shown.</summary>
    async Task<string> ImportSource(string source, string name, bool askEntry = true)
    {
        AsmImportResult r = AsmImport.Assemble(source);
        if (r.Errors.Count > 0)
        {
            _status.Text = Lang.F("Debugger.AsmImportErrors", r.Errors.Count, name);
            if (askEntry)
                await ShowImportErrors(name, r.Errors);
            return _status.Text;
        }
        if (r.ByteCount == 0)
            return _status.Text = Lang.F("Debugger.AsmImportNothing", name);
        if (!CanAssemble)
            return _status.Text = Lang.T("Debugger.PauseMachineF5Assemble");
        int block = _block;
        // where each byte goes (a ROM mapped in the memory seen by the Z80: into it), the ROMs asked first
        List<int> targets = await _runner.InvokeAsync(m => r.Chunks
            .SelectMany(c => Enumerable.Range(0, c.Bytes.Length).Select(i => m.WriteTargetBlock(block, (ushort)(c.Address + i))))
            .Distinct().ToList());
        foreach (int target in targets.Where(CpcMachine.IsRomBlock))
            if (!await _main.ConfirmRomWrite(target, RomName(target)))
                return _status.Text = Lang.T("Memory.RomNotChanged");
        await _runner.InvokeAsync(m =>
        {
            foreach ((ushort address, byte[] bytes) in r.Chunks)
                for (int i = 0; i < bytes.Length; i++)
                {
                    ushort a = (ushort)(address + i);
                    m.PokeBlock(m.WriteTargetBlock(block, a), a, bytes[i]);
                }
            return 0;
        });
        // the labels and the comments of the source: those of the debugger
        string suggested = await SuggestedNotesName();
        foreach (ushort a in r.Labels.Keys.Union(r.Comments.Keys).OrderBy(a => a))
        {
            DebugAnnotation old = _notes.Get(block, a);
            r.Labels.TryGetValue(a, out string label);
            r.Comments.TryGetValue(a, out string comment);
            _notes.Set(block, a, label ?? old?.Label, comment ?? old?.Comment, await Fingerprint(block, a), suggested, old?.Data);
        }
        (ushort first, byte[] firstBytes) = r.Chunks[0];
        ushort last = (ushort)(r.Chunks[^1].Address + r.Chunks[^1].Bytes.Length - 1);
        _status.Text = Lang.F("Debugger.AsmImported", name, r.ByteCount, first, last, r.Labels.Count);
        // the disassembly at the entry point (run), or at the first byte; the PC there when asked
        ushort show = r.Entry ?? first;
        _followPc.IsChecked = false;
        _dasmStart = show;
        _dasmAddress.Text = $"&{show:X4}";
        await RefreshAsync();
        if (askEntry && r.Entry is ushort entry && !IsView && _runner.Paused)
        {
            int answer = await AskImport(Lang.T("Debugger.AsmImport"), Lang.F("Debugger.AsmImportEntry", entry),
                Lang.T("Debugger.AsmImportSetPc"), Lang.T("Main.Cancel"));
            if (answer == 0)
            {
                await _runner.InvokeAsync(m => m.SetRegister("PC", entry));
                await RefreshAsync();
            }
        }
        return _status.Text;
    }

    /// <summary>The errors of a source: line, text, message, in a window that can be read and copied.</summary>
    async Task ShowImportErrors(string name, List<AsmImportError> errors)
    {
        StringBuilder sb = new();
        foreach (AsmImportError e in errors.Take(200))
            sb.Append(Lang.F("Debugger.AsmImportErrorLine", e.Line, e.Text, e.Message)).Append('\n');
        if (errors.Count > 200)
            sb.Append("...\n");
        TextBox text = new()
        {
            Text = sb.ToString(),
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = Mono,
            FontSize = 12,
            Height = 300,
            Width = 640,
        };
        Button close = new() { Content = "OK", MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        Window dlg = new()
        {
            Icon = Icon,
            Title = Lang.F("Debugger.AsmImportErrorsTitle", name),
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Children = { new TextBlock { Text = Lang.F("Debugger.AsmImportErrors", errors.Count, name), Margin = new Thickness(0, 0, 0, 8) }, text, close },
            },
        };
        close.Click += (_, _) => dlg.Close();
        await dlg.ShowDialog(this);
    }

    /// <summary>A question with buttons; the index of the button (-1: closed).</summary>
    Task<int> AskImport(string title, string text, params string[] buttons)
    {
        TaskCompletionSource<int> tcs = new();
        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(20), MaxWidth = 520, Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, row } },
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            Button b = new() { Content = buttons[i], MinWidth = 90 };
            b.Click += (_, _) =>
            {
                tcs.TrySetResult(index);
                dlg.Close();
            };
            row.Children.Add(b);
        }
        dlg.Closed += (_, _) => tcs.TrySetResult(-1);
        dlg.ShowDialog(this);
        return tcs.Task;
    }

    /// <summary>For the tests: a source imported (no question).</summary>
    public Task<string> ImportSourceForTest(string source) => ImportSource(source, "test.asm", askEntry: false);
}
