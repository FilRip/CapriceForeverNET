// Outils > Mémoire: the choices of "Importer un binaire..." and "Exporter un binaire..." (MemoryWindow.Binary.cs): the
// memory (the list of the window Mémoire: the memory seen by the Z80, the blocks of the RAM, the ROMs, the pages of the
// cartridge), the start address (import: that of the AMSDOS header of the file when it has one), the end address
// (export), the AMSDOS header (import: also written into the memory or not; export: added to the file or not, with its
// entry address).
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed class BinaryTransferWindow : Window
{
    readonly bool _export;
    readonly int _fileLength;
    readonly AmsdosHeader _header;
    readonly List<int> _blocks;
    readonly ComboBox _memory = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBox _start = new() { Width = 90, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBox _end = new() { Width = 90, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBox _entry = new() { Width = 90 };
    readonly CheckBox _withHeader = new();
    readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
    readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x70, 0x70)) };

    /// <summary>OK: the block chosen, the addresses, the header.</summary>
    public bool Accepted { get; private set; }
    public int Block { get; private set; }
    public ushort Start { get; private set; }
    public ushort End { get; private set; }
    public ushort Entry { get; private set; }
    public bool WithHeader { get; private set; }

    /// <param name="export">Exporter (true) or Importer.</param>
    /// <param name="file">The name of the file (shown).</param>
    /// <param name="fileLength">Import: the length of the file.</param>
    /// <param name="header">Import: its AMSDOS header (null: none).</param>
    /// <param name="names">The memories of the list, and their blocks.</param>
    public BinaryTransferWindow(bool export, string file, int fileLength, AmsdosHeader header, IReadOnlyList<string> names,
        List<int> blocks, int block, ushort start, bool withHeader = false)
    {
        _export = export;
        _fileLength = fileLength;
        _header = header;
        _blocks = blocks;
        Title = Lang.T(export ? "Memory.BinaryExportTitle" : "Memory.BinaryImportTitle");
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _memory.ItemsSource = names;
        // a header: its load address proposed, in the memory seen by the Z80 when the ROM shown does not hold it
        if (!export && header != null && block < 0 && !CpcMachine.BlockShowsRomAt(block, (ushort)header.Load))
            block = 0;
        _memory.SelectedIndex = Math.Max(0, blocks.IndexOf(block));
        _start.Text = $"&{(header != null && !export ? (ushort)header.Load : start):X4}";
        _end.Text = $"&{(ushort)Math.Min(0xFFFF, start + 0xFF):X4}";
        _entry.Text = $"&{start:X4}";
        _withHeader.Content = Lang.T(export ? "Memory.BinaryAddHeader" : "Memory.BinaryImportHeader");
        _withHeader.IsChecked = withHeader;
        _memory.SelectionChanged += (_, _) => Check();
        _start.TextChanged += (_, _) => Check();
        _end.TextChanged += (_, _) => Check();
        _entry.TextChanged += (_, _) => Check();
        _withHeader.IsCheckedChanged += (_, _) => Check();

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowSpacing = 6, ColumnSpacing = 10 };
        void Row(string label, Control c)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock t = new() { Text = Lang.T(label), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(t, grid.RowDefinitions.Count - 1);
            Grid.SetRow(c, grid.RowDefinitions.Count - 1);
            Grid.SetColumn(c, 1);
            grid.Children.Add(t);
            grid.Children.Add(c);
        }
        Row("Debugger.Memory", _memory);
        Row("Memory.BinaryStart", _start);
        if (export)
            Row("Memory.BinaryEnd", _end);
        StackPanel panel = new() { Margin = new Thickness(16), Spacing = 8, MaxWidth = 560 };
        panel.Children.Add(new TextBlock { Text = file, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (!export)
        {
            panel.Children.Add(new TextBlock
            {
                Text = header == null ? Lang.F("Memory.BinaryNoHeader", fileLength)
                    : Lang.F("Memory.BinaryHeaderFound", header.Name, header.TypeName, header.Load, header.Length, header.Entry, fileLength),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        panel.Children.Add(grid);
        if (export || header != null)
            panel.Children.Add(_withHeader);
        if (export)
        {
            StackPanel entryRow = new() { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(24, 0, 0, 0) };
            entryRow.Children.Add(new TextBlock { Text = Lang.T("Memory.BinaryEntry"), VerticalAlignment = VerticalAlignment.Center });
            entryRow.Children.Add(_entry);
            _withHeader.IsCheckedChanged += (_, _) => entryRow.IsEnabled = _withHeader.IsChecked == true;
            entryRow.IsEnabled = withHeader;
            panel.Children.Add(entryRow);
        }
        panel.Children.Add(_info);
        panel.Children.Add(_error);
        Button ok = new() { Content = "OK", IsDefault = true, MinWidth = 90 };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) =>
        {
            if (!Check())
                return;
            Accepted = true;
            Close();
        };
        cancel.Click += (_, _) => Close();
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } });
        Content = panel;
        Opened += (_, _) => Check();
    }

    /// <summary>The choices checked: the range (end, number of bytes) shown, or what is wrong.</summary>
    bool Check()
    {
        _error.Text = "";
        int i = _memory.SelectedIndex;
        Block = i >= 0 && i < _blocks.Count ? _blocks[i] : 0;
        if (!DebuggerWindow.TryParseAddress(_start.Text, out ushort start))
        {
            _error.Text = Lang.T("Debugger.InvalidAddress");
            return false;
        }
        int length;
        if (_export)
        {
            if (!DebuggerWindow.TryParseAddress(_end.Text, out ushort end) || end < start)
            {
                _error.Text = Lang.T("Memory.BinaryInvalidEnd");
                return false;
            }
            if (!DebuggerWindow.TryParseAddress(_entry.Text, out ushort entry))
            {
                _error.Text = Lang.T("Debugger.InvalidAddress");
                return false;
            }
            Entry = entry;
            length = end - start + 1;
        }
        else
        {
            WithHeader = _withHeader.IsChecked == true;
            length = _header != null && !WithHeader ? Math.Min(_header.Length, _fileLength - 128) : _fileLength;
            if (length <= 0)
            {
                _error.Text = Lang.T("Memory.BinaryEmpty");
                return false;
            }
        }
        WithHeader = _withHeader.IsChecked == true;
        int last = start + length - 1;
        // a ROM: the range stays in its 16 KB (the rest of the view is the memory seen by the Z80)
        if (Block < 0)
        {
            int romStart = CpcMachine.RomBlockStart(Block);
            if (start < romStart || last > romStart + 0x3FFF)
            {
                _error.Text = Lang.F("Memory.BinaryOutsideRom", romStart, romStart + 0x3FFF);
                return false;
            }
        }
        else if (last > 0xFFFF)
        {
            _error.Text = Lang.F("Memory.BinaryTooLong", length, 0x10000 - start);
            return false;
        }
        Start = start;
        End = (ushort)last;
        _info.Text = Lang.F("Memory.BinaryRange", start, last, length);
        return true;
    }

    // ------------------------------------------------------------------ tests
    public (string Start, int MemoryIndex, bool HeaderShown) StateForTest => (_start.Text, _memory.SelectedIndex, _withHeader.IsVisible && _withHeader.Parent != null);
}
