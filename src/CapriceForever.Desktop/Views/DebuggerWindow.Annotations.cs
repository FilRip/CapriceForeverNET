// Z80 debugger: the annotations of the disassembly (labels and comments of the user, kept for the session and saved
// in the folder Debugger: CapriceForever.Core.Debug.DebugAnnotations), the assistant (names of the addresses,
// comments of the firmware, the hardware, the variables of the system: DisassemblyAssistant), the copy of the lines,
// what the memory pointed by the mouse or by the registers holds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class DebuggerWindow
{
    const string NoteIndent = "                      ";     // the column of the instructions
    const string LabelIndent = "   ";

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
    readonly TextBlock _memInfo = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 560, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Opacity = 0.85 };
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
        return new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 4),
            Children = { new TextBlock { Text = Lang.T("Debugger.Annotations"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, _noteName, _noteFiles, load, clear },
        };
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
            string[] lines = (_noteInput.Text ?? "").Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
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
            _notes.Set(block, (ushort)address, label, text, print, suggested);
            foreach ((string name, ushort at) in equs)
            {
                DebugAnnotation old = _notes.Get(0, at);
                _notes.Set(0, at, name, old?.Comment, await Fingerprint(0, at), suggested);
            }
            StopNote();
            _status.Text = label != null || text != null || equs.Count > 0 ? Lang.F("Debugger.NoteSaved", address, _notes.Name)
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
    public string MemoryInfoForTest(ushort address) => AddressInfo(address);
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
    string LineText(CpcMachine.DasmLine l, AnnotatedLine annotated, DebugSymbols symbols, int block, bool breakpoint, bool pc, bool automatic)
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
        sb.Append(breakpoint ? "●" : " ").Append(pc ? "▶" : " ").Append(' ').Append(l.Address.ToString("X4")).Append("  ")
          .Append(l.Bytes.PadRight(12)).Append(' ').Append(annotated.Text ?? l.Text);
        if (annotated.Comment != null)
            sb.Append("   ; ").Append(annotated.Comment);
        return sb.ToString();
    }

    /// <summary>Ctrl+C: the lines chosen (Shift / Ctrl + click), as shown, to the clipboard (the text copied).</summary>
    async Task<string> CopySelectedLines()
    {
        if (_dasm.ItemsSource is not IReadOnlyList<string> items)
            return null;
        List<int> chosen = [.. _dasm.Selection.SelectedIndexes.Where(i => i >= 0 && i < items.Count).OrderBy(i => i)];
        if (chosen.Count == 0)
            return null;
        StringBuilder sb = new();
        foreach (int i in chosen)
        {
            foreach (string line in items[i].Split('\n'))
            {
                string l = line.Length >= 2 && (line[0] == '●' || line[1] == '▶') ? "  " + line[2..] : line;
                sb.Append(l.TrimEnd()).Append(Environment.NewLine);
            }
        }
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(sb.ToString());
        _status.Text = Lang.F("Debugger.LinesCopied", chosen.Count);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ what an address holds
    /// <summary>"&amp;A701 : AMSDOS : numéro d'utilisateur courant" (label of the user, entry of the firmware...).</summary>
    string AddressInfo(ushort address)
    {
        if (_symbols == null)
            return null;
        string name = _notes.Get(_block, address)?.Label ?? _symbols.NameAt(address);
        string what = _symbols.Describe(address);
        if (name == null && what == null)
            return null;
        return $"&{address:X4} : " + string.Join(" - ", new[] { name, what }.Where(s => s != null));
    }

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

    void ShowMemoryInfo(ushort? address)
    {
        string info = address is ushort a ? AddressInfo(a) : null;
        _memInfo.Text = info ?? (address is ushort b ? $"&{b:X4}" : Lang.T("Debugger.MemoryInfoHint"));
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
