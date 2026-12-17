// Machine settings (port of the "Emulator" and "ROMs" parts of TFormEmulatorSettings).
using System;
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

public sealed class SettingsWindow : Window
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
            "3 : Amstrad AMS40489 (ASIC des CPC+)",
            "4 : Amstrad AMS40226 (pré-ASIC)",
        },
        MinWidth = 220,
    };
    readonly CheckBox _floppy = new() { Content = "Lecteur de disquette (contrôleur FDC)" };
    readonly CheckBox _fastFdc = new() { Content = "Disquette rapide (sans attente du lecteur)" };
    readonly CheckBox _mem64 = new() { Content = "Extension 64 Ko (128 Ko au total, intégrée au 6128)" };
    readonly CheckBox _mem256 = new() { Content = "Extension 256 Ko" };
    readonly CheckBox _silicon = new() { Content = "Silicon Disc 256 Ko" };
    readonly CheckBox _mem4m = new() { Content = "Extension 4 Mo" };
    readonly CheckBox _mf2 = new() { Content = "Multiface 2 (bouton STOP : F10)" };
    readonly TextBox _mf2Rom = new() { MinWidth = 260 };
    readonly CheckBox _tmpi = new() { Content = "Techni-Musique : synthétiseur vocal TMPI" };
    readonly CheckBox _playCity = new() { Content = "PlayCity (2 puces sonores AY supplémentaires, stéréo)" };
    readonly CheckBox _digiblaster = new() { Content = "Digiblaster (son numérique 8 bits sur le port imprimante)" };
    readonly TextBox _lower = new() { MinWidth = 260 };
    readonly TextBox _cartridge = new() { MinWidth = 260 };
    readonly TextBox[] _upper = new TextBox[CapriceForever.Core.Native.NB_UPPER_ROMS];      // 32 upper ROMs, as the engine

    public MachineProfile Result { get; private set; }

    public SettingsWindow(MachineProfile profile, string romsDirectory)
    {
        _p = profile.Clone();
        _romsDir = romsDirectory;
        Title = "Réglages de la machine — " + profile.Name;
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
        _tmpi.IsChecked = _p.TechniMusique;
        _playCity.IsChecked = _p.PlayCity;
        _digiblaster.IsChecked = _p.Digiblaster;
        _lower.Text = _p.LowerROM;
        _cartridge.Text = _p.CartridgeFilename;

        var machine = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), Margin = new Thickness(0, 4, 0, 0) };
        AddRow(machine, 0, "Modèle", _device);
        AddRow(machine, 1, "Marque (écran de démarrage)", _brand);
        AddRow(machine, 2, "Type de CRTC", _crtc);

        var cart = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto") };
        AddRomRow(cart, 0, "Cartouche", _cartridge, Cartridge.BuiltInUK, cartridge: true,
            defaultFor: () => Cartridge.BuiltInFor(Math.Max(0, _device.SelectedIndex)));
        // another model: its built-in system cartridge (when one was chosen, not a game)
        _device.SelectionChanged += (_, _) =>
        {
            if (Cartridge.IsBuiltIn(_cartridge.Text) && _device.SelectedIndex >= Core.Native.PLUS_MODEL_464_UK)
                _cartridge.Text = Cartridge.BuiltInFor(_device.SelectedIndex);
        };

        var mf2 = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
        AddRomRow(mf2, 0, "ROM du Multiface 2", _mf2Rom, MachineProfile.DefaultMultiface2);

        var roms = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
        AddRomRow(roms, 0, "ROM basse (système)", _lower, MachineProfile.DefaultOS);
        for (int i = 0; i < _upper.Length; i++)
        {
            _upper[i] = new TextBox { Text = _p.UpperROMs != null && i < _p.UpperROMs.Length ? _p.UpperROMs[i] : MachineProfile.EmptyRom };
            string def = i == 0 ? MachineProfile.DefaultBASIC : i == 7 ? MachineProfile.DefaultAMSDOS : null;
            AddRomRow(roms, i + 1, $"ROM haute {i}", _upper[i], def);
        }

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Annuler", IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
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
                            Section("Machine"), machine,
                            Section("Disquettes"), _floppy, _fastFdc,
                            Section("Mémoire"), _mem64, _mem256, _silicon, _mem4m,
                            Section("Périphériques"), _mf2, mf2, _tmpi, _playCity, _digiblaster,
                            Section("CPC+ (464 Plus, 6128 Plus)"),
                            new TextBlock
                            {
                                Text = "Sur un CPC+, le système (OS, BASIC, AMSDOS) est dans la cartouche. « Défaut » = cartouche système intégrée de la langue du modèle ; « Intégrée » = choix parmi les cartouches système intégrées (français, anglais, espagnol). Choisissez le CRTC 3 (ASIC).",
                                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                            },
                            cart,
                            Section("ROMs"),
                            new TextBlock
                            {
                                Text = "« Default ... » = ROM standard du modèle, « Empty » = emplacement vide. Les fichiers sont cherchés dans le dossier des ROMs.",
                                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                            },
                            roms,
                        },
                    },
                },
            },
        };
    }

    static Control Dock(Control c, Avalonia.Controls.Dock d) { DockPanel.SetDock(c, d); return c; }

    static TextBlock Section(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new Thickness(0, 10, 0, 2) };

    static void AddRow(Grid g, int row, string label, Control c)
    {
        var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        Grid.SetRow(t, row);
        Grid.SetRow(c, row);
        Grid.SetColumn(c, 1);
        c.Margin = new Thickness(0, 2);
        g.Children.Add(t);
        g.Children.Add(c);
    }

    void AddRomRow(Grid g, int row, string label, TextBox box, string defaultName, bool cartridge = false, Func<string> defaultFor = null)
    {
        g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        var browse = new Button { Content = "...", Margin = new Thickness(4, 2, 0, 2) };
        var empty = new Button { Content = "Vide", Margin = new Thickness(4, 2, 0, 2) };
        var def = new Button { Content = "Défaut", Margin = new Thickness(4, 2, 0, 2), IsVisible = defaultName != null };
        browse.Click += async (_, _) =>
        {
            var name = await PickRom(cartridge);
            if (name != null) box.Text = name;
        };
        empty.Click += (_, _) => box.Text = cartridge ? "None" : MachineProfile.EmptyRom;
        def.Click += (_, _) => box.Text = defaultFor?.Invoke() ?? defaultName;
        if (cartridge)
        {
            // the system cartridges built into the emulator
            var flyout = new MenuFlyout();
            foreach (var name in Cartridge.BuiltInNames)
            {
                var item = new MenuItem { Header = $"{Cartridge.BuiltInLabel(name)}  —  {name}" };
                item.Click += (_, _) => box.Text = name;
                flyout.Items.Add(item);
            }
            var builtIn = new Button { Content = "Intégrée ▾", Margin = new Thickness(4, 2, 0, 2), Flyout = flyout };
            Grid.SetRow(builtIn, row);
            Grid.SetColumn(builtIn, 5);
            g.Children.Add(builtIn);
        }
        box.Margin = new Thickness(0, 2);
        Grid.SetRow(t, row); Grid.SetRow(box, row); Grid.SetRow(browse, row); Grid.SetRow(empty, row); Grid.SetRow(def, row);
        Grid.SetColumn(box, 1); Grid.SetColumn(browse, 2); Grid.SetColumn(empty, 3); Grid.SetColumn(def, 4);
        g.Children.Add(t); g.Children.Add(box); g.Children.Add(browse); g.Children.Add(empty); g.Children.Add(def);
    }

    async Task<string> PickRom(bool cartridge)
    {
        var start = _romsDir != null ? await StorageProvider.TryGetFolderFromPathAsync(_romsDir) : null;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = cartridge ? "Choisir une cartouche" : "Choisir une ROM",
            SuggestedStartLocation = start,
            FileTypeFilter = cartridge
                ? new[] { new FilePickerFileType("Cartouches (*.cpr)") { Patterns = new[] { "*.cpr", "*.CPR" } }, FilePickerFileTypes.All }
                : new[] { new FilePickerFileType("ROMs (*.rom, *.bin)") { Patterns = new[] { "*.rom", "*.ROM", "*.bin", "*.BIN" } }, FilePickerFileTypes.All },
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return null;
        // name relative to the ROMs folder when possible (like the original .ini files)
        if (_romsDir != null)
        {
            string rel = Path.GetRelativePath(_romsDir, path);
            if (!rel.StartsWith("..") && !Path.IsPathRooted(rel)) return rel;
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
        string mf2Rom = Clean(_mf2Rom.Text, MachineProfile.DefaultMultiface2);
        _p.Multiface2ROM = mf2Rom == MachineProfile.DefaultMultiface2 || mf2Rom == MachineProfile.EmptyRom ? "" : mf2Rom;
        _p.TechniMusique = _tmpi.IsChecked == true;
        _p.PlayCity = _playCity.IsChecked == true;
        _p.Digiblaster = _digiblaster.IsChecked == true;
        _p.LowerROM = Clean(_lower.Text, MachineProfile.DefaultOS);
        _p.CartridgeFilename = Clean(_cartridge.Text, "None");
        if (_p.IsPlus && _p.CartridgeFilename == "None") _p.CartridgeFilename = Cartridge.BuiltInFor(_p.Device);
        if (_p.UpperROMs == null || _p.UpperROMs.Length < _upper.Length)
        {
            var all = Enumerable.Repeat(MachineProfile.EmptyRom, _upper.Length).ToArray();
            _p.UpperROMs?.CopyTo(all, 0);
            _p.UpperROMs = all;
        }
        for (int i = 0; i < _upper.Length; i++) _p.UpperROMs[i] = Clean(_upper[i].Text, MachineProfile.EmptyRom);
        if (!_p.Name.EndsWith("*") && _p.FilePath == null) _p.Name += " *";
        Result = _p;
        Close();
    }

    static string Clean(string s, string def) => string.IsNullOrWhiteSpace(s) ? def : s.Trim();
}
