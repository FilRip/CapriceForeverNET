// Machine settings: the Symbiface II. Its IDE disk is a folder of the PC (seen by the CPC as a FAT32 volume, written
// back into the folder), its 32 rewritable ROMs are a file of 512 Ko (a ROM of the PC can be put in one of them here,
// the CPC can change them with ROManager), the switches and the jumper J2 say which ROMs the CPC sees. Checking it
// unchecks the X-Mass, the Cyboard and the X-Mem (the same ports, the same ROM numbers), and the other way round.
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
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class SettingsWindow
{
    const string Symbiface2DataFolder = "Symbiface II";
    static readonly int[] Symbiface2Sizes = [128, 512, 2048, 8192];

    readonly CheckBox _sf2 = new() { Content = Lang.T("Settings.Symbiface2") };
    readonly TextBox _sf2Folder = new() { MinWidth = 260 };
    readonly ComboBox _sf2Size = new() { MinWidth = 120 };
    readonly TextBox _sf2RomFile = new() { MinWidth = 260 };
    readonly CheckBox[] _sf2Slots = new CheckBox[32];
    readonly CheckBox _sf2KeepAmsdos = new() { Content = Lang.T("Settings.Symbiface2KeepAmsdos") };
    readonly ComboBox _sf2Slot = new() { MinWidth = 220 };
    readonly TextBlock _sf2Message = new() { FontSize = 12, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(28, 0, 0, 0) };
    byte[] _sf2Roms;                                     // the ROMs of the file, as shown in the list
    bool _sf2SlotsAuto;                                  // no choice saved yet: the ROMs that hold one are seen

    /// <summary>The panel under the check box: folder, size, ROMs, switches.</summary>
    Control Symbiface2Panel()
    {
        _sf2.IsChecked = _p.Symbiface2;
        _sf2Folder.Text = _p.Symbiface2Folder;
        _sf2RomFile.Text = _p.Symbiface2RomFile;
        _sf2KeepAmsdos.IsChecked = _p.Symbiface2KeepAmsdos;
        foreach (int mb in Symbiface2Sizes)
            _sf2Size.Items.Add(mb >= 1024 ? Lang.F("Settings.SizeGB", mb / 1024) : Lang.F("Settings.SizeMB", mb));
        _sf2Size.SelectedIndex = Math.Max(0, Array.IndexOf(Symbiface2Sizes, _p.Symbiface2DiskMB) is int i and >= 0 ? i : 1);
        LoadSymbiface2Roms();
        _sf2SlotsAuto = _p.Symbiface2RomSlots < 0;
        uint mask = _sf2SlotsAuto ? MachineProfile.Symbiface2RomsHeld(_sf2Roms) : (uint)_p.Symbiface2RomSlots;
        WrapPanel switches = new() { Margin = new Thickness(28, 0, 0, 0) };
        for (int n = 0; n < 32; n++)
        {
            _sf2Slots[n] = new CheckBox { Content = n.ToString(), IsChecked = (mask >> n & 1) != 0, MinWidth = 52 };
            _sf2Slots[n].IsCheckedChanged += (_, _) => _sf2SlotsAuto = false;
            switches.Children.Add(_sf2Slots[n]);
        }
        FillSymbiface2Slots();

        // the same ports or the same ROM numbers: one board at a time
        _sf2.IsCheckedChanged += (_, _) =>
        {
            if (_sf2.IsChecked != true)
                return;
            _xmass.IsChecked = false;
            _cyboard.IsChecked = false;
            _xmem.IsChecked = false;
        };
        foreach (CheckBox other in new[] { _xmass, _cyboard, _xmem })
            other.IsCheckedChanged += (_, _) =>
            {
                if (other.IsChecked == true)
                    _sf2.IsChecked = false;
            };

        Button browse = new() { Content = "..." };
        browse.Click += async (_, _) =>
        {
            IStorageFolder start = await StorageProvider.TryGetFolderFromPathAsync(MachineProfile.DataFolder);
            IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Lang.T("Settings.Symbiface2FolderTitle"), SuggestedStartLocation = start });
            string path = folders.FirstOrDefault()?.LocalPath();
            if (path != null)
                _sf2Folder.Text = ShortData(path, "");
        };
        Button browseRoms = new() { Content = "..." };
        browseRoms.Click += async (_, _) =>
        {
            string path = await PickDataFile(Lang.T("Settings.Symbiface2RomFile"), Symbiface2DataFolder,
                new FilePickerFileType("ROMs (*.bin, *.rom)") { Patterns = ["*.bin", "*.BIN", "*.rom", "*.ROM"] });
            if (path == null)
                return;
            _sf2RomFile.Text = ShortData(path, Symbiface2DataFolder);
            LoadSymbiface2Roms();
            FillSymbiface2Slots();
        };
        Button load = new() { Content = Lang.T("Settings.Symbiface2LoadRom") };
        Button clear = new() { Content = Lang.T("Settings.Symbiface2ClearRom") };
        load.Click += async (_, _) => await LoadRomIntoSymbiface2Slot();
        clear.Click += (_, _) => PutIntoSymbiface2Slot(null);
        StackPanel slotRow = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(28, 2, 0, 2),
            Children = { new TextBlock { Text = Lang.T("Settings.Symbiface2Slot"), VerticalAlignment = VerticalAlignment.Center }, _sf2Slot, load, clear },
        };
        _sf2KeepAmsdos.Margin = new Thickness(28, 0, 0, 0);
        Grid size = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), Margin = new Thickness(28, 0, 0, 0) };
        TextBlock sizeLabel = new() { Text = Lang.T("Settings.Symbiface2DiskSize"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        Grid.SetColumn(_sf2Size, 1);
        size.Children.Add(sizeLabel);
        size.Children.Add(_sf2Size);
        StackPanel panel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.Symbiface2Folder"), _sf2Folder, browse),
                size,
                Hint(Lang.T("Settings.Symbiface2FolderHint")),
                FileRow(Lang.T("Settings.Symbiface2RomFile"), _sf2RomFile, browseRoms),
                slotRow,
                new TextBlock { Text = Lang.T("Settings.Symbiface2Switches"), FontSize = 12, Margin = new Thickness(28, 4, 0, 0) },
                switches,
                _sf2KeepAmsdos,
                Hint(Lang.T("Settings.Symbiface2Hint")),
                _sf2Message,
            },
        };
        void Enable() => panel.IsEnabled = _sf2.IsChecked == true;
        _sf2.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return panel;
    }

    string Symbiface2RomPath => MachineProfile.ResolveData(Clean(_sf2RomFile.Text, MachineProfile.DefaultSymbiface2RomFile), Symbiface2DataFolder);

    /// <summary>The ROMs of the file (all &amp;FF when it does not exist yet).</summary>
    void LoadSymbiface2Roms()
    {
        _sf2Roms = new byte[32 * 16384];
        Array.Fill(_sf2Roms, (byte)0xFF);
        try
        {
            string path = Symbiface2RomPath;
            if (File.Exists(path))
            {
                byte[] data = File.ReadAllBytes(path);
                data.AsSpan(0, Math.Min(data.Length, _sf2Roms.Length)).CopyTo(_sf2Roms);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The list of the 32 ROMs: number and name of the ROM in each one (or empty).</summary>
    void FillSymbiface2Slots()
    {
        int selected = Math.Max(0, _sf2Slot.SelectedIndex);
        _sf2Slot.Items.Clear();
        uint held = MachineProfile.Symbiface2RomsHeld(_sf2Roms);
        for (int n = 0; n < 32; n++)
            _sf2Slot.Items.Add($"{n,2}  " + ((held >> n & 1) != 0 ? RomName(_sf2Roms.AsSpan(n * 16384, 16384)) : Lang.T("Settings.Symbiface2Empty")));
        _sf2Slot.SelectedIndex = selected;
    }

    /// <summary>The name of a ROM: the first name of its table of commands (the title of the ROM).</summary>
    static string RomName(ReadOnlySpan<byte> rom)
    {
        int table = rom[4] | rom[5] << 8;
        if (table < 0xC000 || table >= 0x10000)
            return "ROM";
        StringBuilder s = new();
        for (int at = table - 0xC000; at < rom.Length && s.Length < 16; at++)
        {
            char c = (char)(rom[at] & 0x7F);
            if (c >= ' ')
                s.Append(c);
            if ((rom[at] & 0x80) != 0)
                break;
        }
        return s.Length > 0 ? s.ToString() : "ROM";
    }

    /// <summary>A ROM of the PC (16 Ko, header of 128 bytes of AMSDOS taken away) into the ROM chosen in the list.</summary>
    async Task LoadRomIntoSymbiface2Slot()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("Settings.Symbiface2LoadRom"),
            FileTypeFilter = [new FilePickerFileType("ROM (*.rom, *.bin)") { Patterns = ["*.rom", "*.ROM", "*.bin", "*.BIN"] }],
        });
        string path = files.FirstOrDefault()?.LocalPath();
        if (path == null)
            return;
        try
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length == 16384 + 128)
                data = data[128..];
            PutIntoSymbiface2Slot(data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Symbiface2Message(Lang.F("Settings.CannotCreate", path, ex.Message));
        }
    }

    /// <summary>A ROM (or nothing: all &amp;FF) into the ROM chosen in the list; the file written now, the ROM seen.</summary>
    void PutIntoSymbiface2Slot(byte[] rom)
    {
        int n = Math.Max(0, _sf2Slot.SelectedIndex);
        Span<byte> slot = _sf2Roms.AsSpan(n * 16384, 16384);
        slot.Fill(0xFF);
        rom?.AsSpan(0, Math.Min(rom.Length, 16384)).CopyTo(slot);
        string path = Symbiface2RomPath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, _sf2Roms);
            _sf2Slots[n].IsChecked = rom != null;
            FillSymbiface2Slots();
            Symbiface2Message(rom != null ? Lang.F("Settings.Symbiface2RomLoaded", n) : Lang.F("Settings.Symbiface2RomCleared", n));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Symbiface2Message(Lang.F("Settings.CannotCreate", path, ex.Message));
        }
    }

    void Symbiface2Message(string text)
    {
        _sf2Message.Text = text;
        _sf2Message.IsVisible = true;
    }

    /// <summary>OK: the Symbiface II into the profile.</summary>
    void SaveSymbiface2()
    {
        _p.Symbiface2 = _sf2.IsChecked == true;
        _p.Symbiface2Folder = Clean(_sf2Folder.Text, MachineProfile.DefaultSymbiface2Folder);
        _p.Symbiface2DiskMB = Symbiface2Sizes[Math.Clamp(_sf2Size.SelectedIndex, 0, Symbiface2Sizes.Length - 1)];
        _p.Symbiface2RomFile = Clean(_sf2RomFile.Text, MachineProfile.DefaultSymbiface2RomFile);
        _p.Symbiface2KeepAmsdos = _sf2KeepAmsdos.IsChecked == true;
        uint mask = 0;
        for (int n = 0; n < 32; n++)
            if (_sf2Slots[n].IsChecked == true)
                mask |= 1u << n;
        _p.Symbiface2RomSlots = _sf2SlotsAuto ? -1 : mask;
    }

    public CheckBox Symbiface2ForTest => _sf2;
}
