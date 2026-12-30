// Machine settings (port of the "Emulator" and "ROMs" parts of TFormEmulatorSettings).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class SettingsWindow : Window
{
    readonly MachineProfile _p;
    readonly string _romsDir;
    readonly ComboBox _device = new() { ItemsSource = MachineProfile.DeviceLabels, MinWidth = 220 };
    readonly ComboBox _brand = new() { ItemsSource = MachineProfile.Brands, MinWidth = 220 };
    readonly ComboBox _crtc = new()
    {
        ItemsSource = new[]
        {
            "0 : Hitachi HD6845S / UMC UM6845",
            "1 : UMC UM6845R",
            "2 : Motorola MC6845",
            Lang.T("Settings.3AmstradAMS40489ASICCPC"),
            Lang.T("Settings.4AmstradAMS40226PreASIC"),
        },
        MinWidth = 220,
    };
    readonly CheckBox _floppy = new() { Content = Lang.T("Settings.DiskDriveFDCController") };
    readonly CheckBox _fastFdc = new() { Content = Lang.T("Settings.FastDiskNoWaitingDrive") };
    readonly CheckBox _mem64 = new() { Content = Lang.T("Settings.64KBExpansion128KBAllBuilt6128") };
    readonly CheckBox _mem256 = new() { Content = Lang.T("Settings.256KBExpansion") };
    readonly CheckBox _silicon = new() { Content = Lang.T("Settings.SiliconDisc256KB") };
    readonly CheckBox _mem4m = new() { Content = Lang.T("Settings.4MBExpansion") };
    readonly CheckBox _mf2 = new() { Content = Lang.T("Settings.Multiface2STOPButtonF10") };
    readonly TextBox _mf2Rom = new() { MinWidth = 260 };
    readonly CheckBox _hacker = new() { Content = Lang.T("Settings.HackerButtonEnd") };
    readonly CheckBox _m4 = new() { Content = Lang.T("Settings.M4Board") };
    readonly TextBox _m4Folder = new() { MinWidth = 260 };
    readonly CheckBox _usifac = new() { Content = Lang.T("Settings.UsifacII") };
    readonly CheckBox _net4cpc = new() { Content = Lang.T("Settings.Net4Cpc") };
    readonly ComboBox _net4cpcNetwork = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly List<string> _net4cpcNetworkIds = [];             // id of each line of _net4cpcNetwork ("": the system)
    readonly TextBox _usifacFolder = new() { MinWidth = 260 };
    readonly ComboBox _usifacModule = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ComboBox _usifacWifi = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly List<string> _usifacWifiIds = [];                // id of each line of _usifacWifi ("": the system)
    readonly ComboBox _usifacLink = new() { MinWidth = 200 };
    readonly TextBox _usifacTarget = new() { MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ComboBox _m4Network = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly List<string> _m4NetworkIds = [];                 // id of each line of _m4Network ("": the system)
    // rewind (CpcMachine.Rewind.cs): seconds kept, keys
    readonly NumericUpDown _rewindSeconds = new()
    {
        Minimum = 0,
        Maximum = MachineProfile.MaxRewindSeconds,
        Increment = 30,
        FormatString = "0",
        Width = 150,
        VerticalAlignment = VerticalAlignment.Center,
    };
    readonly KeyPickerButton _rewindKey = new(), _forwardKey = new(), _pauseKey = new();
    readonly TextBox _hackerRom = new() { MinWidth = 260 };
    readonly CheckBox _tmpi = new() { Content = Lang.T("Settings.TechniMusiqueTMPISpeechSynthesizer") };
    readonly CheckBox _playCity = new() { Content = Lang.T("Settings.PlayCity2ExtraAYSoundChipsStereo") };
    readonly CheckBox _digiblaster = new() { Content = Lang.T("Settings.Digiblaster8BitDigitalSoundPrinter") };
    // speech synthesizers with the SP0256: only one of the two (checking one unchecks the other)
    readonly CheckBox _speechDk = new() { Content = Lang.T("Settings.DkTronicsSpeechSP0256Speech") };
    readonly CheckBox _speechSsa1 = new() { Content = Lang.T("Settings.AmstradSSA1SpeechSP0256Speech") };
    // X-Mem, X-Mass, HD20, Albireo (TFormEmulatorSettings of the original; the HD20 is not in the original)
    readonly CheckBox _xmem = new() { Content = Lang.T("Settings.XMem512KBFlashROMs031Except7512KBRAM") };
    readonly TextBox _xmemFile = new() { MinWidth = 260 };
    readonly RadioButton _xmemWinbond = new() { Content = "Winbond", GroupName = "xmemchip" };
    readonly RadioButton _xmemSST = new() { Content = "SST", GroupName = "xmemchip" };
    readonly CheckBox _xmemBoot = new() { Content = Lang.T("Settings.StartXMemSystemPage7BASICPage0Flash") };
    readonly CheckBox _xmass = new() { Content = Lang.T("Settings.XMassIDEInterfaceWith128512MBDisk") };
    readonly TextBox _xmassFile = new() { MinWidth = 260 };
    readonly RadioButton _xmass128 = new() { Content = "128M", GroupName = "xmasssize" };
    readonly RadioButton _xmass512 = new() { Content = "512M", GroupName = "xmasssize" };
    readonly CheckBox _hd20 = new() { Content = Lang.T("Settings.Hd20") };
    readonly TextBox _hd20File = new() { MinWidth = 260 };
    readonly CheckBox _albireo = new() { Content = Lang.T("Settings.AlbireoMicroSDCardFolderPCUniDOS") };
    readonly TextBox _sharedFolder = new() { MinWidth = 260 };
    readonly TextBlock _expansionMessage = new() { FontSize = 12, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    readonly TextBox _lower = new() { MinWidth = 260 };
    readonly TextBox _cartridge = new() { MinWidth = 260 };
    readonly TextBox[] _upper = new TextBox[CapriceForever.Core.Native.NB_UPPER_ROMS];      // 32 upper ROMs, as the engine

    public MachineProfile Result { get; private set; }

    public SettingsWindow(MachineProfile profile, string romsDirectory)
    {
        _p = profile.Clone();
        _romsDir = romsDirectory;
        Title = Lang.T("Settings.MachineSettings") + profile.Name;
        Width = 640;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _device.SelectedIndex = _p.Device;
        _brand.SelectedIndex = Math.Max(0, Array.FindIndex(MachineProfile.Brands, b => b.Equals(_p.Brand, StringComparison.OrdinalIgnoreCase)));
        _crtc.SelectedIndex = _p.CRTCType;
        _floppy.IsChecked = _p.FloppyDrive;
        _fastFdc.IsChecked = _p.FastFDC;
        _mem64.IsChecked = _p.Memory64k;
        _mem256.IsChecked = _p.Memory256k;
        _silicon.IsChecked = _p.SiliconDisc256k;
        _mem4m.IsChecked = _p.Memory4M;
        _mf2.IsChecked = _p.Multiface2;
        _mf2Rom.Text = string.IsNullOrEmpty(_p.Multiface2ROM) ? MachineProfile.DefaultMultiface2 : _p.Multiface2ROM;
        _hacker.IsChecked = _p.Hacker;
        _m4.IsChecked = _p.M4Board;
        _m4Folder.Text = _p.M4Folder;
        _usifac.IsChecked = _p.Usifac;
        _usifacFolder.Text = _p.UsifacFolder;
        _net4cpc.IsChecked = _p.Net4Cpc;
        FillM4Networks();
        FillNetworkCards(_net4cpcNetwork, _net4cpcNetworkIds, _p.Net4CpcNetwork);
        FillUsifacWifi();
        _rewindSeconds.Value = _p.RewindSeconds;
        _rewindKey.KeyName = _p.RewindKey;
        _forwardKey.KeyName = _p.ForwardKey;
        _pauseKey.KeyName = _p.PauseKey;
        _hackerRom.Text = string.IsNullOrEmpty(_p.HackerROM) ? MachineProfile.EmptyRom : _p.HackerROM;
        _tmpi.IsChecked = _p.TechniMusique;
        _playCity.IsChecked = _p.PlayCity;
        _digiblaster.IsChecked = _p.Digiblaster;
        _speechDk.IsChecked = _p.Speech == SpeechSynthesizer.DkTronics;
        _speechSsa1.IsChecked = _p.Speech == SpeechSynthesizer.Ssa1;
        _speechDk.IsCheckedChanged += (_, _) =>
        {
            if (_speechDk.IsChecked == true)
                _speechSsa1.IsChecked = false;
            UpdateDkSpeechRom(_speechDk.IsChecked == true);
        };
        _speechSsa1.IsCheckedChanged += (_, _) =>
        {
            if (_speechSsa1.IsChecked == true)
                _speechDk.IsChecked = false;
        };
        _m4.IsCheckedChanged += (_, _) => UpdateM4Rom(_m4.IsChecked == true);
        _usifac.IsCheckedChanged += (_, _) => UpdateUsifacRom(_usifac.IsChecked == true);
        _silicon.IsCheckedChanged += (_, _) => UpdateSiliconDiscRom(_silicon.IsChecked == true);
        _xmem.IsChecked = _p.XMem;
        _xmemFile.Text = _p.XMemFile;
        _xmemSST.IsChecked = _p.XMemSST;
        _xmemWinbond.IsChecked = !_p.XMemSST;
        _xmemBoot.IsChecked = _p.XMemBoot;
        _xmass.IsChecked = _p.XMass;
        _xmassFile.Text = _p.XMassFile;
        bool big = true;
        try
        {
            string path = _p.XMassPath;
            if (File.Exists(path))
                big = new FileInfo(path).Length > XMassImage.Size128;
        }
        catch
        {
        }
        _xmass512.IsChecked = big;
        _xmass128.IsChecked = !big;
        _hd20.IsChecked = _p.Hd20;
        _hd20File.Text = _p.Hd20File;
        _albireo.IsChecked = _p.Albireo;
        _sharedFolder.Text = _p.SharedFolder;
        _lower.Text = _p.LowerROM;
        _cartridge.Text = _p.CartridgeFilename;

        Grid machine = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), Margin = new Thickness(0, 4, 0, 0) };
        AddRow(machine, 0, Lang.T("Settings.Model"), _device);
        AddRow(machine, 1, Lang.T("Settings.BrandStartupScreen"), _brand);
        AddRow(machine, 2, Lang.T("Settings.CRTCType"), _crtc);

        Grid cart = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto") };
        AddRomRow(cart, 0, Lang.T("Main.Cartridge"), _cartridge, Cartridge.BuiltInUK, cartridge: true,
            defaultFor: () => Cartridge.BuiltInFor(Math.Max(0, _device.SelectedIndex)));
        // another model: its built-in system cartridge (when one was chosen, not a game)
        _device.SelectionChanged += (_, _) =>
        {
            if (Cartridge.IsBuiltIn(_cartridge.Text) && _device.SelectedIndex >= Core.Native.PLUS_MODEL_464_UK)
                _cartridge.Text = Cartridge.BuiltInFor(_device.SelectedIndex);
        };

        Grid mf2 = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
        AddRomRow(mf2, 0, Lang.T("Settings.Multiface2ROM"), _mf2Rom, MachineProfile.DefaultMultiface2);

        // Le Hacker: a ROM of the user (none built in)
        Grid hacker = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
        AddRomRow(hacker, 0, Lang.T("Settings.HackerROM"), _hackerRom, null);

        Grid roms = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto") };
        AddRomRow(roms, 0, Lang.T("Settings.LowerROMSystem"), _lower, MachineProfile.DefaultOS);
        for (int i = 0; i < _upper.Length; i++)
        {
            _upper[i] = new TextBox { Text = _p.UpperROMs != null && i < _p.UpperROMs.Length ? _p.UpperROMs[i] : MachineProfile.EmptyRom };
            string def = i == 0 ? MachineProfile.DefaultBASIC : i == 7 ? MachineProfile.DefaultAMSDOS : null;
            AddRomRow(roms, i + 1, Lang.F("Settings.UpperROM", i), _upper[i], def, builtIns: MachineProfile.BuiltInUpperRoms);
        }

        Button ok = new() { Content = "OK", IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();

        Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                Dock(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 12, 0, 0),
                    Children = { ok, cancel },
                }, Avalonia.Controls.Dock.Bottom),
                new ScrollViewer
                {
                    Content = new StackPanel
                    {
                        Spacing = 6,
                        Children =
                        {
                            Section(Lang.T("Settings.Machine")), machine,
                            Section(Lang.T("Settings.Disks")), _floppy, _fastFdc,
                            Section(Lang.T("Settings.Memory")), _mem64, _mem256, _silicon, _mem4m,
                            Section(Lang.T("Settings.Peripherals")), _mf2, mf2, _hacker, hacker, Hint(Lang.T("Settings.HackerHint")), _m4, M4Panel(), _usifac, UsifacPanel(), _net4cpc, Net4CpcPanel(), _cyboard, CyboardPanel(), _sf2, Symbiface2Panel(), _rsf3, Rsf3Panel(), _tmpi, _speechDk, _speechSsa1, _playCity, _digiblaster,
                            Section(Lang.T("Settings.Rewind")), RewindPanel(),
                            Section(Lang.T("Settings.StorageXMemXMassAlbireo")),
                            ExpansionsPanel(),
                            Section(Lang.T("Settings.CPC464Plus6128Plus")),
                            new TextBlock
                            {
                                Text = Lang.T("Settings.CPCSystemOSBASICAMSDOSCartridge"),
                                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                            },
                            cart,
                            Section("ROMs"),
                            new TextBlock
                            {
                                Text = Lang.T("Settings.DefaultStandardROMModelEmptyEmpty"),
                                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                            },
                            roms,
                        },
                    },
                },
            },
        };
    }

    // ------------------------------------------------------------------ rewind
    Control RewindPanel()
    {
        Grid g = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"), RowSpacing = 6, Margin = new Thickness(28, 0, 0, 0) };
        void Row(int row, string label, Control c, Control extra = null)
        {
            TextBlock t = new() { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            Grid.SetRow(t, row);
            Grid.SetRow(c, row);
            Grid.SetColumn(c, 1);
            g.Children.Add(t);
            g.Children.Add(c);
            if (extra != null)
            {
                Grid.SetRow(extra, row);
                Grid.SetColumn(extra, 2);
                extra.Margin = new Thickness(12, 0, 0, 0);
                g.Children.Add(extra);
            }
        }
        TextBlock memory = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Opacity = 0.8 };
        void ShowMemory()
        {
            int sec = (int)(_rewindSeconds.Value ?? 0);
            memory.Text = sec == 0 ? Lang.T("Settings.RewindOff") : Lang.F("Settings.RewindMemory", Math.Max(1, sec * 50 / 1024), sec / 60, sec % 60);
        }
        _rewindSeconds.ValueChanged += (_, _) => ShowMemory();
        ShowMemory();
        Row(0, Lang.T("Settings.RewindSeconds"), _rewindSeconds, memory);
        Row(1, Lang.T("Settings.RewindBackKey"), _rewindKey);
        Row(2, Lang.T("Settings.RewindForwardKey"), _forwardKey);
        Row(3, Lang.T("Settings.RewindPauseKey"), _pauseKey);
        return new StackPanel { Spacing = 4, Children = { g, Hint(Lang.T("Settings.RewindHint")) } };
    }

    // ------------------------------------------------------------------ X-Mem, X-Mass, Albireo
    static TextBlock Hint(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8, Margin = new Thickness(28, 0, 0, 4) };

    /// <summary>A line "label [file] [...] [Créer]" under a check box, enabled with it.</summary>
    Control FileRow(string label, TextBox box, params Button[] buttons)
    {
        Grid g = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*" + string.Concat(Enumerable.Repeat(",Auto", buttons.Length))), Margin = new Thickness(28, 0, 0, 0) };
        TextBlock t = new() { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        box.Margin = new Thickness(0, 2);
        Grid.SetColumn(box, 1);
        g.Children.Add(t);
        g.Children.Add(box);
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].Margin = new Thickness(4, 2, 0, 2);
            Grid.SetColumn(buttons[i], 2 + i);
            g.Children.Add(buttons[i]);
        }
        return g;
    }

    static Control Radios(string label, params RadioButton[] radios)
    {
        StackPanel p = new() { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(28, 0, 0, 0) };
        p.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        foreach (RadioButton r in radios)
            p.Children.Add(r);
        return p;
    }

    Control ExpansionsPanel()
    {
        // X-Mem
        Button xmemBrowse = new() { Content = "..." };
        Button xmemCreate = new() { Content = Lang.T("Settings.Create") };
        xmemBrowse.Click += async (_, _) =>
        {
            string path = await PickDataFile(Lang.T("Settings.XMemFile"), "X-Mem", new FilePickerFileType("X-Mem (*.xmem)") { Patterns = new[] { "*.xmem", "*.XMEM" } });
            if (path != null)
                _xmemFile.Text = ShortData(path, "X-Mem");
        };
        xmemCreate.Click += async (_, _) => await CreateXMem();
        StackPanel xmemPanel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.File"), _xmemFile, xmemBrowse, xmemCreate),
                Radios(Lang.T("Settings.FlashChip"), _xmemWinbond, _xmemSST),
                Hint(Lang.T("Settings.WinbondSSTAreTwoMakersFlashChip") +
                     Lang.T("Settings.FlashDoNotProgramSameWayChooseThat") +
                     Lang.T("Settings.KnowFlashSavedAgainFileWhenCPC")),
                new Border { Margin = new Thickness(28, 0, 0, 0), Child = _xmemBoot },
            },
        };

        // X-Mass
        Button xmassBrowse = new() { Content = "..." };
        Button xmassCreate = new() { Content = Lang.T("Settings.Create") };
        xmassBrowse.Click += async (_, _) =>
        {
            string path = await PickDataFile(Lang.T("Settings.XMassImage"), "X-Mass", new FilePickerFileType("X-Mass (*.xmass, *.img)") { Patterns = new[] { "*.xmass", "*.XMASS", "*.img", "*.IMG" } });
            if (path != null)
                _xmassFile.Text = ShortData(path, "X-Mass");
        };
        xmassCreate.Click += async (_, _) => await CreateXMass();
        StackPanel xmassPanel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.Image"), _xmassFile, xmassBrowse, xmassCreate),
                Radios(Lang.T("Settings.SizeImageCreate"), _xmass128, _xmass512),
                Hint(Lang.T("Settings.CreateMakesNewImageChosenSizeAlready") +
                     Lang.T("Settings.CPCNeedsProgramXMassExampleUniDOS")),
            },
        };

        // Dobbertin HD20
        Button hd20Browse = new() { Content = "..." };
        Button hd20Create = new() { Content = Lang.T("Settings.Create") };
        hd20Browse.Click += async (_, _) =>
        {
            string path = await PickDataFile(Lang.T("Settings.Hd20Image"), "HD20", new FilePickerFileType("HD20 (*.img)") { Patterns = new[] { "*.img", "*.IMG" } });
            if (path != null)
                _hd20File.Text = ShortData(path, "HD20");
        };
        hd20Create.Click += async (_, _) => await CreateHd20();
        StackPanel hd20Panel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.Image"), _hd20File, hd20Browse, hd20Create),
                Hint(Lang.T("Settings.Hd20Hint")),
            },
        };

        // Albireo
        Button sharedBrowse = new() { Content = "..." };
        sharedBrowse.Click += async (_, _) =>
        {
            IStorageFolder start = await StorageProvider.TryGetFolderFromPathAsync(MachineProfile.DataFolder);
            IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Lang.T("Settings.FolderSharedWithAlbireo"), SuggestedStartLocation = start });
            string path = folders.FirstOrDefault()?.LocalPath();
            if (path != null)
                _sharedFolder.Text = ShortData(path, "");
        };
        StackPanel albireoPanel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.SharedFolder"), _sharedFolder, sharedBrowse),
                Hint(Lang.T("Settings.WithUniDOSROMsROM7AlbireoModule") +
                     Lang.T("Settings.NamesTooLongCPCAreShown83ALONGN1TXT")),
            },
        };

        void Enable()
        {
            xmemPanel.IsEnabled = _xmem.IsChecked == true;
            xmassPanel.IsEnabled = _xmass.IsChecked == true;
            hd20Panel.IsEnabled = _hd20.IsChecked == true;
            albireoPanel.IsEnabled = _albireo.IsChecked == true;
        }
        _xmem.IsCheckedChanged += (_, _) => Enable();
        _xmass.IsCheckedChanged += (_, _) => Enable();
        _hd20.IsCheckedChanged += (_, _) => Enable();
        _albireo.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return new StackPanel { Spacing = 4, Children = { _xmem, xmemPanel, _xmass, xmassPanel, _hd20, hd20Panel, _albireo, albireoPanel, _expansionMessage } };
    }

    /// <summary>M4 Board: "Carte réseau : [list]", the network cards of the PC.</summary>
    Control M4NetworkRow()
    {
        Grid g = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(28, 0, 0, 0) };
        TextBlock t = new() { Text = Lang.T("Settings.M4NetworkCard"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        _m4Network.Margin = new Thickness(0, 2);
        Grid.SetColumn(_m4Network, 1);
        g.Children.Add(t);
        g.Children.Add(_m4Network);
        return g;
    }

    /// <summary>The network cards of the PC that work; the one of the profile chosen (shown even when it is not there).</summary>
    void FillM4Networks()
    {
        List<string> names = [Lang.T("Settings.M4NetworkSystem")];
        _m4NetworkIds.Clear();
        _m4NetworkIds.Add("");
        foreach ((string id, string name) in M4Network.Interfaces())
        {
            _m4NetworkIds.Add(id);
            names.Add(name);
        }
        string chosen = _p.M4Network ?? "";
        if (chosen.Length > 0 && !_m4NetworkIds.Contains(chosen))
        {
            _m4NetworkIds.Add(chosen);
            names.Add(Lang.F("Settings.M4NetworkMissing", chosen));
        }
        _m4Network.ItemsSource = names;
        _m4Network.SelectedIndex = Math.Max(0, _m4NetworkIds.IndexOf(chosen));
    }

    /// <summary>Net4CPC: the network card of the PC that is its network, enabled with the check box.</summary>
    Control Net4CpcPanel()
    {
        Grid g = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(28, 0, 0, 0) };
        TextBlock t = new() { Text = Lang.T("Settings.M4NetworkCard"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        _net4cpcNetwork.Margin = new Thickness(0, 2);
        Grid.SetColumn(_net4cpcNetwork, 1);
        g.Children.Add(t);
        g.Children.Add(_net4cpcNetwork);
        StackPanel panel = new() { Spacing = 2, Children = { g, Hint(Lang.T("Settings.Net4CpcHint")) } };
        void Enable() => panel.IsEnabled = _net4cpc.IsChecked == true;
        _net4cpc.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return panel;
    }

    /// <summary>The network cards of the PC that work in a list (first line: that of the system), <paramref name="chosen"/> selected.</summary>
    static void FillNetworkCards(ComboBox box, List<string> ids, string chosen)
    {
        List<string> names = [Lang.T("Settings.M4NetworkSystem")];
        ids.Clear();
        ids.Add("");
        foreach ((string id, string name) in M4Network.Interfaces())
        {
            ids.Add(id);
            names.Add(name);
        }
        chosen ??= "";
        if (chosen.Length > 0 && !ids.Contains(chosen))
        {
            ids.Add(chosen);
            names.Add(Lang.F("Settings.M4NetworkMissing", chosen));
        }
        box.ItemsSource = names;
        box.SelectedIndex = Math.Max(0, ids.IndexOf(chosen));
    }

    /// <summary>USIfAC II: the folder of its USB key, enabled with the check box.</summary>
    Control UsifacPanel()
    {
        Button browse = new() { Content = "..." };
        browse.Click += async (_, _) =>
        {
            IStorageFolder start = await StorageProvider.TryGetFolderFromPathAsync(MachineProfile.DataFolder);
            IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Lang.T("Settings.UsifacFolderTitle"), SuggestedStartLocation = start });
            string path = folders.FirstOrDefault()?.LocalPath();
            if (path != null)
                _usifacFolder.Text = ShortData(path, "");
        };
        StackPanel panel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.UsifacUsbKey"), _usifacFolder, browse),
                Hint(Lang.T("Settings.UsifacHint")),
                UsifacModuleRows(),
            },
        };
        void Enable() => panel.IsEnabled = _usifac.IsChecked == true;
        _usifac.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return panel;
    }

    /// <summary>A line "label: control" of the panel of the USIfAC II.</summary>
    static Grid UsifacRow(string label, Control control)
    {
        Grid g = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(28, 0, 0, 0) };
        TextBlock t = new() { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        control.Margin = new Thickness(0, 2);
        Grid.SetColumn(control, 1);
        g.Children.Add(t);
        g.Children.Add(control);
        return g;
    }

    /// <summary>
    /// USIfAC II: the module of its serial port (none, WiFi, Bluetooth); for the WiFi the network card of the PC, for
    /// the Bluetooth its link (a serial port of the PC, a TCP connection to make or to wait for).
    /// </summary>
    Control UsifacModuleRows()
    {
        _usifacModule.ItemsSource = new[] { Lang.T("Settings.UsifacModuleNone"), Lang.T("Settings.UsifacModuleWifi"), Lang.T("Settings.UsifacModuleBluetooth") };
        _usifacModule.SelectedIndex = (int)_p.UsifacModule;
        _usifacLink.ItemsSource = new[] { Lang.T("Settings.UsifacLinkSerial"), Lang.T("Settings.UsifacLinkConnect"), Lang.T("Settings.UsifacLinkListen") };
        string target = (_p.UsifacBluetooth ?? "").Trim();
        int colon = target.LastIndexOf(':');
        bool tcp = colon >= 0 && int.TryParse(target[(colon + 1)..], out _);
        _usifacLink.SelectedIndex = !tcp ? 0 : colon == 0 ? 2 : 1;
        _usifacTarget.Text = tcp && colon == 0 ? target[1..] : target;
        Grid link = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        _usifacTarget.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(_usifacTarget, 1);
        link.Children.Add(_usifacLink);
        link.Children.Add(_usifacTarget);
        string[] ports = Hc05Bluetooth.SerialPorts();
        TextBlock portsHint = Hint(Lang.F("Settings.UsifacSerialPorts", ports.Length == 0 ? Lang.T("Settings.UsifacNoSerialPort") : string.Join(", ", ports)));
        Control wifiRow = UsifacRow(Lang.T("Settings.UsifacWifiCard"), _usifacWifi);
        Control btRow = UsifacRow(Lang.T("Settings.UsifacBluetoothLink"), link);
        TextBlock wifiHint = Hint(Lang.T("Settings.UsifacWifiHint"));
        TextBlock btHint = Hint(Lang.T("Settings.UsifacBluetoothHint"));
        void Update()
        {
            bool wifi = _usifacModule.SelectedIndex == 1, bt = _usifacModule.SelectedIndex == 2;
            wifiRow.IsVisible = wifiHint.IsVisible = wifi;
            btRow.IsVisible = btHint.IsVisible = bt;
            portsHint.IsVisible = bt && _usifacLink.SelectedIndex == 0;
            _usifacTarget.Watermark = _usifacLink.SelectedIndex switch
            {
                0 => ports.FirstOrDefault() ?? "COM3",
                1 => "192.168.1.10:6000",
                _ => "6000",
            };
        }
        _usifacModule.SelectionChanged += (_, _) => Update();
        _usifacLink.SelectionChanged += (_, _) => Update();
        Update();
        return new StackPanel
        {
            Spacing = 2,
            Children = { UsifacRow(Lang.T("Settings.UsifacModule"), _usifacModule), wifiRow, btRow, portsHint, wifiHint, btHint },
        };
    }

    /// <summary>The network cards of the PC for the WiFi of the USIfAC II (first: that of the system).</summary>
    void FillUsifacWifi()
    {
        List<string> names = [Lang.T("Settings.M4NetworkSystem")];
        _usifacWifiIds.Clear();
        _usifacWifiIds.Add("");
        foreach ((string id, string name) in M4Network.Interfaces())
        {
            _usifacWifiIds.Add(id);
            names.Add(name);
        }
        string chosen = _p.UsifacWifi == "*" ? "" : _p.UsifacWifi ?? "";
        if (chosen.Length > 0 && !_usifacWifiIds.Contains(chosen))
        {
            _usifacWifiIds.Add(chosen);
            names.Add(Lang.F("Settings.M4NetworkMissing", chosen));
        }
        _usifacWifi.ItemsSource = names;
        _usifacWifi.SelectedIndex = Math.Max(0, _usifacWifiIds.IndexOf(chosen));
    }

    /// <summary>M4 Board: the folder of its micro SD card, enabled with the check box.</summary>
    Control M4Panel()
    {
        Button browse = new() { Content = "..." };
        browse.Click += async (_, _) =>
        {
            IStorageFolder start = await StorageProvider.TryGetFolderFromPathAsync(MachineProfile.DataFolder);
            IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Lang.T("Settings.M4FolderTitle"), SuggestedStartLocation = start });
            string path = folders.FirstOrDefault()?.LocalPath();
            if (path != null)
                _m4Folder.Text = ShortData(path, "");
        };
        StackPanel panel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.M4SDCard"), _m4Folder, browse),
                M4NetworkRow(),
                Hint(Lang.T("Settings.M4Hint")),
            },
        };
        void Enable() => panel.IsEnabled = _m4.IsChecked == true;
        _m4.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return panel;
    }

    /// <summary>A name alone for a file of the folder of the settings ("X-Mem", "X-Mass", the shared folder), otherwise the full path.</summary>
    static string ShortData(string path, string subFolder)
    {
        string folder = Path.GetFullPath(Path.Combine(MachineProfile.DataFolder, subFolder));
        string parent = Path.GetDirectoryName(Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar));
        return string.Equals(parent, folder.TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal) ? Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)) : path;
    }

    async Task<string> PickDataFile(string title, string subFolder, FilePickerFileType type)
    {
        string folder = Path.Combine(MachineProfile.DataFolder, subFolder);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
        }
        IStorageFolder start = await StorageProvider.TryGetFolderFromPathAsync(folder);
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter = new[] { type, FilePickerFileTypes.All },
        });
        return files.FirstOrDefault()?.LocalPath();
    }

    /// <summary>Where to create a file: the save dialog, opened on the name of the field.</summary>
    async Task<string> PickNewDataFile(string title, string subFolder, string current, string extension, string typeName)
    {
        string full = MachineProfile.ResolveData(current, subFolder) ?? Path.Combine(MachineProfile.DataFolder, subFolder, "New" + extension);
        string folder = Path.GetDirectoryName(full);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
        }
        IStorageFolder start = await StorageProvider.TryGetFolderFromPathAsync(folder);
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedStartLocation = start,
            SuggestedFileName = Path.GetFileName(full),
            DefaultExtension = extension.TrimStart('.'),
            ShowOverwritePrompt = true,
            FileTypeChoices = new[] { new FilePickerFileType(typeName) { Patterns = new[] { "*" + extension } } },
        });
        return file?.LocalPath();
    }

    void ShowExpansionMessage(string text)
    {
        _expansionMessage.Text = text;
        _expansionMessage.IsVisible = !string.IsNullOrEmpty(text);
    }

    /// <summary>TEmulator::CreateNewXMEMROM: a blank flash (512 Ko at &amp;FF).</summary>
    async Task CreateXMem()
    {
        string path = await PickNewDataFile(Lang.T("Settings.CreateXMemFile"), "X-Mem", _xmemFile.Text, ".xmem", "X-Mem (*.xmem)");
        if (path == null)
            return;
        try
        {
            byte[] data = new byte[CapriceForever.Core.Native.XMEM_ROM_SIZE];
            Array.Fill(data, (byte)0xFF);
            await File.WriteAllBytesAsync(path, data);
            _xmemFile.Text = ShortData(path, "X-Mem");
            _xmem.IsChecked = true;
            ShowExpansionMessage(Lang.F("Settings.BlankXMemCreated", path));
        }
        catch (Exception ex)
        {
            ShowExpansionMessage(Lang.F("Settings.CannotCreate", path, ex.Message));
        }
    }

    /// <summary>A new disk image for the X-Mass, 128 or 512 Mo, formatted FAT32.</summary>
    async Task CreateXMass()
    {
        bool big = _xmass512.IsChecked == true;
        string path = await PickNewDataFile(Lang.F("Settings.CreateXMassImageMB", (big ? "512" : "128")), "X-Mass", _xmassFile.Text, ".xmass", "X-Mass (*.xmass)");
        if (path == null)
            return;
        try
        {
            ShowExpansionMessage(Lang.T("Settings.CreatingImage"));
            await Task.Run(() => XMassImage.Create(path, big));
            _xmassFile.Text = ShortData(path, "X-Mass");
            _xmass.IsChecked = true;
            ShowExpansionMessage(Lang.F("Settings.MBImageCreatedFAT32", (big ? "512" : "128"), path));
        }
        catch (Exception ex)
        {
            ShowExpansionMessage(Lang.F("Settings.CannotCreate", path, ex.Message));
        }
    }

    /// <summary>A new image for the HD20: the whole disc (21 MB), its sectors at &amp;E5 (empty CP/M drives).</summary>
    async Task CreateHd20()
    {
        string path = await PickNewDataFile(Lang.T("Settings.CreateHd20"), "HD20", _hd20File.Text, ".img", "HD20 (*.img)");
        if (path == null)
            return;
        try
        {
            ShowExpansionMessage(Lang.T("Settings.CreatingImage"));
            await Task.Run(() => Hd20Drive.Create(path));
            _hd20File.Text = ShortData(path, "HD20");
            _hd20.IsChecked = true;
            ShowExpansionMessage(Lang.F("Settings.Hd20Created", path));
        }
        catch (Exception ex)
        {
            ShowExpansionMessage(Lang.F("Settings.CannotCreate", path, ex.Message));
        }
    }

    static Control Dock(Control c, Avalonia.Controls.Dock d)
    {
        DockPanel.SetDock(c, d);
        return c;
    }

    static TextBlock Section(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new Thickness(0, 10, 0, 2) };

    static void AddRow(Grid g, int row, string label, Control c)
    {
        TextBlock t = new() { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        Grid.SetRow(t, row);
        Grid.SetRow(c, row);
        Grid.SetColumn(c, 1);
        c.Margin = new Thickness(0, 2);
        g.Children.Add(t);
        g.Children.Add(c);
    }

    void AddRomRow(Grid g, int row, string label, TextBox box, string defaultName, bool cartridge = false, Func<string> defaultFor = null,
        (string Name, string Label)[] builtIns = null)
    {
        g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        TextBlock t = new() { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        Button browse = new() { Content = "...", Margin = new Thickness(4, 2, 0, 2) };
        Button empty = new() { Content = Lang.T("Settings.Empty"), Margin = new Thickness(4, 2, 0, 2) };
        Button def = new() { Content = Lang.T("Preferences.Default"), Margin = new Thickness(4, 2, 0, 2), IsVisible = defaultName != null };
        browse.Click += async (_, _) =>
        {
            string name = await PickRom(cartridge);
            if (name != null)
                box.Text = name;
        };
        empty.Click += (_, _) => box.Text = cartridge ? "None" : MachineProfile.EmptyRom;
        def.Click += (_, _) => box.Text = defaultFor?.Invoke() ?? defaultName;
        if (cartridge)
            builtIns = Cartridge.BuiltInNames.Select(n => (n, Cartridge.BuiltInLabel(n))).ToArray();
        if (builtIns != null)
        {
            // the system cartridges or the ROMs built into the emulator
            MenuFlyout flyout = new();
            foreach ((string name, string itemLabel) in builtIns)
            {
                MenuItem item = new() { Header = $"{itemLabel}  —  {name}" };
                item.Click += (_, _) => box.Text = name;
                flyout.Items.Add(item);
            }
            Button builtIn = new() { Content = Lang.T("Settings.Built"), Margin = new Thickness(4, 2, 0, 2), Flyout = flyout };
            Grid.SetRow(builtIn, row);
            Grid.SetColumn(builtIn, 5);
            g.Children.Add(builtIn);
        }
        box.Margin = new Thickness(0, 2);
        Grid.SetRow(t, row);
        Grid.SetRow(box, row);
        Grid.SetRow(browse, row);
        Grid.SetRow(empty, row);
        Grid.SetRow(def, row);
        Grid.SetColumn(box, 1);
        Grid.SetColumn(browse, 2);
        Grid.SetColumn(empty, 3);
        Grid.SetColumn(def, 4);
        g.Children.Add(t);
        g.Children.Add(box);
        g.Children.Add(browse);
        g.Children.Add(empty);
        g.Children.Add(def);
    }

    static bool IsEmptyRom(string text) => string.IsNullOrWhiteSpace(text) || text.Trim().Equals(MachineProfile.EmptyRom, StringComparison.OrdinalIgnoreCase);

    /// <summary>A ROM of the list: the built-in one <paramref name="builtIn"/>, or a file whose name starts with one of <paramref name="files"/>.</summary>
    static bool IsRom(string text, string builtIn, params string[] files) => !string.IsNullOrWhiteSpace(text)
        && (text.Trim().Equals(builtIn, StringComparison.OrdinalIgnoreCase)
            || files.Any(f => Path.GetFileNameWithoutExtension(text.Trim()).StartsWith(f, StringComparison.OrdinalIgnoreCase)));

    static bool IsM4RomName(string text) => IsRom(text, MachineProfile.DefaultM4, "M4");

    static bool IsUsifacRomName(string text) => IsRom(text, MachineProfile.DefaultUsifac, "USIFAC");

    static bool IsSiliconDiscRomName(string text) => IsRom(text, MachineProfile.DefaultSiliconDisc, "SILICON", "SDISC");

    /// <summary>
    /// M4 Board checked: its built-in ROM in the upper ROM 6 (in place of the one there), unless an M4 ROM is already
    /// in the list; unchecked: the M4 ROMs taken out of the list (alone, the ROM makes the CPC restart again and again).
    /// </summary>
    public string UpperRomForTest(int i) => _upper[i].Text;
    public CheckBox SiliconDiscForTest => _silicon;

    void UpdateM4Rom(bool plugged)
    {
        if (plugged)
        {
            if (!_upper.Any(b => IsM4RomName(b?.Text)) && _upper[6] != null)
                _upper[6].Text = MachineProfile.DefaultM4;
        }
        else
            foreach (TextBox b in _upper)
                if (b != null && IsM4RomName(b.Text))
                    b.Text = MachineProfile.EmptyRom;
    }

    /// <summary>
    /// USIfAC II checked: its built-in ROM in the upper ROM 5 (in place of the one there), unless a USIfAC ROM is
    /// already in the list; unchecked: the USIfAC ROMs taken out of the list.
    /// </summary>
    public CheckBox UsifacForTest => _usifac;
    public CheckBox Net4CpcForTest => _net4cpc;

    public ComboBox UsifacModuleForTest => _usifacModule;

    void UpdateUsifacRom(bool plugged)
    {
        if (plugged)
        {
            if (!_upper.Any(b => IsUsifacRomName(b?.Text)) && _upper[5] != null)
                _upper[5].Text = MachineProfile.DefaultUsifac;
        }
        else
            foreach (TextBox b in _upper)
                if (b != null && IsUsifacRomName(b.Text))
                    b.Text = MachineProfile.EmptyRom;
    }

    /// <summary>
    /// Silicon Disc checked: its built-in ROM in the first free upper ROM (1 to 15, not 7) if it is not there yet;
    /// unchecked: taken out of the list.
    /// </summary>
    void UpdateSiliconDiscRom(bool plugged)
    {
        if (plugged)
        {
            if (_upper.Any(b => IsSiliconDiscRomName(b?.Text)))
                return;
            for (int i = 1; i < _upper.Length; i++)
                if (i != 7 && _upper[i] != null && IsEmptyRom(_upper[i].Text))
                {
                    _upper[i].Text = MachineProfile.DefaultSiliconDisc;
                    return;
                }
        }
        else
            foreach (TextBox b in _upper)
                if (b != null && IsSiliconDiscRomName(b.Text))
                    b.Text = MachineProfile.EmptyRom;
    }

    /// <summary>
    /// Speech dk'tronics checked: its built-in ROM put in the first free upper ROM (1 to 15, not 7) if it is not
    /// there yet; unchecked: removed from the list (the built-in one, or a DKSPEECH file).
    /// </summary>
    void UpdateDkSpeechRom(bool plugged)
    {
        static bool IsDkRom(string text) => !string.IsNullOrWhiteSpace(text)
            && (text.Trim().Equals(MachineProfile.DefaultDkSpeech, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileNameWithoutExtension(text.Trim()).StartsWith("DKSPEECH", StringComparison.OrdinalIgnoreCase));
        if (plugged)
        {
            if (_upper.Any(b => IsDkRom(b?.Text)))
                return;
            for (int i = 1; i < _upper.Length; i++)
            {
                if (i == 7 || _upper[i] == null)
                    continue;
                string t = _upper[i].Text?.Trim();
                if (string.IsNullOrEmpty(t) || t.Equals(MachineProfile.EmptyRom, StringComparison.OrdinalIgnoreCase))
                {
                    _upper[i].Text = MachineProfile.DefaultDkSpeech;
                    return;
                }
            }
        }
        else
            foreach (TextBox b in _upper)
                if (b != null && IsDkRom(b.Text))
                    b.Text = MachineProfile.EmptyRom;
    }

    async Task<string> PickRom(bool cartridge)
    {
        IStorageFolder start = _romsDir != null ? await StorageProvider.TryGetFolderFromPathAsync(_romsDir) : null;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = cartridge ? Lang.T("Settings.ChooseCartridge") : Lang.T("Settings.ChooseROM"),
            SuggestedStartLocation = start,
            FileTypeFilter = cartridge
                ? new[] { new FilePickerFileType(Lang.T("Settings.CartridgesCpr")) { Patterns = new[] { "*.cpr", "*.xpr", "*.cro", "*.CPR", "*.XPR", "*.CRO" } }, FilePickerFileTypes.All }
                : new[] { new FilePickerFileType("ROMs (*.rom, *.bin)") { Patterns = new[] { "*.rom", "*.ROM", "*.bin", "*.BIN" } }, FilePickerFileTypes.All },
        });
        string path = files.FirstOrDefault()?.LocalPath();
        if (path == null)
            return null;
        // name relative to the ROMs folder when possible (like the original .ini files)
        if (_romsDir != null)
        {
            string rel = Path.GetRelativePath(_romsDir, path);
            if (!rel.StartsWith("..") && !Path.IsPathRooted(rel))
                return rel;
        }
        return path;
    }

    void Accept()
    {
        _p.Device = Math.Max(0, _device.SelectedIndex);
        _p.Brand = MachineProfile.Brands[Math.Max(0, _brand.SelectedIndex)];
        _p.CRTCType = Math.Max(0, _crtc.SelectedIndex);
        _p.FloppyDrive = _floppy.IsChecked == true;
        _p.FastFDC = _fastFdc.IsChecked == true;
        _p.Memory64k = _mem64.IsChecked == true;
        _p.Memory256k = _mem256.IsChecked == true;
        _p.SiliconDisc256k = _silicon.IsChecked == true;
        _p.Memory4M = _mem4m.IsChecked == true;
        _p.Multiface2 = _mf2.IsChecked == true;
        _p.Hacker = _hacker.IsChecked == true;
        _p.M4Board = _m4.IsChecked == true;
        _p.M4Folder = Clean(_m4Folder.Text, MachineProfile.DefaultM4Folder);
        _p.Usifac = _usifac.IsChecked == true;
        _p.UsifacFolder = Clean(_usifacFolder.Text, MachineProfile.DefaultUsifacFolder);
        _p.UsifacModule = (UsifacModuleKind)Math.Max(0, _usifacModule.SelectedIndex);
        _p.UsifacWifi = _usifacWifi.SelectedIndex > 0 && _usifacWifi.SelectedIndex < _usifacWifiIds.Count ? _usifacWifiIds[_usifacWifi.SelectedIndex] : "";
        string target = (_usifacTarget.Text ?? "").Trim();
        _p.UsifacBluetooth = target.Length == 0 ? "" : _usifacLink.SelectedIndex == 2 ? ":" + target.TrimStart(':') : target;
        _p.M4Network = _m4Network.SelectedIndex > 0 && _m4Network.SelectedIndex < _m4NetworkIds.Count ? _m4NetworkIds[_m4Network.SelectedIndex] : "";
        _p.Net4Cpc = _net4cpc.IsChecked == true;
        _p.Net4CpcNetwork = _net4cpcNetwork.SelectedIndex > 0 && _net4cpcNetwork.SelectedIndex < _net4cpcNetworkIds.Count
            ? _net4cpcNetworkIds[_net4cpcNetwork.SelectedIndex] : "";
        _p.RewindSeconds = (int)Math.Clamp(_rewindSeconds.Value ?? MachineProfile.DefaultRewindSeconds, 0, MachineProfile.MaxRewindSeconds);
        _p.RewindKey = _rewindKey.KeyName;
        _p.ForwardKey = _forwardKey.KeyName;
        _p.PauseKey = _pauseKey.KeyName;
        string hackerRom = Clean(_hackerRom.Text, MachineProfile.EmptyRom);
        _p.HackerROM = hackerRom == MachineProfile.EmptyRom ? "" : hackerRom;
        string mf2Rom = Clean(_mf2Rom.Text, MachineProfile.DefaultMultiface2);
        _p.Multiface2ROM = mf2Rom == MachineProfile.DefaultMultiface2 || mf2Rom == MachineProfile.EmptyRom ? "" : mf2Rom;
        _p.TechniMusique = _tmpi.IsChecked == true;
        _p.PlayCity = _playCity.IsChecked == true;
        _p.Digiblaster = _digiblaster.IsChecked == true;
        _p.Speech = _speechSsa1.IsChecked == true ? SpeechSynthesizer.Ssa1
            : _speechDk.IsChecked == true ? SpeechSynthesizer.DkTronics : SpeechSynthesizer.None;
        _p.XMem = _xmem.IsChecked == true;
        _p.XMemFile = Clean(_xmemFile.Text, MachineProfile.DefaultXMemFile);
        _p.XMemSST = _xmemSST.IsChecked == true;
        _p.XMemBoot = _xmemBoot.IsChecked == true;
        SaveCyboard();
        SaveSymbiface2();
        SaveRsf3();
        _p.XMass = _xmass.IsChecked == true;
        _p.XMassFile = Clean(_xmassFile.Text, MachineProfile.DefaultXMassFile);
        _p.Hd20 = _hd20.IsChecked == true;
        _p.Hd20File = Clean(_hd20File.Text, MachineProfile.DefaultHd20File);
        _p.Albireo = _albireo.IsChecked == true;
        _p.SharedFolder = Clean(_sharedFolder.Text, MachineProfile.DefaultSharedFolder);
        _p.LowerROM = Clean(_lower.Text, MachineProfile.DefaultOS);
        _p.CartridgeFilename = Clean(_cartridge.Text, "None");
        if (_p.IsPlus && _p.CartridgeFilename == "None")
            _p.CartridgeFilename = Cartridge.BuiltInFor(_p.Device);
        if (_p.UpperROMs == null || _p.UpperROMs.Length < _upper.Length)
        {
            string[] all = Enumerable.Repeat(MachineProfile.EmptyRom, _upper.Length).ToArray();
            _p.UpperROMs?.CopyTo(all, 0);
            _p.UpperROMs = all;
        }
        for (int i = 0; i < _upper.Length; i++)
            _p.UpperROMs[i] = Clean(_upper[i].Text, MachineProfile.EmptyRom);
        if (!_p.Name.EndsWith("*") && _p.FilePath == null)
            _p.Name += " *";
        Result = _p;
        Close();
    }

    static string Clean(string s, string def) => string.IsNullOrWhiteSpace(s) ? def : s.Trim();
}
