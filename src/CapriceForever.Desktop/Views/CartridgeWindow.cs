// Cartouche > Explorer: the cartridge of the CPC+ as its file holds it, bank after bank (16 KB each), shown as the
// window Mémoire shows the memory (lines of bytes and their text). "Banque" chooses the bank: its block or group (XPR,
// extended CPR, CRO), its page there, and "vue en page N" when the Plus sees it now. "Adresses" gives the addresses
// of the lines: those where the bank is seen (Auto: &0000 for the page 0, the lower ROM at the start; &C000 for the
// others, as an upper ROM) or one chosen. A double-click on a byte writes in hexadecimal, in the text in characters:
// the bank changes at once in the CPC when the Plus sees it; the cartridge is then modified (a "*" after its name in
// the status bar, the bytes that differ from its file in the "modified" colour of the theme; all put back to their
// values: no longer modified) and its file is written by Enregistrer, or when it is ejected or replaced (asked then). Rechercher
// goes through all the banks (text or hexadecimal, as in the window Mémoire). Exporter / Importer write a bank into a
// file of the PC or read one into it. Désassembler opens the Z80 debugger on the page where the Plus sees the bank
// (paused), Graphismes the graphics explorer on the source Cartouche, both from the byte framed or the first line
// shown. Read 3 times a second.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CapriceForever.Core.Debug;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class CartridgeWindow : Window
{
    const int BankSize = 16384;
    static readonly FontFamily Mono = new("Consolas,Menlo,DejaVu Sans Mono,monospace");
    static readonly int?[] Bases = [null, 0x0000, 0x4000, 0x8000, 0xC000];

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly MemoryView _memory = new(Mono, 13) { AutoLines = true };
    readonly ScrollBar _vScroll = new() { Orientation = Orientation.Vertical, Minimum = 0, SmallChange = 1, AllowAutoHide = false };
    readonly ComboBox _bankBox = new() { MinWidth = 320, VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox _baseBox = new()
    {
        ItemsSource = new[] { Lang.T("Cartridge.AddressesAuto"), "&0000", "&4000", "&8000", "&C000" },
        SelectedIndex = 0,
        MinWidth = 110,
        VerticalAlignment = VerticalAlignment.Center,
    };
    readonly NumericUpDown _perLine = new() { Minimum = 1, Maximum = 64, Increment = 1, FormatString = "0", Width = 110, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox _goAddress = new() { Width = 80, Text = "&0000" };
    readonly TextBox _searchBox = new() { Width = 220, Watermark = Lang.T("Memory.SearchWatermark") };
    readonly RadioButton _searchText = new() { Content = Lang.T("Disk.Text"), GroupName = "CartridgeSearch", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly RadioButton _searchHex = new() { Content = Lang.T("Disk.Hex"), GroupName = "CartridgeSearch", VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _searchCase = new() { Content = Lang.T("Disk.MatchCase"), VerticalAlignment = VerticalAlignment.Center };
    readonly CheckBox _searchBit7 = new() { Content = Lang.T("Memory.SearchBit7"), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _summary = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _info = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
    readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    CartridgeSummary _cart;
    int _bank;
    int _offset;                                     // first byte shown (offset in the bank)
    bool _filling, _refreshing, _scrolling, _searching;
    (int Bank, int Offset, int Length)? _found;

    public CartridgeWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = Lang.T("Cartridge.ExplorerTitle");
        Icon = main.Icon;
        Width = 700;
        Height = 600;
        MinWidth = 380;
        MinHeight = 260;

        _memory.BytesPerLine = main.Settings.MemoryBytesPerLine;
        _memory.GroupSize = main.Settings.MemoryGroupSize;
        _perLine.Value = _memory.BytesPerLine;
        _perLine.ValueChanged += async (_, _) =>
        {
            int n = (int)(_perLine.Value ?? 16);
            if (n == _memory.BytesPerLine)
                return;
            _memory.StopEditing();
            _memory.BytesPerLine = n;
            _offset -= _offset % n;
            await RefreshAsync();
        };
        _memory.StartChanged += async start =>
        {
            _offset = ClampOffset((ushort)(start - Base) & 0xFFFF);
            await RefreshAsync();
        };
        // a byte typed: into the bank (and into the CPC when the Plus sees it), in the order of typing
        _memory.WriteByte += (address, value) =>
        {
            int offset = (ushort)(address - Base);
            if (offset >= BankSize)
                return;
            int bank = _bank;
            _runner.Post(m => m.PokeCartridge(bank, offset, value));
        };
        _memory.AddressPointed += a => ShowInfo(a);
        _memory.LinesChanged += async () => await RefreshAsync();
        _vScroll.Scroll += async (_, _) =>
        {
            if (_scrolling)
                return;
            _offset = ClampOffset((int)Math.Round(_vScroll.Value) * _memory.BytesPerLine);
            await RefreshAsync();
        };

        ToolTip.SetTip(_bankBox, Lang.T("Cartridge.BankTip"));
        _bankBox.SelectionChanged += async (_, _) =>
        {
            if (_filling || _bankBox.SelectedIndex < 0 || _bankBox.SelectedIndex == _bank)
                return;
            await ShowBank(_bankBox.SelectedIndex, 0);
        };
        ToolTip.SetTip(_baseBox, Lang.T("Cartridge.AddressesTip"));
        _baseBox.SelectionChanged += async (_, _) =>
        {
            _memory.StopEditing();
            _memory.Highlight = null;
            ForgetFound();
            await RefreshAsync();
        };
        _goAddress.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
                await GoTo();
        };
        ToolTip.SetTip(_goAddress, Lang.T("Cartridge.GoTip"));
        Button go = new() { Content = Lang.T("Debugger.Go") };
        go.Click += async (_, _) => await GoTo();

        Button previous = new() { Content = Lang.T("Disk.Previous") };
        Button next = new() { Content = Lang.T("Disk.Next") };
        previous.Click += async (_, _) => await Search(backward: true);
        next.Click += async (_, _) => await Search(backward: false);
        _searchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await Search(backward: (e.KeyModifiers & KeyModifiers.Shift) != 0);
            }
        };
        ToolTip.SetTip(_searchBox, Lang.T("Cartridge.SearchTip"));
        _searchBox.TextChanged += (_, _) => ForgetFound();

        Button save = new() { Content = Lang.T("Main.Save") };
        save.Click += async (_, _) => await _main.SaveCartridge(saveAs: false);
        ToolTip.SetTip(save, Lang.T("Cartridge.SaveTip"));
        Button saveAs = new() { Content = Lang.T("Cartridge.SaveAs") };
        saveAs.Click += async (_, _) => await _main.SaveCartridge(saveAs: true);
        Button export = new() { Content = Lang.T("Cartridge.ExportBank") };
        export.Click += async (_, _) => await ExportBank();
        ToolTip.SetTip(export, Lang.T("Cartridge.ExportBankTip"));
        Button disassemble = new() { Content = Lang.T("Cartridge.Disassemble") };
        disassemble.Click += async (_, _) => await OpenInDebugger();
        ToolTip.SetTip(disassemble, Lang.T("Cartridge.DisassembleTip"));
        Button graphics = new() { Content = Lang.T("Cartridge.Graphics") };
        graphics.Click += async (_, _) => await OpenInGraphicsExplorer();
        ToolTip.SetTip(graphics, Lang.T("Cartridge.GraphicsTip"));
        Button import = new() { Content = Lang.T("Cartridge.ImportBank") };
        import.Click += async (_, _) => await ImportBank();
        ToolTip.SetTip(import, Lang.T("Cartridge.ImportBankTip"));

        StackPanel top = new()
        {
            Spacing = 4,
            Margin = new Thickness(0, 0, 0, 4),
            Children =
            {
                _summary,
                new WrapPanel
                {
                    Children =
                    {
                        Spaced(Label("Cartridge.Bank")), Spaced(_bankBox),
                        Spaced(Label("Cartridge.Addresses")), Spaced(_baseBox),
                        Spaced(Label("Memory.BytesPerLine")), Spaced(_perLine),
                    },
                },
                new WrapPanel { Children = { Spaced(_goAddress), Spaced(go), Spaced(save), Spaced(saveAs), Spaced(export), Spaced(import) } },
                new WrapPanel { Children = { Spaced(disassemble), Spaced(graphics) } },
                new WrapPanel
                {
                    Children =
                    {
                        Spaced(Label("Disk.Search")), Spaced(_searchBox), Spaced(_searchText), Spaced(_searchHex),
                        Spaced(_searchCase), Spaced(_searchBit7), Spaced(previous), Spaced(next),
                    },
                },
                new TextBlock { Text = Lang.T("Cartridge.EditHint"), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap },
            },
        };
        StackPanel bottom = new() { Spacing = 2, Margin = new Thickness(0, 4, 0, 0), Children = { _info, _status } };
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
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        Opened += async (_, _) => await RefreshAsync();
        Closed += (_, _) => _timer.Stop();
    }

    static TextBlock Label(string key) => new() { Text = Lang.T(key), VerticalAlignment = VerticalAlignment.Center };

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

    /// <summary>The address of the first byte of the bank in the lines: chosen, or where the Plus sees the bank (Auto).</summary>
    ushort Base
    {
        get
        {
            int i = Math.Max(0, _baseBox.SelectedIndex);
            if (Bases[i] is int b)
                return (ushort)b;
            int page = _cart != null && _bank < _cart.Banks ? _cart.BankWindowPage[_bank] : -1;
            int place = _cart != null && _bank < _cart.Banks ? _cart.BankPage[_bank] : _bank;
            return (page >= 0 ? page : place) == 0 ? (ushort)0x0000 : (ushort)0xC000;
        }
    }

    int ClampOffset(int offset)
    {
        int perLine = _memory.BytesPerLine;
        int lastLine = Math.Max(0, (BankSize + perLine - 1) / perLine - _memory.Lines);
        offset = Math.Clamp(offset, 0, lastLine * perLine);
        return offset - offset % perLine;
    }

    async Task ShowBank(int bank, int offset)
    {
        _memory.StopEditing();
        _bank = bank;
        _offset = ClampOffset(offset);
        _memory.Highlight = null;
        if (_found is { } f && f.Bank != bank)
            _memory.Found = null;
        _filling = true;
        _bankBox.SelectedIndex = bank;
        _filling = false;
        await RefreshAsync();
    }

    async Task RefreshAsync()
    {
        if (_refreshing || !IsVisible)
            return;
        _refreshing = true;
        try
        {
            int bank = _bank;
            int first = _offset, count = _memory.ByteCount;
            (CartridgeSummary cart, byte[] data, bool[] modified) = await _runner.InvokeAsync(m =>
                (m.DescribeCartridge(), m.ReadCartridgeBank(bank), m.CartridgeModifiedMask(bank, first, count)));
            UpdateCart(cart);
            if (cart == null || data == null)
            {
                _memory.SetContent(0, new byte[_memory.ByteCount]);
                return;
            }
            if (bank != _bank)
                return;
            _offset = ClampOffset(_offset);
            byte[] shown = new byte[_memory.ByteCount];
            for (int i = 0; i < shown.Length && _offset + i < BankSize; i++)
                shown[i] = data[_offset + i];
            _memory.SetContent((ushort)(Base + _offset), shown, first == _offset ? modified : null);
            if (_found is { } f && f.Bank == _bank)
                _memory.Found = ((ushort)(Base + f.Offset), f.Length);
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

    void UpdateScrollBar()
    {
        int perLine = _memory.BytesPerLine;
        int totalLines = (BankSize + perLine - 1) / perLine;
        _scrolling = true;
        _vScroll.ViewportSize = _memory.Lines;
        _vScroll.LargeChange = Math.Max(1, _memory.Lines - 1);
        _vScroll.Maximum = Math.Max(0, totalLines - _memory.Lines);
        _vScroll.Value = Math.Min(_vScroll.Maximum, _offset / perLine);
        _scrolling = false;
    }

    /// <summary>The cartridge read: the title, the summary, the list of the banks when it changed.</summary>
    void UpdateCart(CartridgeSummary cart)
    {
        bool sameList = cart != null && cart.SameList(_cart);
        _cart = cart;
        string name = CartridgeName(cart?.Path);
        Title = cart == null ? Lang.T("Cartridge.ExplorerTitle") : $"{Lang.T("Cartridge.ExplorerTitle")} - {name}{(cart.Modified ? " *" : "")}";
        if (cart == null)
        {
            _summary.Text = Lang.T("Cartridge.NoCartridge");
            _bankBox.ItemsSource = Array.Empty<string>();
            return;
        }
        string kind = cart.Format switch
        {
            "XPR" => Lang.F("Cartridge.SummaryXpr", cart.Count, cart.BlockBanks, cart.Current),
            "CRO" => Lang.F("Cartridge.SummaryCro", cart.Count, cart.Current < cart.Names.Count ? cart.Names[cart.Current] : "?"),
            "CPR" when cart.Count > 1 => Lang.F("Cartridge.SummaryExtended", cart.Count, cart.Current),
            _ => cart.Format,
        };
        _summary.Text = Lang.F("Cartridge.Summary", name, kind, cart.Banks, cart.Banks * 16)
            + (cart.Modified ? " - " + Lang.T("Cartridge.ModifiedNotSaved") : "");
        if (sameList && _bankBox.ItemCount == cart.Banks)
            return;
        _filling = true;
        _bankBox.ItemsSource = Enumerable.Range(0, cart.Banks).Select(b => BankLabel(cart, b)).ToArray();
        if (_bank >= cart.Banks)
            _bank = 0;
        _bankBox.SelectedIndex = _bank;
        _filling = false;
    }

    static string CartridgeName(string path) => path == null ? "?" : Cartridge.BuiltInLabel(path) ?? Path.GetFileName(MediaArchive.DisplayName(path));

    /// <summary>"03 - bloc 1, page 02 - vue en page 2 - DISC"</summary>
    static string BankLabel(CartridgeSummary c, int b)
    {
        List<string> parts = [$"{b:D2}"];
        if (c.BankBlock[b] >= 0)
            parts.Add(Lang.F(c.Format == "CRO" ? "Cartridge.BankInGroup" : "Cartridge.BankInBlock",
                c.Format == "CRO" && c.BankBlock[b] < c.Names.Count ? c.Names[c.BankBlock[b]] : c.BankBlock[b].ToString(), c.BankPage[b]));
        if (c.BankWindowPage[b] >= 0)
            parts.Add(Lang.F("Cartridge.SeenInPage", c.BankWindowPage[b]));
        else if (c.BankWindowPage[b] == -2)
            parts.Add(Lang.T("Cartridge.SeenMasked"));
        if (c.BankRomName[b] != null)
            parts.Add(c.BankRomName[b]);
        return string.Join(" - ", parts);
    }

    /// <summary>Under the bytes: the bank, the offset, the address, where the Plus sees it.</summary>
    void ShowInfo(ushort? address)
    {
        if (_cart == null || _bank >= _cart.Banks)
        {
            _info.Text = "";
            return;
        }
        string text = BankLabel(_cart, _bank);
        if (address is ushort a)
        {
            int offset = (ushort)(a - Base);
            if (offset < BankSize)
                text = Lang.F("Cartridge.ByteInfo", a, offset, _bank * BankSize + offset) + " - " + text;
        }
        if (_cart.BankSaved[_bank] < BankSize)
            text += " - " + Lang.F("Cartridge.BankPartlySaved", _cart.BankSaved[_bank]);
        _info.Text = text;
    }

    /// <summary>Aller: an address of the lines (&amp;C123), an offset in the bank, or "banque:offset" (3:&amp;0100).</summary>
    async Task GoTo()
    {
        string text = _goAddress.Text?.Trim() ?? "";
        int bank = _bank;
        int colon = text.IndexOf(':');
        if (colon > 0 && int.TryParse(text[..colon], out int b) && _cart != null && b >= 0 && b < _cart.Banks)
        {
            bank = b;
            text = text[(colon + 1)..];
        }
        if (!DebuggerWindow.TryParseAddress(text, out ushort a))
        {
            _status.Text = Lang.T("Debugger.InvalidAddress");
            return;
        }
        int offset = a >= Base && a - Base < BankSize ? a - Base : a & (BankSize - 1);
        await ShowBank(bank, offset - offset % _memory.BytesPerLine);
        _memory.Highlight = (ushort)(Base + offset);
        _status.Text = "";
        ShowInfo(_memory.Highlight);
    }

    void ForgetFound()
    {
        _found = null;
        _memory.Found = null;
        _memory.InvalidateVisual();
    }

    /// <summary>Through all the banks, from the bytes found before (or the first line shown), round the cartridge.</summary>
    async Task Search(bool backward)
    {
        if (_searching)
            return;
        Regex regex = MemorySearch.Build(_searchBox.Text, _searchHex.IsChecked == true, false, _searchCase.IsChecked == true, out string error);
        if (regex == null)
        {
            _status.Text = Lang.F("Memory.SearchInvalid", error);
            return;
        }
        _searching = true;
        try
        {
            byte[] all = await _runner.InvokeAsync(m => m.ReadCartridgeBanks());
            if (all == null)
                return;
            string text = MemorySearch.AsText(all, _searchBit7.IsChecked == true);
            int cursor = _found is { } f ? f.Bank * BankSize + f.Offset : _bank * BankSize + _offset - (backward ? 0 : 1);
            bool wrapped = false;
            (int Index, int Length)? hit = backward ? MemorySearch.Last(text, regex, cursor) : MemorySearch.First(text, regex, cursor + 1);
            if (hit == null)
            {
                hit = backward ? MemorySearch.Last(text, regex, text.Length) : MemorySearch.First(text, regex, 0);
                wrapped = hit != null;
            }
            if (hit is not (int index, int length))
            {
                _status.Text = Lang.T("Memory.SearchNotFound");
                ForgetFound();
                return;
            }
            int bank = index / BankSize, offset = index % BankSize;
            _found = (bank, offset, length);
            int shown = _memory.ByteCount;
            int first = bank == _bank && offset >= _offset && offset + length <= _offset + shown ? _offset : Math.Max(0, offset - _memory.BytesPerLine);
            await ShowBank(bank, first);
            _memory.Found = ((ushort)(Base + offset), length);
            _memory.Highlight = (ushort)(Base + offset);
            _status.Text = Lang.F("Cartridge.SearchFound", bank, offset, length, (ushort)(Base + offset))
                + (wrapped ? Lang.T(backward ? "Disk.SearchStartedAgainFromEnd" : "Disk.SearchStartedAgainFromStart") : "");
            ShowInfo(_memory.Highlight);
        }
        finally
        {
            _searching = false;
        }
    }

    /// <summary>Shows a bank from a byte of it, framed (Outils > Modifications).</summary>
    public async Task ShowBankAt(int bank, int offset)
    {
        Activate();
        await ShowBank(bank, Math.Max(0, offset - _memory.BytesPerLine));
        _memory.Highlight = (ushort)(Base + offset);
        ShowInfo(_memory.Highlight);
    }

    /// <summary>The byte to start from: the one framed (Aller, search), otherwise the first line shown.</summary>
    int StartOffset => _memory.Highlight is ushort h && (ushort)(h - Base) < BankSize ? (ushort)(h - Base) : _offset;

    /// <summary>Désassembler: the Z80 debugger on the page where the Plus sees the bank (the machine paused).</summary>
    async Task OpenInDebugger()
    {
        int page = _cart != null && _bank < _cart.Banks ? _cart.BankWindowPage[_bank] : -1;
        if (page < 0)
        {
            _status.Text = Lang.T("Cartridge.DisassembleNotSeen");
            return;
        }
        int offset = StartOffset;
        ushort address = (ushort)((page == 0 ? 0x0000 : 0xC000) + offset);
        DebuggerWindow dbg = _main.OpenDebugger();
        if (!await dbg.ShowCartridgePage(page, address))
        {
            _status.Text = Lang.T("Cartridge.DisassembleNotSeen");
            return;
        }
        _status.Text = Lang.F("Cartridge.DisassembleShown", _bank, page, address);
    }

    /// <summary>Graphismes: the graphics explorer on the source Cartouche, from the byte of this bank.</summary>
    async Task OpenInGraphicsExplorer()
    {
        if (_cart == null)
            return;
        int offset = _bank * BankSize + StartOffset;
        GraphicsExplorerWindow gx = _main.OpenGraphicsExplorer();
        await gx.ShowCartridge(offset);
        _status.Text = Lang.F("Cartridge.GraphicsShown", _bank, offset);
    }

    async Task ExportBank()
    {
        int bank = _bank;
        byte[] data = await _runner.InvokeAsync(m => m.ReadCartridgeBank(bank));
        if (data == null)
            return;
        IStorageFile file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("Cartridge.ExportBank"),
            SuggestedFileName = $"{Path.GetFileNameWithoutExtension(CartridgeName(_cart?.Path))}_bank{bank:D2}.bin",
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        try
        {
            await File.WriteAllBytesAsync(path, data);
            _status.Text = Lang.F("Cartridge.BankExported", bank, path);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
    }

    async Task ImportBank()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("Cartridge.ImportBank"),
            AllowMultiple = false,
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
        // a file with an AMSDOS header (a ROM saved by the CPC): its data
        if (AmsdosHeader.Read(data) is AmsdosHeader header)
            data = data[128..(128 + Math.Min(header.Length, data.Length - 128))];
        int bank = _bank;
        await _runner.InvokeAsync(m =>
        {
            m.WriteCartridgeBank(bank, data);
            return 0;
        });
        _status.Text = Lang.F("Cartridge.BankImported", Path.GetFileName(path), Math.Min(data.Length, BankSize), bank)
            + (data.Length > BankSize ? " " + Lang.T("Cartridge.BankImportCut") : "");
        await RefreshAsync();
    }

    // ------------------------------------------------------------------ tests
    public Task ShowBankForTest(int bank, int offset) => ShowBank(bank, offset);
    public Task OpenInDebuggerForTest() => OpenInDebugger();
    public Task OpenInGraphicsExplorerForTest() => OpenInGraphicsExplorer();
    public string StatusForTest => _status.Text;

    public void TypeForTest(int offset, byte value)
    {
        int bank = _bank;
        _runner.Post(m => m.PokeCartridge(bank, offset, value));
    }

    public async Task<string> SearchForTest(string text, bool hex)
    {
        _searchBox.Text = text;
        _searchHex.IsChecked = hex;
        _searchText.IsChecked = !hex;
        await Search(false);
        return _status.Text;
    }

    public (string Summary, string[] Banks, int Bank, ushort Base, string Info) StateForTest
    {
        get
        {
            ShowInfo(null);
            return (_summary.Text, (string[])_bankBox.ItemsSource ?? [], _bank, Base, _info.Text);
        }
    }
}
