// Outils > Mémoire: the memory of the CPC (lines of bytes and their text), taken out of the Z80 debugger. The window
// can be resized: as many lines as its height holds, a vertical scroll bar over the 64 KB, a horizontal one when the
// lines are wider than the window. "Octets par ligne" (16) and "Groupe" (8: two spaces between the groups; 0: none)
// are kept in the settings. The list "Mémoire :" chooses what is shown: the memory seen by the Z80, a block of 64 KB of the RAM (6128,
// extensions), the lower ROM or an upper ROM present (changed once the user agreed for that ROM, asked at its first
// change; "Enregistrer la ROM..." writes it into a file). "Importer un binaire..." / "Exporter un binaire...": the bytes of a
// file into a memory, or from a memory into a file, with or without AMSDOS header (MemoryWindow.Binary.cs). Désassembler opens the Z80 debugger on the memory shown, from
// the byte framed or the first line. Aller: to an address (or a name: label of the
// debugger, entry of the firmware, SCREEN); Écrire: a byte at an address; a double-click on a byte writes in
// hexadecimal, in the text in characters. Under the bytes: what the address pointed by the mouse holds. A right
// click on a register of the debugger shows the memory at its address here (ShowMemory), as "Voir en mémoire" of
// the other windows. The bytes changed here (or by the assembler of the debugger) are in the "modified" colour of the
// theme while they differ from their value of before, those of a page of the cartridge while they differ from its file
// (CpcMachine.UserEdits.cs). Selection of bytes, Copier / Coller (right click, Ctrl+C / Ctrl+V): MemoryWindow.Clipboard.cs.
// Read 3 times a second.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed partial class MemoryWindow : Window
{
    static readonly FontFamily Mono = new("Consolas,Menlo,DejaVu Sans Mono,monospace");

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly MemoryView _memory = new(Mono, 13) { AutoLines = true };
    readonly ScrollBar _vScroll = new() { Orientation = Orientation.Vertical, Minimum = 0, SmallChange = 1, AllowAutoHide = false };
    readonly NumericUpDown _perLine = new() { Minimum = 1, Maximum = 64, Increment = 1, FormatString = "0", Width = 110, VerticalAlignment = VerticalAlignment.Center };
    readonly NumericUpDown _perGroup = new() { Minimum = 0, Maximum = 64, Increment = 1, FormatString = "0", Width = 110, VerticalAlignment = VerticalAlignment.Center };
    bool _scrolling;
    readonly ComboBox _blockBox = new() { MinWidth = 120, ItemsSource = new[] { "0 - 64" }, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _memLabel = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _saveRom = new() { Content = Lang.T("Memory.SaveRom"), IsVisible = false };
    readonly TextBox _memAddress = new() { Width = 80, Text = "&0000" };
    readonly TextBox _pokeAddress = new() { Width = 80, Watermark = Lang.T("Debugger.Address") };
    readonly TextBox _pokeValue = new() { Width = 60, Watermark = Lang.T("Debugger.Byte2") };
    readonly TextBlock _info = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0.85 };
    readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    ushort _start;
    int _block;                                      // 0: seen by the Z80, n: RAM from n * 64 KB, < 0: a ROM
    int _blocks = 1;
    List<int> _blockCodes = [0];                     // block of each line of _blockBox
    List<(int Block, string Name)> _roms = [];
    bool _fillingBlocks, _refreshing;
    DebugSymbols _symbols;

    public MemoryWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = Lang.T("Memory.Title");
        Icon = main.Icon;
        Width = 640;
        Height = 560;
        MinWidth = 360;
        MinHeight = 240;

        _memAddress.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
                await GoTo();
        };
        ToolTip.SetTip(_memAddress, Lang.T("Debugger.AddressOrName"));
        Button go = new() { Content = Lang.T("Debugger.Go") };
        go.Click += async (_, _) => await GoTo();
        Button poke = new() { Content = Lang.T("ActionReplay.Write") };
        poke.Click += async (_, _) => await Poke();
        _saveRom.Click += async (_, _) => await SaveRom();
        Button disassemble = new() { Content = Lang.T("Cartridge.Disassemble") };
        disassemble.Click += async (_, _) => await OpenInDebugger();
        ToolTip.SetTip(disassemble, Lang.T("Memory.DisassembleTip"));
        ToolTip.SetTip(_saveRom, Lang.T("Memory.SaveRomTip"));
        Button importBin = new() { Content = Lang.T("Memory.BinaryImport") };
        importBin.Click += async (_, _) => await ImportBinary();
        ToolTip.SetTip(importBin, Lang.T("Memory.BinaryImportTip"));
        Button exportBin = new() { Content = Lang.T("Memory.BinaryExport") };
        exportBin.Click += async (_, _) => await ExportBinary();
        ToolTip.SetTip(exportBin, Lang.T("Memory.BinaryExportTip"));
        _memory.StartChanged += async start =>
        {
            _start = start;
            _memAddress.Text = $"&{start:X4}";
            await RefreshAsync();
        };
        // a byte typed in the dump: written in the order of typing (Post keeps the order); a ROM: asked once first
        _memory.WriteByte += async (address, value) =>
        {
            int block = _block;
            if (CpcMachine.IsRomBlock(block) && !_main.RomWritesAllowed(block) && !await _main.ConfirmRomWrite(block, RomName(block)))
            {
                _memory.StopEditing();
                _status.Text = Lang.T("Memory.RomNotChanged");
                return;
            }
            _runner.Post(m => m.PokeBlock(block, address, value));
        };
        _memory.AddressPointed += a => ShowInfo(a ?? _memory.Highlight);
        InitClipboard();
        _memory.LinesChanged += async () => await RefreshAsync();

        // bytes per line, per group (kept in the settings)
        _memory.BytesPerLine = main.Settings.MemoryBytesPerLine;
        _memory.GroupSize = main.Settings.MemoryGroupSize;
        _perLine.Value = _memory.BytesPerLine;
        _perGroup.Value = _memory.GroupSize;
        ToolTip.SetTip(_perGroup, Lang.T("Memory.GroupTip"));
        _perLine.ValueChanged += async (_, _) =>
        {
            int n = (int)(_perLine.Value ?? 16);
            if (n == _memory.BytesPerLine)
                return;
            ushort first = _start;
            _memory.StopEditing();
            _memory.BytesPerLine = n;
            main.Settings.MemoryBytesPerLine = _memory.BytesPerLine;
            _start = Align(first);
            await RefreshAsync();
        };
        _perGroup.ValueChanged += (_, _) =>
        {
            _memory.GroupSize = (int)(_perGroup.Value ?? 8);
            main.Settings.MemoryGroupSize = _memory.GroupSize;
        };

        // vertical scroll bar: the lines of the 64 KB (value: first line shown)
        _vScroll.Scroll += async (_, _) =>
        {
            if (_scrolling)
                return;
            _start = (ushort)Math.Min(0xFFFF, (int)Math.Round(_vScroll.Value) * _memory.BytesPerLine);
            _memAddress.Text = $"&{_start:X4}";
            await RefreshAsync();
        };

        ToolTip.SetTip(_blockBox, Lang.T("Memory.BlockTip") + "\n" + Lang.T("Debugger.RomsInList"));
        _blockBox.SelectionChanged += async (_, _) =>
        {
            if (_fillingBlocks)
                return;
            int line = _blockBox.SelectedIndex;
            int b = line >= 0 && line < _blockCodes.Count ? _blockCodes[line] : 0;
            if (b == _block)
                return;
            SetBlock(b);
            _status.Text = b == 0 ? Lang.T("Debugger.MemorySeenZ802")
                : b < 0 ? RomName(b) + (CpcMachine.RomBlockStart(b) == 0 ? " : &0000-&3FFF" : " : &C000-&FFFF")
                : Lang.F("Debugger.RAMFromKB", b * 64, b * 64 + 64);
            if (b < 0)
            {
                _start = CpcMachine.RomBlockStart(b);
                _memAddress.Text = $"&{_start:X4}";
            }
            await RefreshAsync();
        };

        StackPanel top = new()
        {
            Spacing = 4,
            Margin = new Thickness(0, 0, 0, 4),
            Children =
            {
                new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        Spaced(new TextBlock { Text = Lang.T("Debugger.Memory"), VerticalAlignment = VerticalAlignment.Center }), Spaced(_blockBox), Spaced(_memLabel),
                    },
                },
                new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        Spaced(new TextBlock { Text = Lang.T("Memory.BytesPerLine"), VerticalAlignment = VerticalAlignment.Center }), Spaced(_perLine),
                        Spaced(new TextBlock { Text = Lang.T("Memory.Group"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }), Spaced(_perGroup),
                    },
                },
                new WrapPanel { Orientation = Orientation.Horizontal, Children = { Spaced(_memAddress), Spaced(go), Spaced(_pokeAddress), Spaced(_pokeValue), Spaced(poke), Spaced(disassemble), Spaced(_saveRom) } },
                new WrapPanel { Orientation = Orientation.Horizontal, Children = { Spaced(importBin), Spaced(exportBin) } },
                // the search (MemoryWindow.Search.cs)
                BuildSearchRow(),
                new TextBlock
                {
                    Text = Lang.T("Debugger.DoubleClickByteHexadecimalInputText"),
                    FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap,
                },
            },
        };
        StackPanel bottom = new() { Spacing = 2, Margin = new Thickness(0, 4, 0, 0), Children = { _info, _status } };
        _info.MaxWidth = double.PositiveInfinity;
        _status.MaxWidth = double.PositiveInfinity;
        // the bytes: horizontal scroll bar when the lines are wider than the window, vertical one over the 64 KB
        ScrollViewer hScroll = new()
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            AllowAutoHide = false,
            Content = new Border { Background = Brushes.Transparent, Child = _memory },
        };
        DockPanel bytes = new() { Children = { Dock(_vScroll, Avalonia.Controls.Dock.Right), hScroll } };
        Content = new DockPanel
        {
            Margin = new Thickness(10),
            Children = { Dock(top, Avalonia.Controls.Dock.Top), Dock(bottom, Avalonia.Controls.Dock.Bottom), bytes },
        };
        SetBlock(0);
        ShowInfo(null);

        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        Opened += async (_, _) => await RefreshAsync();
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>
    /// Shows the memory at an address: a register of the debugger (right click), "Voir en mémoire" of another
    /// window. <paramref name="block"/>: a block of 64 KB of the RAM or a ROM (0: the memory seen by the Z80).
    /// </summary>
    public async Task ShowMemory(ushort address, string from, int block = 0)
    {
        if (block != _block)
            SetBlock(_blockCodes.Contains(block) || block == 0 ? block : 0);
        _memory.StopEditing();
        _start = Align(address);
        _memAddress.Text = $"&{address:X4}";
        _memory.Highlight = address;
        _status.Text = Lang.F("Debugger.MemoryAddress", from, address);
        await RefreshAsync();
        ShowInfo(address);
    }

    async Task GoTo()
    {
        if (!TryAddress(_memAddress.Text, out ushort a))
        {
            _status.Text = Lang.T("Debugger.InvalidAddress");
            return;
        }
        _start = Align(a);
        _memory.Highlight = a;
        _status.Text = "";
        await RefreshAsync();
        ShowInfo(a);
    }

    async Task Poke()
    {
        if (!TryAddress(_pokeAddress.Text, out ushort a) || !DebuggerWindow.TryParseAddress(_pokeValue.Text, out ushort v) || v > 0xFF)
        {
            _status.Text = Lang.T("Debugger.InvalidAddressByte");
            return;
        }
        int block = _block;
        if (CpcMachine.IsRomBlock(block) && CpcMachine.BlockShowsRomAt(block, a) && !await _main.ConfirmRomWrite(block, RomName(block)))
        {
            _status.Text = Lang.T("Memory.RomNotChanged");
            return;
        }
        await _runner.InvokeAsync(m =>
        {
            m.PokeBlock(block, a, (byte)v);
            return 0;
        });
        _status.Text = $"&{a:X4} = &{v:X2}";
        await RefreshAsync();
    }

    /// <summary>
    /// Désassembler: the Z80 debugger on the memory shown here (the memory seen by the Z80, a block of the RAM, a ROM),
    /// from the byte framed or the first line shown (paused for the other blocks than the memory seen by the Z80).
    /// </summary>
    async Task OpenInDebugger()
    {
        int block = _block;
        ushort address = _memory.Highlight is ushort h && (ushort)(h - _start) < _memory.ByteCount ? h : _start;
        DebuggerWindow dbg = _main.OpenDebugger();
        _status.Text = await dbg.ShowBlock(block, address)
            ? Lang.F("Memory.DisassembleShown", address, _memLabel.Text)
            : Lang.T("Memory.DisassembleNotShown");
    }

    /// <summary>Enregistrer la ROM...: the ROM shown (with its changes) into a file chosen (never over its own file).</summary>
    async Task SaveRom()
    {
        int block = _block;
        if (block >= 0)
            return;
        ushort start = CpcMachine.RomBlockStart(block);
        byte[] data = await _runner.InvokeAsync(m =>
        {
            byte[] b = new byte[0x4000];
            for (int i = 0; i < b.Length; i++)
                b[i] = m.PeekBlock(block, (ushort)(start + i));
            return b;
        });
        await _main.SaveRomAs(RomName(block), data);
    }

    /// <summary>An address typed: hexadecimal, a label of the debugger, an entry of the firmware, SCREEN.</summary>
    bool TryAddress(string text, out ushort value)
    {
        if (DebuggerWindow.TryParseAddress(text, out value))
            return true;
        string name = text?.Trim();
        if (string.IsNullOrEmpty(name))
            return false;
        if (DebugAnnotations.Session.FindLabel(name) is ushort label)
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

    async Task RefreshAsync()
    {
        if (_refreshing || !IsVisible)
            return;
        _refreshing = true;
        try
        {
            int block = _block;
            ushort start = _start;
            int count = _memory.ByteCount;
            Dictionary<ushort, string> labels = DebugAnnotations.Session.Labels(Math.Max(0, block));
            Dictionary<ushort, string> comments = DebugAnnotations.Session.FirstCommentLines(Math.Max(0, block));
            bool french = Lang.Code == "fr";
            (byte[] bytes, bool[] modified, int blocks, List<(int, string)> roms, DebugSymbols symbols) = await _runner.InvokeAsync(m =>
            {
                byte[] b = new byte[count];
                for (int i = 0; i < b.Length; i++)
                    b[i] = m.PeekBlock(block, (ushort)(start + i));
                return (b, m.ModifiedMask(block, start, count), m.RamBlocks, m.DebugRoms(), DebugSymbols.Of(m, labels, comments, french));
            });
            _symbols = symbols;
            UpdateBlocks(blocks, roms);
            if (block == _block && start == _start && count == _memory.ByteCount)
                _memory.SetContent(start, bytes, modified);
            UpdateScrollBar();
        }
        catch (Exception)
        {
            // the machine changes (restart): next time
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>The start of the line of an address: lines of N bytes from &amp;0000.</summary>
    ushort Align(ushort address) => (ushort)(address - address % _memory.BytesPerLine);

    /// <summary>The vertical scroll bar follows the first line shown (and the number of lines).</summary>
    void UpdateScrollBar()
    {
        int perLine = _memory.BytesPerLine;
        int totalLines = (0x10000 + perLine - 1) / perLine;
        _scrolling = true;
        _vScroll.ViewportSize = _memory.Lines;
        _vScroll.LargeChange = Math.Max(1, _memory.Lines - 1);
        _vScroll.Maximum = Math.Max(0, totalLines - _memory.Lines);
        _vScroll.Value = Math.Min(_vScroll.Maximum, _start / perLine);
        _scrolling = false;
    }

    static Control Spaced(Control c)
    {
        c.Margin = new Thickness(c.Margin.Left, 2, 6, 2);
        return c;
    }

    static Control Dock(Control c, Avalonia.Controls.Dock dock)
    {
        DockPanel.SetDock(c, dock);
        return c;
    }

    /// <summary>What the address holds: label of the user, entry of the firmware, variable of the system, screen.</summary>
    void ShowInfo(ushort? address)
    {
        if (address is not ushort a)
        {
            _info.Text = Lang.T("Debugger.MemoryInfoHint");
            return;
        }
        string name = DebugAnnotations.Session.Get(Math.Max(0, _block), a)?.Label ?? _symbols?.NameAt(a);
        string what = _symbols?.Describe(a);
        _info.Text = $"&{a:X4}" + (name == null && what == null ? "" : " : " + string.Join(" - ", new[] { name, what }.Where(s => s != null)));
    }

    void SetBlock(int block)
    {
        if (block != _block)
            _memory.ClearSelection();
        _block = block;
        _saveRom.IsVisible = block < 0;
        _fillingBlocks = true;
        _blockBox.SelectedIndex = Math.Max(0, _blockCodes.IndexOf(block));
        _fillingBlocks = false;
        _memLabel.Text = block == 0 ? Lang.T("Debugger.MemorySeenZ80")
            : block < 0 ? Lang.F("Debugger.MemoryRom", RomName(block))
            : Lang.F("Debugger.MemoryRAMKB", block * 64, block * 64 + 64);
    }

    string RomName(int block)
    {
        foreach ((int b, string name) in _roms)
            if (b == block)
                return name;
        return block == CpcMachine.LowerRomBlock ? Lang.T("Hardware.LowerROM") : $"ROM {CpcMachine.UpperRomOfBlock(block)}";
    }

    /// <summary>The list follows the RAM of the machine (464: 1 block, 6128: 2, extensions: more), then its ROMs.</summary>
    void UpdateBlocks(int blocks, List<(int Block, string Name)> roms)
    {
        if (blocks == _blocks && roms.SequenceEqual(_roms) && _blockBox.ItemCount == _blockCodes.Count)
            return;
        _blocks = blocks;
        _roms = roms;
        _blockCodes = [.. Enumerable.Range(0, blocks), .. roms.Select(r => r.Block)];
        _fillingBlocks = true;
        _blockBox.ItemsSource = Enumerable.Range(0, blocks).Select(i => $"{i * 64} - {i * 64 + 64}").Concat(roms.Select(r => r.Name)).ToArray();
        _fillingBlocks = false;
        SetBlock(_blockCodes.Contains(_block) ? _block : 0);
    }

    // ------------------------------------------------------------------ tests
    public bool ModifiedShownForTest(int index) => _memory.IsModifiedShown(index);
    public Task OpenInDebuggerForTest() => OpenInDebugger();

    public string InfoForTest(ushort address)
    {
        ShowInfo(address);
        return _info.Text;
    }

    public (int Block, ushort Start, ushort? Highlight, string Label, int Lines, int PerLine) StateForTest => (_block, _start, _memory.Highlight, _memLabel.Text, _memory.Lines, _memory.BytesPerLine);

    public async Task LayoutForTest(int perLine, int group)
    {
        _perLine.Value = perLine;
        _perGroup.Value = group;
        await RefreshAsync();
    }

    public async Task SetBlockForTest(int block)
    {
        _blockBox.SelectedIndex = Math.Max(0, _blockCodes.IndexOf(block));
        await RefreshAsync();
    }
}
