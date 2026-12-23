// Outils > Mémoire: the memory of the CPC (16 lines of 16 bytes and their text), taken out of the Z80 debugger. The
// list "Mémoire :" chooses what is shown: the memory seen by the Z80, a block of 64 KB of the RAM (6128,
// extensions), the lower ROM or an upper ROM present (read only). Aller: to an address (or a name: label of the
// debugger, entry of the firmware, SCREEN); Écrire: a byte at an address; a double-click on a byte writes in
// hexadecimal, in the text in characters. Under the bytes: what the address pointed by the mouse holds. A right
// click on a register of the debugger shows the memory at its address here (ShowMemory), as "Voir en mémoire" of
// the other windows. Read 3 times a second.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class MemoryWindow : Window
{
    static readonly FontFamily Mono = new("Consolas,Menlo,DejaVu Sans Mono,monospace");

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly MemoryView _memory = new(Mono, 13);
    readonly ComboBox _blockBox = new() { MinWidth = 120, ItemsSource = new[] { "0 - 64" }, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _memLabel = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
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
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;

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
        _memory.StartChanged += async start =>
        {
            _start = start;
            _memAddress.Text = $"&{start:X4}";
            await RefreshAsync();
        };
        // a byte typed in the dump: written in the order of typing (Post keeps the order)
        _memory.WriteByte += (address, value) =>
        {
            int block = _block;
            _runner.Post(m => m.PokeBlock(block, address, value));
        };
        _memory.AddressPointed += a => ShowInfo(a ?? _memory.Highlight);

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
                : b < 0 ? RomName(b) + (b == CpcMachine.LowerRomBlock ? " : &0000-&3FFF" : " : &C000-&FFFF")
                : Lang.F("Debugger.RAMFromKB", b * 64, b * 64 + 64);
            if (b < 0)
            {
                _start = b == CpcMachine.LowerRomBlock ? (ushort)0x0000 : (ushort)0xC000;
                _memAddress.Text = $"&{_start:X4}";
            }
            await RefreshAsync();
        };

        StackPanel panel = new()
        {
            Spacing = 4,
            Margin = new Thickness(10),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children = { new TextBlock { Text = Lang.T("Debugger.Memory"), VerticalAlignment = VerticalAlignment.Center }, _blockBox, _memLabel },
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _memAddress, go, _pokeAddress, _pokeValue, poke } },
                new TextBlock
                {
                    Text = Lang.T("Debugger.DoubleClickByteHexadecimalInputText"),
                    FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left,
                },
                new Border { Background = Brushes.Transparent, Child = _memory },
                _info,
                _status,
            },
        };
        Content = panel;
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
        _start = (ushort)(address & 0xFFF0);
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
        _start = (ushort)(a & 0xFFF0);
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
        await _runner.InvokeAsync(m =>
        {
            m.PokeBlock(block, a, (byte)v);
            return 0;
        });
        _status.Text = $"&{a:X4} = &{v:X2}";
        await RefreshAsync();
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
            Dictionary<ushort, string> labels = DebugAnnotations.Session.Labels(Math.Max(0, block));
            Dictionary<ushort, string> comments = DebugAnnotations.Session.FirstCommentLines(Math.Max(0, block));
            bool french = Lang.Code == "fr";
            (byte[] bytes, int blocks, List<(int, string)> roms, DebugSymbols symbols) = await _runner.InvokeAsync(m =>
            {
                byte[] b = new byte[MemoryView.Lines * 16];
                for (int i = 0; i < b.Length; i++)
                    b[i] = m.PeekBlock(block, (ushort)(start + i));
                return (b, m.RamBlocks, m.DebugRoms(), DebugSymbols.Of(m, labels, comments, french));
            });
            _symbols = symbols;
            UpdateBlocks(blocks, roms);
            if (block == _block && start == _start)
                _memory.SetContent(start, bytes);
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
        _block = block;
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
    public string InfoForTest(ushort address)
    {
        ShowInfo(address);
        return _info.Text;
    }

    public (int Block, ushort Start, ushort? Highlight, string Label) StateForTest => (_block, _start, _memory.Highlight, _memLabel.Text);

    public async Task SetBlockForTest(int block)
    {
        _blockBox.SelectedIndex = Math.Max(0, _blockCodes.IndexOf(block));
        await RefreshAsync();
    }
}
