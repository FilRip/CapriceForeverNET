// Outils > Désassembler un binaire: a file of the disk of drive A or B (chosen in its catalogue: name, extension,
// size) or a file of the computer (its AMSDOS header, when it has one, is not disassembled) is disassembled at its
// start address; the first line gives its start and execution addresses (those of the AMSDOS header). The start
// address can be changed (file without header). The text can be saved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class DisassemblerWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Warning = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40));

    /// <summary>A file of the catalogue of the disk.</summary>
    sealed record CatEntry(string Key, string Name, string Extension, int User, int Size, bool Hidden);

    readonly EmulatorRunner _runner;
    readonly ListBox _cat = new() { FontFamily = Mono, FontSize = 13, Width = 300, Margin = new Thickness(0, 0, 8, 0), IsVisible = false };
    readonly TextBox _origin = new() { FontFamily = Mono, Width = 90 };
    readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    readonly TextBox _text = new()
    {
        FontFamily = Mono,
        FontSize = 13,
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
    };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    readonly Button _save = new() { Content = Lang.T("Disassembler.Save"), IsEnabled = false };

    List<CatEntry> _entries = [];
    DiskDrive _drive;
    bool _filling;
    byte[] _data;                // the bytes disassembled (without the AMSDOS header)
    AmsdosHeader _header;
    string _name;

    public DisassemblerWindow(MainWindow main, EmulatorRunner runner)
    {
        _runner = runner;
        Title = Lang.T("Disassembler.Title");
        Icon = main.Icon;
        Width = 1000;
        Height = 680;
        MinWidth = 560;
        MinHeight = 360;

        Button driveA = new() { Content = Lang.T("Disassembler.FileDriveA") };
        Button driveB = new() { Content = Lang.T("Disassembler.FileDriveB") };
        Button computer = new() { Content = Lang.T("Disassembler.FileComputer") };
        driveA.Click += async (_, _) => await ShowCatalogue(DiskDrive.A);
        driveB.Click += async (_, _) => await ShowCatalogue(DiskDrive.B);
        computer.Click += async (_, _) => await OpenComputerFile();
        _cat.SelectionChanged += async (_, _) =>
        {
            if (!_filling && _cat.SelectedIndex >= 0)
                await LoadDiskFile(_cat.SelectedIndex);
        };
        _cat.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 3)) },
        });
        Button disassemble = new() { Content = Lang.T("Disassembler.Disassemble") };
        disassemble.Click += (_, _) => Redo();
        _origin.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                Redo();
        };
        ToolTip.SetTip(_origin, Lang.T("Disassembler.StartAddressTip"));
        _save.Click += async (_, _) => await Save();
        ScrollViewer.SetHorizontalScrollBarVisibility(_text, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(_text, ScrollBarVisibility.Auto);

        WrapPanel sources = new()
        {
            ItemSpacing = 8,
            LineSpacing = 8,
            Children = { driveA, driveB, computer },
        };
        StackPanel originRow = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 8),
            Children =
            {
                new TextBlock { Text = Lang.T("Disassembler.StartAddress"), VerticalAlignment = VerticalAlignment.Center },
                _origin,
                disassemble,
                _file,
            },
        };
        DockPanel bottom = new() { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(_save, Dock.Left);
        bottom.Children.Add(_save);
        bottom.Children.Add(_status);

        DockPanel root = new() { Margin = new Thickness(10) };
        DockPanel.SetDock(sources, Dock.Top);
        DockPanel.SetDock(originRow, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(_cat, Dock.Left);
        root.Children.Add(sources);
        root.Children.Add(originRow);
        root.Children.Add(bottom);
        root.Children.Add(_cat);
        root.Children.Add(_text);
        Content = root;
        Status(Lang.T("Disassembler.ChooseSource"));
    }

    void Status(string text, bool error = false)
    {
        _status.Text = text;
        if (error)
            _status.Foreground = Warning;
        else
            _status.ClearValue(TextBlock.ForegroundProperty);
    }

    // ------------------------------------------------------------------ sources
    /// <summary>The catalogue of the disk of the drive (CAT: name, extension, size), to choose the file.</summary>
    async Task ShowCatalogue(DiskDrive drive)
    {
        _drive = drive;
        List<CatEntry> entries = await _runner.InvokeAsync(m =>
        {
            AmsdosFileSystem fs = m.OpenFileSystem(drive, m.DetectAmsdosFormat(drive));
            if (fs == null)
                return null;
            List<CatEntry> list = [];
            foreach (AmsdosFile f in fs.Files)
            {
                AmsdosHeader h = fs.ReadHeader(f);
                list.Add(new CatEntry(f.Key, f.Name, f.Extension, f.User, h?.Length ?? f.Records * 128, f.Hidden));
            }
            return list;
        });
        _filling = true;
        _cat.ItemsSource = null;
        _filling = false;
        if (entries == null)
        {
            _entries = [];
            _cat.IsVisible = false;
            Status(Lang.F("Files.NoReadableAMSDOSDiskDrive", drive), true);
            return;
        }
        _entries = [.. entries.OrderBy(e => e.Name, StringComparer.Ordinal).ThenBy(e => e.Extension, StringComparer.Ordinal).ThenBy(e => e.User)];
        _filling = true;
        _cat.ItemsSource = _entries.Select(e => $"{(e.User != 0 ? $"{e.User}:" : "")}{e.Name,-8} {e.Extension,-3} {e.Size,7}{(e.Hidden ? " *" : "")}").ToList();
        _cat.SelectedIndex = -1;
        _filling = false;
        _cat.IsVisible = true;
        Status(_entries.Count == 0 ? Lang.F("Disassembler.NoFileDrive", drive) : Lang.F("Disassembler.ChooseFileDrive", _entries.Count, drive));
    }

    async Task LoadDiskFile(int index)
    {
        if (index < 0 || index >= _entries.Count)
            return;
        CatEntry entry = _entries[index];
        DiskDrive drive = _drive;
        (byte[] Data, AmsdosHeader Header)? read = await _runner.InvokeAsync<(byte[], AmsdosHeader)?>(m =>
        {
            AmsdosFileSystem fs = m.OpenFileSystem(drive, m.DetectAmsdosFormat(drive));
            AmsdosFile f = fs?.Files.FirstOrDefault(x => x.Key == entry.Key);
            return f == null ? null : (fs.ReadFile(f, false), fs.ReadHeader(f));
        });
        if (read == null)
        {
            Status(Lang.T("Files.FileNotFoundHasDiskChanged"), true);
            return;
        }
        string name = entry.Extension.Length > 0 ? $"{entry.Name}.{entry.Extension}" : entry.Name;
        Load($"{drive}: {name}", read.Value.Data, read.Value.Header);
    }

    async Task OpenComputerFile()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("Disassembler.FileComputer"),
            AllowMultiple = false,
        });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path == null)
            return;
        byte[] raw;
        try
        {
            raw = await File.ReadAllBytesAsync(path);
        }
        catch (Exception ex)
        {
            Status(ex.Message, true);
            return;
        }
        _cat.IsVisible = false;
        LoadComputerFile(Path.GetFileName(path), raw);
    }

    /// <summary>A file of the computer: its AMSDOS header (checksum right) is not disassembled, its addresses are kept.</summary>
    void LoadComputerFile(string name, byte[] raw)
    {
        AmsdosHeader header = AmsdosHeader.Read(raw);
        byte[] data = raw;
        if (header != null)
            data = raw[128..(128 + Math.Min(header.Length, raw.Length - 128))];
        Load(name, data, header);
    }

    // ------------------------------------------------------------------ disassembly
    void Load(string name, byte[] data, AmsdosHeader header)
    {
        _name = name;
        _data = data;
        _header = header;
        _origin.Text = $"&{header?.Load ?? 0:X4}";
        _file.Text = header != null
            ? Lang.F("Disassembler.FileWithHeader", name, data.Length)
            : Lang.F("Disassembler.FileWithoutHeader", name, data.Length);
        Disassemble((ushort)(header?.Load ?? 0));
    }

    /// <summary>"Désassembler": again, at the start address given.</summary>
    void Redo()
    {
        if (_data == null)
        {
            Status(Lang.T("Disassembler.ChooseSource"), true);
            return;
        }
        if (!TryParseAddress(_origin.Text, out ushort origin))
        {
            Status(Lang.T("Debugger.InvalidAddress"), true);
            return;
        }
        Disassemble(origin);
    }

    void Disassemble(ushort origin)
    {
        if (_data.Length > 0x10000)
            Status(Lang.T("Disassembler.Only64KB"), true);
        List<CpcMachine.DasmLine> lines = BinaryDisassembler.Disassemble(_data, origin);
        StringBuilder sb = new();
        void Line(string text) => sb.Append(text).Append('\n');
        // the first line: the start and execution addresses
        if (_header != null)
            Line(Lang.F("Disassembler.CommentAddresses", _header.Load, _header.Entry));
        else
            Line(Lang.F("Disassembler.CommentNoHeader", origin));
        Line($"; {_name} ({Lang.F("Disassembler.Bytes", _data.Length)})");
        if (_header != null && origin != _header.Load)
            Line(Lang.F("Disassembler.CommentOrigin", origin));
        Line("");
        int entry = _header?.Entry ?? -1;
        foreach (CpcMachine.DasmLine l in lines)
        {
            if (l.Address == entry && l.Address != origin)
                Line(Lang.T("Disassembler.CommentEntry"));
            Line($"{l.Address:X4}  {l.Bytes,-12} {l.Text}");
        }
        _text.Text = sb.ToString();
        _text.CaretIndex = 0;
        _save.IsEnabled = true;
        if (_data.Length <= 0x10000)
            Status(Lang.F("Disassembler.Done", _name, lines.Count, origin, (ushort)(origin + Math.Max(0, _data.Length - 1))));
    }

    static bool TryParseAddress(string text, out ushort value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string t = text.Trim();
        if (t.StartsWith('&') || t.StartsWith('#') || t.StartsWith('$'))
            t = t[1..];
        else if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            t = t[2..];
        if (!uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) || v > 0xFFFF)
            return false;
        value = (ushort)v;
        return true;
    }

    // ------------------------------------------------------------------ saving
    async Task Save()
    {
        if (string.IsNullOrEmpty(_text.Text))
            return;
        string baseName = Path.GetFileNameWithoutExtension(_name.Contains(": ") ? _name[(_name.IndexOf(": ") + 2)..] : _name);
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("Disassembler.Save"),
            SuggestedFileName = baseName + ".asm",
            DefaultExtension = "asm",
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType(Lang.T("Disassembler.AsmFiles")) { Patterns = ["*.asm", "*.txt"] },
            ],
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        try
        {
            await File.WriteAllTextAsync(path, _text.Text.Replace("\n", Environment.NewLine));
            Status(Lang.F("Disassembler.Saved", path));
        }
        catch (Exception ex)
        {
            Status(ex.Message, true);
        }
    }

    // ------------------------------------------------------------------ tests
    public Task ShowCatalogueForTest(DiskDrive drive) => ShowCatalogue(drive);
    public IReadOnlyList<string> CatalogueForTest => _cat.ItemsSource as IReadOnlyList<string> ?? [];
    public Task LoadDiskFileForTest(int index) => LoadDiskFile(index);
    public void LoadComputerFileForTest(string name, byte[] raw) => LoadComputerFile(name, raw);
    public string TextForTest => _text.Text;
    public string StatusForTest => _status.Text;
    public void SetOriginForTest(string text)
    {
        _origin.Text = text;
        Redo();
    }
}
