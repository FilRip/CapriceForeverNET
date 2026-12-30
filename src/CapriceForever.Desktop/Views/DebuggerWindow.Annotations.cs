// Z80 debugger: the annotations of the disassembly (labels and comments of the user, kept for the session and saved
// in the folder Debugger: CapriceForever.Core.Debug.DebugAnnotations), the assistant (names of the addresses,
// comments of the firmware, the hardware, the variables of the system: DisassemblyAssistant), the copy of the lines,
// what the memory pointed by the registers holds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const string NoteIndent = "                      ";     // the column of the instructions
    const string LabelIndent = "";                    // the labels: on the left edge, before the markers of the lines

    readonly DebugAnnotations _notes = DebugAnnotations.Session;
    readonly TextBox _noteInput = new()
    {
        FontFamily = Mono,
        FontSize = 13,
        MinHeight = 0,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        IsVisible = false,
        MaxHeight = 220,
    };
    int? _noteAddress;                    // address of the annotation being written, null when none
    int _noteBlock;
    bool _noteCommitting;
    readonly CheckBox _autoComments = new()
    {
        Content = Lang.T("Debugger.AutoComments"),
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
    };
    readonly TextBlock _noteName = new() { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Opacity = 0.8, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly ComboBox _noteFiles = new() { MinWidth = 150, MaxWidth = 300 };
    readonly TextBlock _regPointers = new() { FontFamily = Mono, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Opacity = 0.85, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
    DebugSymbols _symbols;
    DateTime _lastNoteCheck = DateTime.MinValue;
    bool _checkingNotes;

    [GeneratedRegex("^\\s*([A-Za-z_][A-Za-z0-9_.]*)\\s*:\\s*(.*)$")]
    private static partial Regex LabelLine();

    [GeneratedRegex("^\\s*([A-Za-z_][A-Za-z0-9_.]*)\\s*(?:=|\\bequ\\b)\\s*(\\S+)\\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex EquLine();

    /// <summary>"Commentaires automatiques": the assistant in the disassembly, or only the labels and comments of the user.</summary>
    void InitAutoComments()
    {
        _autoComments.IsChecked = _main.Settings.DebuggerAutoComments;
        ToolTip.SetTip(_autoComments, Lang.T("Debugger.AutoCommentsTip"));
        _autoComments.Click += async (_, _) =>
        {
            _main.Settings.DebuggerAutoComments = _autoComments.IsChecked == true;
            await RefreshAsync();
        };
    }

    bool AutoComments => _autoComments.IsChecked == true;

    /// <summary>What the assistant does (Paramètres de l'assistant), when it is enabled.</summary>
    AssistantOptions Assistant => new()
    {
        Firmware = _main.Settings.DebuggerAssistFirmware,
        SystemVariables = _main.Settings.DebuggerAssistSystem,
        Hardware = _main.Settings.DebuggerAssistHardware,
        Texts = _main.Settings.DebuggerAssistTexts,
        Coverage = _main.Settings.DebuggerAssistCoverage,
    };

    /// <summary>The window "Paramètres de l'assistant": OK saves the options and shows the disassembly again.</summary>
    async Task EditAssistant()
    {
        AssistantSettingsWindow dialog = new(Assistant) { Icon = Icon };
        await dialog.ShowDialog(this);
        if (dialog.Result is AssistantOptions o)
            await SetAssistant(o);
    }

    async Task SetAssistant(AssistantOptions o)
    {
        _main.Settings.DebuggerAssistFirmware = o.Firmware;
        _main.Settings.DebuggerAssistSystem = o.SystemVariables;
        _main.Settings.DebuggerAssistHardware = o.Hardware;
        _main.Settings.DebuggerAssistTexts = o.Texts;
        _main.Settings.DebuggerAssistCoverage = o.Coverage;
        await RefreshAsync();
    }

    /// <summary>For the tests: the options of the assistant.</summary>
    public Task AssistantForTest(AssistantOptions o) => SetAssistant(o);

    /// <summary>The bar of the annotations (above the disassembly): their name, the files saved, Charger, Nouvelles.</summary>
    Control BuildNotesBar()
    {
        Button load = new() { Content = Lang.T("Debugger.AnnotationsLoad") };
        ToolTip.SetTip(load, Lang.T("Debugger.AnnotationsLoadTip"));
        load.Click += async (_, _) =>
        {
            if (_noteFiles.SelectedItem is not DebugAnnotationFile file)
                return;
            _notes.Load(file.Path);
            _status.Text = Lang.F("Debugger.AnnotationsLoaded", file.Name, file.Count);
            await RefreshAsync();
        };
        Button clear = new() { Content = Lang.T("Debugger.AnnotationsNew") };
        ToolTip.SetTip(clear, Lang.T("Debugger.AnnotationsNewTip"));
        clear.Click += async (_, _) =>
        {
            _notes.Clear();
            await RefreshAsync();
        };
        ToolTip.SetTip(_noteFiles, Lang.F("Debugger.AnnotationsFolder", DebugAnnotations.Folder));
        _noteFiles.DropDownOpened += (_, _) => FillNoteFiles();
        FillNoteFiles();
        _notes.Changed += OnNotesChanged;
        Closed += (_, _) => _notes.Changed -= OnNotesChanged;
        UpdateNoteName();
        // on two lines when the disassembly is narrow (it does not go under the registers)
        WrapPanel bar = new() { Orientation = Avalonia.Layout.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (Control c in new Control[] { new TextBlock { Text = Lang.T("Debugger.Annotations"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, _noteName, _noteFiles, load, clear })
        {
            c.Margin = new Thickness(0, 2, 6, 2);
            bar.Children.Add(c);
        }
        return bar;
    }

    void OnNotesChanged() => Dispatcher.UIThread.Post(UpdateNoteName);

    void UpdateNoteName() => _noteName.Text = _notes.Name ?? Lang.T("Debugger.AnnotationsNone");

    void FillNoteFiles()
    {
        List<DebugAnnotationFile> files = DebugAnnotations.SavedFiles();
        string selected = (_noteFiles.SelectedItem as DebugAnnotationFile)?.Path;
        _noteFiles.ItemsSource = files;
        _noteFiles.SelectedItem = files.FirstOrDefault(f => f.Path == selected) ?? files.FirstOrDefault(f => f.Name == _notes.Name) ?? files.FirstOrDefault();
    }

    // ------------------------------------------------------------------ colours of the lines
    static readonly IBrush BreakpointBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x55, 0x55));
    static readonly IBrush PcBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x60));

    /// <summary>The addresses of the lines shown whose bytes were modified (RAM changed by the user, cartridge changed).</summary>
    HashSet<ushort> _modifiedLines = [];

    /// <summary>
    /// The lines of the disassembly in colours (those of the theme: Fichier > Préférences): labels, comments of the
    /// user, automatic comments, addresses, bytes, instructions; the breakpoint in red, the PC in yellow; the bytes and
    /// the instruction of a line modified in the "modified" colour. The items stay texts (copy, tests): their colours
    /// come from their columns.
    /// </summary>
    void InitColours()
    {
        _dasm.ItemTemplate = new FuncDataTemplate<string>((text, _) => ColouredLines(text, _modifiedLines), supportsRecycling: false);
        AppTheme.Applied += OnThemeApplied;
        Closed += (_, _) => AppTheme.Applied -= OnThemeApplied;
    }

    void OnThemeApplied() => Dispatcher.UIThread.Post(async () =>
    {
        _dasm.ItemsSource = null;
        await RefreshAsync();
    });

    static TextBlock ColouredLines(string text, HashSet<ushort> modified)
    {
        TextBlock block = new() { FontFamily = Mono, FontSize = 13 };
        if (text == null)
            return block;
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
                block.Inlines.Add(new LineBreak());
            AddLine(block.Inlines, lines[i], modified);
        }
        return block;
    }

    static void Add(InlineCollection inlines, string text, IBrush brush)
    {
        if (!string.IsNullOrEmpty(text))
            inlines.Add(new Run(text) { Foreground = brush });
    }

    /// <summary>
    /// A line: "label:   ; description" (from the left edge), "                      ; comment of the user", or
    /// "●▶ 4000  CD 5A BB      call TXT_OUTPUT (#BB5A)   ; comment" (markers, address, bytes, instruction).
    /// </summary>
    static void AddLine(InlineCollection inlines, string line, HashSet<ushort> modified)
    {
        const string CommentSeparator = "   ; ";
        if (line.Length > 0 && line[0] != ' ' && line[0] != '●' && line[0] != '▶')
        {
            int colon = line.IndexOf(':');
            Add(inlines, line[..(colon + 1)], AppTheme.DasmBrush("DasmLabel"));
            Add(inlines, line[(colon + 1)..], AppTheme.DasmBrush("DasmAuto"));
            return;
        }
        if (line.TrimStart().StartsWith(';'))
        {
            Add(inlines, line, AppTheme.DasmBrush("DasmComment"));
            return;
        }
        if (line.Length < 7)
        {
            Add(inlines, line, AppTheme.DasmBrush("DasmInstruction"));
            return;
        }
        Add(inlines, line[..1], BreakpointBrush);
        Add(inlines, line[1..2], PcBrush);
        Add(inlines, line[2..3], HeatBrush(line[2]) ?? AppTheme.DasmBrush("DasmInstruction"));
        Add(inlines, line[3..7], AppTheme.DasmBrush("DasmAddress"));
        // a line whose bytes were modified: its bytes and its instruction in the "modified" colour
        bool changed = modified.Count > 0 && ushort.TryParse(line[3..7], System.Globalization.NumberStyles.HexNumber, null, out ushort address)
                       && modified.Contains(address);
        int text = Math.Min(22, line.Length);
        Add(inlines, line[7..text], AppTheme.DasmBrush(changed ? "Modified" : "DasmBytes"));
        string rest = line[text..];
        int comment = rest.IndexOf(CommentSeparator, StringComparison.Ordinal);
        Add(inlines, comment < 0 ? rest : rest[..comment], AppTheme.DasmBrush(changed ? "Modified" : "DasmInstruction"));
        if (comment >= 0)
            Add(inlines, rest[comment..], AppTheme.DasmBrush("DasmAuto"));
    }

    // ------------------------------------------------------------------ export .asm
    /// <summary>The button "Exporter .asm...", under the disassembly.</summary>
    Control BuildExportButton()
    {
        Button export = new() { Content = Lang.T("Debugger.AsmExportMenu"), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        ToolTip.SetTip(export, Lang.T("Debugger.AsmExportTip"));
        export.Click += async (_, _) => await ExportAsm();
        return export;
    }
    /// <summary>
    /// "Exporter .asm...": the area chosen (from the selected line, 256 bytes; entry: its start), written as a source
    /// with the labels, the comments and the data (CapriceForever.Core.Debug.AsmExport).
    /// </summary>
    async Task ExportAsm()
    {
        ushort first = _dasm.SelectedIndex >= 0 && _dasm.SelectedIndex < _lines.Count ? _lines[_dasm.SelectedIndex].Address : _dasmStart;
        AsmExportWindow dialog = new(first, (ushort)Math.Min(0xFFFF, first + 0xFF), first, AutoComments, TryAddressOrName) { Icon = Icon };
        await dialog.ShowDialog(this);
        if (dialog.Result is not (ushort start, ushort end, ushort entry, bool automatic))
            return;
        string text = await AsmText(start, end, entry, automatic);
        string baseName = _notes.Name ?? "desassemblage";
        Avalonia.Platform.Storage.IStorageFile file = await StorageProvider.SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = Lang.T("Debugger.AsmExport"),
            SuggestedFileName = $"{baseName} {start:X4}-{end:X4}.asm",
            DefaultExtension = "asm",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType(Lang.T("Disassembler.AsmFiles")) { Patterns = ["*.asm", "*.txt"] }],
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        try
        {
            await File.WriteAllTextAsync(path, text.Replace("\n", Environment.NewLine));
            _status.Text = Lang.F("Debugger.AsmSaved", path);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
    }

    /// <summary>The source of an area (the block shown: memory of the Z80, RAM, ROM).</summary>
    Task<string> AsmText(ushort start, ushort end, ushort entry, bool automatic)
    {
        int block = _block;
        Dictionary<ushort, string> labels = _notes.Labels(block);
        Dictionary<ushort, string> firstLines = _notes.FirstCommentLines(block);
        Dictionary<ushort, string> comments = [];
        foreach (KeyValuePair<(int Block, ushort Address), DebugAnnotation> p in _notes.Items)
            if (p.Value.Comment != null && (p.Key.Block == block || (p.Key.Block == 0 && !comments.ContainsKey(p.Key.Address))))
                comments[p.Key.Address] = p.Value.Comment;
        Func<ushort, DataDirective?> data = _notes.DataDirectives(block);
        AssistantOptions assistant = Assistant;
        bool french = Lang.Code == "fr";
        string title = Lang.F("Debugger.AsmTitle", DateTime.Now.ToString("g", System.Globalization.CultureInfo.CurrentCulture));
        return _runner.InvokeAsync(m =>
        {
            DebugSymbols symbols = DebugSymbols.Of(m, labels, firstLines, french, assistant);
            DasmOptions options = new() { Automatic = automatic, Data = data, Assistant = assistant, Executed = ExecutedOf(m, block, assistant) };
            return AsmExport.Export(a => m.DisassembleLine(a, block), a => m.PeekBlock(block, a), start, end, entry, options, symbols, labels, comments, title);
        });
    }

    /// <summary>For the tests: the source of an area.</summary>
    public Task<string> AsmForTest(ushort start, ushort end, ushort entry) => AsmText(start, end, entry, AutoComments);

    // ------------------------------------------------------------------ the tab of the labels
    readonly ListBox _labelList = new() { FontFamily = Mono, FontSize = 12, MinHeight = 80 };
    List<(int Block, ushort Address)> _labelKeys = [];

    /// <summary>The tab "Labels": the labels of the user by address (double-click, Enter: there; Suppr: removed).</summary>
    Control BuildLabelsTab()
    {
        _labelList.DoubleTapped += async (_, _) => await ShowLabel(_labelList.SelectedIndex);
        _labelList.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await ShowLabel(_labelList.SelectedIndex);
            }
            else if (e.Key == Key.Delete)
            {
                e.Handled = true;
                await RemoveLabel(_labelList.SelectedIndex);
            }
            else if (e.Key == Key.X && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                await LabelReferences(_labelList.SelectedIndex);
            }
        };
        // right click: find all the references of the label
        MenuItem find = new() { Header = Lang.T("Debugger.RefsFindMenu") };
        find.Click += async (_, _) => await LabelReferences(_labelList.SelectedIndex);
        _labelList.ContextMenu = new ContextMenu { Items = { find } };
        ToolTip.SetTip(_labelList, Lang.T("Debugger.LabelsHelp"));
        _notes.Changed += FillLabelsLater;
        Closed += (_, _) => _notes.Changed -= FillLabelsLater;
        FillLabels();
        DockPanel panel = new() { Margin = new Thickness(0, 6, 0, 0) };
        TextBlock help = new() { Text = Lang.T("Debugger.LabelsHelp"), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(help, Avalonia.Controls.Dock.Top);
        panel.Children.Add(help);
        panel.Children.Add(_labelList);
        return panel;
    }

    void FillLabelsLater() => Dispatcher.UIThread.Post(FillLabels);

    /// <summary>"&amp;4000  sousFonction1   ; first line of its comment" (block of the RAM or ROM in front when not 0).</summary>
    void FillLabels()
    {
        List<KeyValuePair<(int Block, ushort Address), DebugAnnotation>> items =
            [.. _notes.Items.Where(p => p.Value.Label != null).OrderBy(p => p.Key.Block).ThenBy(p => p.Key.Address)];
        _labelKeys = [.. items.Select(p => p.Key)];
        _labelList.ItemsSource = items.Count == 0 ? [Lang.T("Debugger.NoLabels")] : items.Select(p =>
        {
            string block = p.Key.Block == 0 ? "" : p.Key.Block > 0 ? $"[{p.Key.Block * 64}-{p.Key.Block * 64 + 64}] " : $"[{RomName(p.Key.Block)}] ";
            string comment = p.Value.Comment?.Split('\n')[0].Trim();
            return $"{block}&{p.Key.Address:X4}  {p.Value.Label}" + (string.IsNullOrEmpty(comment) ? "" : "   ; " + comment);
        }).ToList();
    }

    /// <summary>The disassembly goes to a label (in its block of the RAM or ROM, machine paused for another block).</summary>
    async Task ShowLabel(int index)
    {
        if (index < 0 || index >= _labelKeys.Count)
            return;
        (int block, ushort address) = _labelKeys[index];
        await GoTo(block, address, $"&{address:X4} : {_notes.Get(block, address)?.Label}");
    }

    /// <summary>The disassembly goes to an address of a block of the RAM or ROM (machine paused for another block).</summary>
    async Task GoTo(int block, ushort address, string status)
    {
        if (block != 0 && !_runner.Paused)
        {
            _status.Text = Lang.T("Debugger.PauseMachineF5SeeAnotherPartRAM");
            return;
        }
        if (block != _block)
            SetBlock(block);
        _followPc.IsChecked = false;
        _dasmStart = await _runner.InvokeAsync(m => m.DisassemblyStartBefore(address, 6, block));
        _dasmAddress.Text = $"&{address:X4}";
        await RefreshAsync();
        while (_refreshing)
            await Task.Delay(10);
        int line = _lines.FindIndex(l => l.Address == address);
        if (line >= 0)
        {
            _dasm.SelectedIndex = line;
            FocusDasmLine();
        }
        _status.Text = status;
    }

    async Task LabelReferences(int index)
    {
        if (index >= 0 && index < _labelKeys.Count)
            await FindReferences(_labelKeys[index].Block, _labelKeys[index].Address);
    }

    /// <summary>Suppr in the tab of the labels: the label is removed (its comment stays).</summary>
    async Task RemoveLabel(int index)
    {
        if (index < 0 || index >= _labelKeys.Count)
            return;
        (int block, ushort address) = _labelKeys[index];
        DebugAnnotation a = _notes.Get(block, address);
        if (a == null)
            return;
        string name = a.Label;
        _notes.Set(block, address, null, a.Comment, a.Fingerprint, null, a.Data);
        FillLabels();
        _labelList.SelectedIndex = Math.Min(index, _labelKeys.Count - 1);
        _status.Text = Lang.F("Debugger.LabelRemoved", name);
        await RefreshAsync();
    }

    // ------------------------------------------------------------------ editing a note
    /// <summary>Enter on a line: its label and its comment, in a box over the line.</summary>
    void StartNote(int index)
    {
        if (index < 0 || index >= _lines.Count)
            return;
        StopAssembler();
        ushort address = _lines[index].Address;
        _noteAddress = address;
        _noteBlock = _block;
        DebugAnnotation a = _notes.Get(_block, address);
        StringBuilder text = new();
        if (a?.Label != null)
            text.Append(a.Label).Append(':');
        if (a?.Comment != null)
            text.Append(text.Length > 0 ? "\n" : "").Append(a.Comment);
        if (a?.Data != null)
            text.Append(text.Length > 0 ? "\n" : "").Append(a.Data);
        _noteInput.Text = text.ToString();
        _noteInput.IsVisible = true;
        _dasm.SelectedIndex = index;
        PlaceNote();
        _status.Text = Lang.F("Debugger.NoteHint", address);
        Dispatcher.UIThread.Post(() =>
        {
            _noteInput.Focus();
            _noteInput.CaretIndex = _noteInput.Text?.Length ?? 0;
        }, DispatcherPriority.Input);
    }

    void PlaceNote()
    {
        if (_noteAddress is not int address)
            return;
        int index = _lines.FindIndex(l => l.Address == address);
        if (index < 0)
            return;
        _dasm.UpdateLayout();
        if (_dasm.ContainerFromIndex(index) is not Control item)
        {
            Dispatcher.UIThread.Post(PlaceNote, DispatcherPriority.Render);
            return;
        }
        Point? origin = item.TranslatePoint(new Point(0, 0), _dasmOverlay);
        if (origin == null)
            return;
        double left = origin.Value.X + 4;
        Canvas.SetLeft(_noteInput, left);
        Canvas.SetTop(_noteInput, origin.Value.Y);
        _noteInput.Width = Math.Max(260, _dasmOverlay.Bounds.Width - left - 4);
    }

    void StopNote()
    {
        if (_noteAddress == null)
            return;
        _noteAddress = null;
        _noteInput.IsVisible = false;
        if (_noteInput.IsFocused)
            FocusDasmLine();
    }

    async void OnNoteKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            StopNote();
            _status.Text = "";
            return;
        }
        if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            await CommitNote();
        }
    }

    /// <summary>
    /// The text of the box: "nom:" on the first line is the label of the line (the rest of the line, and the other
    /// lines, the comment); "nom = &amp;1234" names another address (a variable...); empty: the annotation is removed.
    /// </summary>
    async Task CommitNote()
    {
        if (_noteAddress is not int address || _noteCommitting)
            return;
        _noteCommitting = true;
        try
        {
            int block = _noteBlock;
            string label = null;
            List<string> comment = [];
            List<(string Name, ushort Address)> equs = [];
            string data = null;
            string[] lines = (_noteInput.Text ?? "").Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                // "db 16", "dw 4", "text 12", "code": the data that start at the line
                if (DebugAnnotations.TryParseData(l, out _, out _))
                {
                    data = string.Join(' ', l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
                    continue;
                }
                Match equ = EquLine().Match(l);
                if (equ.Success && TryParseAddress(equ.Groups[2].Value, out ushort at))
                {
                    equs.Add((equ.Groups[1].Value, at));
                    continue;
                }
                // "name:" (alone, or followed by "; comment") on the first line: the label of the line
                Match m = i == 0 ? LabelLine().Match(l) : Match.Empty;
                if (m.Success && (m.Groups[2].Value.Length == 0 || m.Groups[2].Value.StartsWith(';')))
                {
                    label = m.Groups[1].Value;
                    l = m.Groups[2].Value;
                    if (l.Length == 0)
                        continue;
                }
                l = l.TrimStart();
                if (l.StartsWith(';'))
                    l = l[1..].TrimStart();
                comment.Add(l);
            }
            while (comment.Count > 0 && comment[^1].Length == 0)
                comment.RemoveAt(comment.Count - 1);
            string text = comment.Count == 0 ? null : string.Join('\n', comment);
            string suggested = await SuggestedNotesName();
            byte[] print = await Fingerprint(block, (ushort)address);
            bool existed = _notes.Get(block, (ushort)address) != null;
            _notes.Set(block, (ushort)address, label, text, print, suggested, data);
            foreach ((string name, ushort at) in equs)
            {
                DebugAnnotation old = _notes.Get(0, at);
                _notes.Set(0, at, name, old?.Comment, await Fingerprint(0, at), suggested, old?.Data);
            }
            StopNote();
            _status.Text = label != null || text != null || data != null || equs.Count > 0 ? Lang.F("Debugger.NoteSaved", address, _notes.Name)
                : existed ? Lang.F("Debugger.NoteRemoved", address) : "";
            await RefreshAsync();
        }
        finally
        {
            _noteCommitting = false;
        }
    }

    Task<byte[]> Fingerprint(int block, ushort address) => _runner.InvokeAsync(m =>
    {
        byte[] b = new byte[DebugAnnotations.FingerprintSize];
        for (int i = 0; i < b.Length; i++)
            b[i] = m.PeekBlock(block, (ushort)(address + i));
        return b;
    });

    /// <summary>The name of a new file of annotations: the disk in drive A, or the tape (else the date).</summary>
    async Task<string> SuggestedNotesName()
    {
        if (_notes.Name != null)
            return null;
        string name = await _runner.InvokeAsync(m => m.GetDiskName(DiskDrive.A));
        return string.IsNullOrWhiteSpace(name) ? null : Path.GetFileNameWithoutExtension(name);
    }

    /// <summary>For the tests: the annotation of an address written as in the box (Enter on its line).</summary>
    public async Task<string> NoteForTest(ushort address, string text)
    {
        _followPc.IsChecked = false;
        _dasmStart = address;
        await RefreshAsync();
        StartNote(0);
        _noteInput.Text = text;
        await CommitNote();
        return _status.Text;
    }

    /// <summary>For the tests: the lines chosen are copied (Ctrl+C); the text given to the clipboard.</summary>
    public async Task<string> CopyForTest(int first, int count)
    {
        _dasm.Selection.Clear();
        for (int i = first; i < first + count; i++)
            _dasm.Selection.Select(i);
        return await CopySelectedLines();
    }

    public async Task AutoCommentsForTest(bool on)
    {
        _autoComments.IsChecked = on;
        _main.Settings.DebuggerAutoComments = on;
        await RefreshAsync();
    }

    public Task CheckSavedNotesForTest() => CheckSavedNotes(now: true);
    public IReadOnlyList<string> LabelsForTest => _labelList.ItemsSource as IReadOnlyList<string>;
    public Task ShowLabelForTest(int index) => ShowLabel(index);
    public void SelectTabForTest(int index) => _tabs.SelectedIndex = index;
    public string StackForTest => _stack.Text;

    /// <summary>For the tests: breakpoints added at these addresses, then the first ones chosen and removed (Suppr).</summary>
    public async Task<int> BreakpointsDeleteForTest(ushort[] addresses, int remove)
    {
        foreach (ushort a in addresses)
            _breakpoints.Add(new DebugBreakpoint(BreakpointKind.Execute, a, false, false, 0));
        await PushBreakpoints();
        _bpList.Selection.Clear();
        for (int i = 0; i < remove; i++)
            _bpList.Selection.Select(i);
        _bpList.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Delete });
        while (_refreshing)
            await Task.Delay(10);
        await Task.Delay(100);
        return _breakpoints.Count;
    }
    public string RegisterPointersForTest => _regPointers.Text;

    // ------------------------------------------------------------------ the files saved, found again
    /// <summary>
    /// The annotations of a file saved come back by themselves when their bytes are found in the memory (the same
    /// program): when the session has none, or when those of the session are no longer found. At most every 4 s.
    /// </summary>
    async Task CheckSavedNotes(bool now = false)
    {
        if (_checkingNotes || (!now && DateTime.Now - _lastNoteCheck < TimeSpan.FromSeconds(4)))
            return;
        _checkingNotes = true;
        _lastNoteCheck = DateTime.Now;
        try
        {
            List<DebugAnnotationFile> files = DebugAnnotations.SavedFiles().Where(f => f.Name != _notes.Name).ToList();
            if (files.Count == 0)
                return;
            string current = _notes.Count > 0 ? "x" : null;
            (DebugAnnotationFile File, double Ratio)? best = await _runner.InvokeAsync(m =>
            {
                Func<int, ushort, byte> peek = m.PeekBlock;
                if (current != null)
                {
                    (double ratio, int count) = _notes.Match(peek);
                    if (count == 0 || ratio >= 0.5)
                        return ((DebugAnnotationFile, double)?)null;
                }
                (DebugAnnotationFile, double)? found = null;
                foreach (DebugAnnotationFile f in files)
                {
                    (double ratio, int count) = DebugAnnotations.Match(f.Path, peek);
                    if (count >= 2 && ratio >= 0.85 && (found == null || ratio > found.Value.Item2))
                        found = (f, ratio);
                }
                return found;
            });
            if (best is not (DebugAnnotationFile file, double r))
                return;
            _notes.Load(file.Path);
            _status.Text = Lang.F("Debugger.AnnotationsResumed", file.Name, (int)Math.Round(r * 100));
            await RefreshAsync();
        }
        catch (Exception)
        {
        }
        finally
        {
            _checkingNotes = false;
        }
    }

    // ------------------------------------------------------------------ the lines shown
    /// <summary>
    /// The text of a line of the list: its label (of the user; of the firmware, SCREEN with the automatic comments),
    /// the comment of the user, then the instruction with the names of its addresses and the comment of the assistant.
    /// </summary>
    string LineText(CpcMachine.DasmLine l, AnnotatedLine annotated, DebugSymbols symbols, int block, bool breakpoint, bool pc, bool automatic, char heat = ' ')
    {
        StringBuilder sb = new();
        DebugAnnotation note = _notes.Get(block, l.Address);
        string label = note?.Label ?? (automatic ? symbols?.NameAt(l.Address) : symbols?.UserLabel(l.Address));
        if (label != null)
        {
            sb.Append(LabelIndent).Append(label).Append(':');
            if (automatic && note?.Label == null && symbols?.FirmwareAt(l.Address) is FirmwareCall call)
                sb.Append("   ; ").Append(symbols.French ? call.French : call.English);
            sb.Append('\n');
        }
        sb.Append(DisassemblyAssistant.CommentLines(note?.Comment, NoteIndent));
        sb.Append(breakpoint ? "●" : " ").Append(pc ? "▶" : " ").Append(heat).Append(l.Address.ToString("X4")).Append("  ")
          .Append(l.Bytes.PadRight(12)).Append(' ').Append(annotated.Text ?? l.Text);
        if (annotated.Comment != null)
            sb.Append("   ; ").Append(annotated.Comment);
        return sb.ToString();
    }

    /// <summary>Ctrl+C: the lines chosen (Shift / Ctrl + click, even out of view), as shown, to the clipboard (the text copied).</summary>
    async Task<string> CopySelectedLines()
    {
        // the lines chosen, those out of view too (scrolled away)
        List<string> chosen = await SelectedTexts();
        if (chosen.Count == 0)
            return null;
        StringBuilder sb = new();
        foreach (string item in chosen)
        {
            foreach (string line in item.Split('\n'))
            {
                string l = line.Length >= 3 && (line[0] == '●' || line[1] == '▶' || IsHeat(line[2])) ? "   " + line[3..] : line;
                sb.Append(l.TrimEnd()).Append(Environment.NewLine);
            }
        }
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(sb.ToString());
        _status.Text = Lang.F("Debugger.LinesCopied", chosen.Count);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ what an address holds
    string PointerInfo(ushort address)
    {
        if (_symbols == null)
            return null;
        string name = _notes.Get(_block, address)?.Label ?? _symbols.UserLabel(address) ?? (address == _symbols.ScreenStart ? DebugSymbols.ScreenLabel : null);
        string what = _symbols.FirmwareAt(address) != null ? null : _symbols.Describe(address);
        if ((address & 0xC000) == _symbols.ScreenPage && !_symbols.IsShown(address) && name == null)
            what = null;                                  // a part of the video memory not shown
        if (name == null && what == null)
            return null;
        return $"&{address:X4} : " + string.Join(" - ", new[] { name, what }.Where(s => s != null));
    }

    /// <summary>
    /// The registers that point to a known address: a label of the user, SCREEN, a variable of the system, a place
    /// shown of the screen (not the entries of the firmware: a register holds 0 or &amp;FFFF more often than a vector).
    /// </summary>
    void ShowRegisterPointers(Z80State r)
    {
        StringBuilder sb = new();
        foreach ((string name, ushort value) in new[] { ("HL", r.HL), ("DE", r.DE), ("BC", r.BC), ("IX", r.IX), ("IY", r.IY), ("SP", r.SP) })
        {
            string info = name == "BC" ? (_symbols?.UserLabel(value) is string l ? $"&{value:X4} : {l}" : null) : PointerInfo(value);
            if (info != null)
                sb.Append(name).Append(" → ").Append(info).Append('\n');
        }
        _regPointers.Text = sb.ToString().TrimEnd();
        _regPointers.IsVisible = sb.Length > 0;
    }

    /// <summary>An address typed: hexadecimal, a label of the user, an entry of the firmware (TXT_OUTPUT), SCREEN.</summary>
    bool TryAddressOrName(string text, out ushort value)
    {
        if (TryParseAddress(text, out value))
            return true;
        string name = text?.Trim();
        if (string.IsNullOrEmpty(name))
            return false;
        if (_notes.FindLabel(name) is ushort label)
        {
            value = label;
            return true;
        }
        if (string.Equals(name, DebugSymbols.ScreenLabel, StringComparison.OrdinalIgnoreCase) && _symbols != null)
        {
            value = _symbols.ScreenStart;
            return true;
        }
        string key = name.Replace(' ', '_');
        foreach (FirmwareCall c in FirmwareCalls.All)
        {
            if (string.Equals(c.Name, key, StringComparison.OrdinalIgnoreCase))
            {
                value = c.Address;
                return true;
            }
        }
        return false;
    }
}
