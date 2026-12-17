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
    // speech synthesizers with the SP0256: only one of the two (checking one unchecks the other)
    readonly CheckBox _speechDk = new() { Content = "Speech dk'tronics : synthétiseur vocal SP0256 (port &FBFE)" };
    readonly CheckBox _speechSsa1 = new() { Content = "Speech Amstrad SSA-1 : synthétiseur vocal SP0256 (port &FBEE)" };
    // X-Mem, X-Mass, Albireo (TFormEmulatorSettings of the original)
    readonly CheckBox _xmem = new() { Content = "X-Mem : 512 Ko de flash (ROMs 0 à 31, sauf la 7) + 512 Ko de RAM" };
    readonly TextBox _xmemFile = new() { MinWidth = 260 };
    readonly RadioButton _xmemWinbond = new() { Content = "Winbond", GroupName = "xmemchip" };
    readonly RadioButton _xmemSST = new() { Content = "SST", GroupName = "xmemchip" };
    readonly CheckBox _xmemBoot = new() { Content = "Démarrer sur la X-Mem (système en page 7 et BASIC en page 0 de la flash)" };
    readonly CheckBox _xmass = new() { Content = "X-Mass : interface IDE avec un disque de 128 ou 512 Mo (fichier image)" };
    readonly TextBox _xmassFile = new() { MinWidth = 260 };
    readonly RadioButton _xmass128 = new() { Content = "128M", GroupName = "xmasssize" };
    readonly RadioButton _xmass512 = new() { Content = "512M", GroupName = "xmasssize" };
    readonly CheckBox _albireo = new() { Content = "Albireo : carte microSD = dossier du PC (UniDOS et son module Albireo)" };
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
        _speechDk.IsChecked = _p.Speech == SpeechSynthesizer.DkTronics;
        _speechSsa1.IsChecked = _p.Speech == SpeechSynthesizer.Ssa1;
        _speechDk.IsCheckedChanged += (_, _) =>
        {
            if (_speechDk.IsChecked == true) _speechSsa1.IsChecked = false;
            UpdateDkSpeechRom(_speechDk.IsChecked == true);
        };
        _speechSsa1.IsCheckedChanged += (_, _) => { if (_speechSsa1.IsChecked == true) _speechDk.IsChecked = false; };
        _xmem.IsChecked = _p.XMem;
        _xmemFile.Text = _p.XMemFile;
        _xmemSST.IsChecked = _p.XMemSST;
        _xmemWinbond.IsChecked = !_p.XMemSST;
        _xmemBoot.IsChecked = _p.XMemBoot;
        _xmass.IsChecked = _p.XMass;
        _xmassFile.Text = _p.XMassFile;
        bool big = true;
        try { var path = _p.XMassPath; if (File.Exists(path)) big = new FileInfo(path).Length > XMassImage.Size128; } catch { }
        _xmass512.IsChecked = big;
        _xmass128.IsChecked = !big;
        _albireo.IsChecked = _p.Albireo;
        _sharedFolder.Text = _p.SharedFolder;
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

        var roms = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto") };
        AddRomRow(roms, 0, "ROM basse (système)", _lower, MachineProfile.DefaultOS);
        for (int i = 0; i < _upper.Length; i++)
        {
            _upper[i] = new TextBox { Text = _p.UpperROMs != null && i < _p.UpperROMs.Length ? _p.UpperROMs[i] : MachineProfile.EmptyRom };
            string def = i == 0 ? MachineProfile.DefaultBASIC : i == 7 ? MachineProfile.DefaultAMSDOS : null;
            AddRomRow(roms, i + 1, $"ROM haute {i}", _upper[i], def, builtIns: MachineProfile.BuiltInUpperRoms);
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
                            Section("Périphériques"), _mf2, mf2, _tmpi, _speechDk, _speechSsa1, _playCity, _digiblaster,
                            Section("Stockage (X-Mem, X-Mass, Albireo)"),
                            ExpansionsPanel(),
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
                                Text = "« Default ... » = ROM standard du modèle, « Empty » = emplacement vide, « Intégrée » = ROMs intégrées à l'émulateur (BASIC, AMSDOS, Silicon Disc, Speech dk'tronics : placée d'office quand Speech dk'tronics est coché). Les fichiers sont cherchés dans le dossier des ROMs.",
                                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                            },
                            roms,
                        },
                    },
                },
            },
        };
    }

    // ------------------------------------------------------------------ X-Mem, X-Mass, Albireo
    static TextBlock Hint(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8, Margin = new Thickness(28, 0, 0, 4) };

    /// <summary>A line "label [file] [...] [Créer]" under a check box, enabled with it.</summary>
    Control FileRow(string label, TextBox box, params Button[] buttons)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*" + string.Concat(Enumerable.Repeat(",Auto", buttons.Length))), Margin = new Thickness(28, 0, 0, 0) };
        var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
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
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(28, 0, 0, 0) };
        p.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        foreach (var r in radios) p.Children.Add(r);
        return p;
    }

    Control ExpansionsPanel()
    {
        // X-Mem
        var xmemBrowse = new Button { Content = "..." };
        var xmemCreate = new Button { Content = "Créer" };
        xmemBrowse.Click += async (_, _) =>
        {
            var path = await PickDataFile("Fichier de la X-Mem", "X-Mem", new FilePickerFileType("X-Mem (*.xmem)") { Patterns = new[] { "*.xmem", "*.XMEM" } });
            if (path != null) _xmemFile.Text = ShortData(path, "X-Mem");
        };
        xmemCreate.Click += async (_, _) => await CreateXMem();
        var xmemPanel = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                FileRow("Fichier", _xmemFile, xmemBrowse, xmemCreate),
                Radios("Puce flash :", _xmemWinbond, _xmemSST),
                Hint("Winbond et SST sont les deux fabricants de la puce flash montée sur les X-Mem : les logiciels qui écrivent " +
                     "dans la flash ne la programment pas de la même façon. Choisissez celle de la carte imitée (Winbond si vous ne " +
                     "savez pas). La flash est réenregistrée dans le fichier quand le CPC la modifie. « Créer » fait une flash vierge."),
                new Border { Margin = new Thickness(28, 0, 0, 0), Child = _xmemBoot },
            },
        };

        // X-Mass
        var xmassBrowse = new Button { Content = "..." };
        var xmassCreate = new Button { Content = "Créer" };
        xmassBrowse.Click += async (_, _) =>
        {
            var path = await PickDataFile("Image de la X-Mass", "X-Mass", new FilePickerFileType("X-Mass (*.xmass, *.img)") { Patterns = new[] { "*.xmass", "*.XMASS", "*.img", "*.IMG" } });
            if (path != null) _xmassFile.Text = ShortData(path, "X-Mass");
        };
        xmassCreate.Click += async (_, _) => await CreateXMass();
        var xmassPanel = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                FileRow("Image", _xmassFile, xmassBrowse, xmassCreate),
                Radios("Taille de l'image à créer :", _xmass128, _xmass512),
                Hint("« Créer » fait une nouvelle image de la taille choisie, déjà formatée en FAT32 (comme une carte formatée sur un PC). " +
                     "Il faut sur le CPC un logiciel pour la X-Mass, par exemple UniDOS avec son module FatFs."),
            },
        };

        // Albireo
        var sharedBrowse = new Button { Content = "..." };
        sharedBrowse.Click += async (_, _) =>
        {
            var start = await StorageProvider.TryGetFolderFromPathAsync(MachineProfile.DataFolder);
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Dossier partagé avec l'Albireo", SuggestedStartLocation = start });
            var path = folders.FirstOrDefault()?.TryGetLocalPath();
            if (path != null) _sharedFolder.Text = ShortData(path, "");
        };
        var albireoPanel = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                FileRow("Dossier partagé", _sharedFolder, sharedBrowse),
                Hint("Avec les ROMs UniDOS (ROM 7) et son module Albireo, le dossier est le lecteur SD: du CPC : LOAD\"SD:\" puis CAT. " +
                     "Les noms trop longs pour le CPC lui sont présentés en 8.3 (UNNOMD~1.TXT)."),
            },
        };

        void Enable()
        {
            xmemPanel.IsEnabled = _xmem.IsChecked == true;
            xmassPanel.IsEnabled = _xmass.IsChecked == true;
            albireoPanel.IsEnabled = _albireo.IsChecked == true;
        }
        _xmem.IsCheckedChanged += (_, _) => Enable();
        _xmass.IsCheckedChanged += (_, _) => Enable();
        _albireo.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return new StackPanel { Spacing = 4, Children = { _xmem, xmemPanel, _xmass, xmassPanel, _albireo, albireoPanel, _expansionMessage } };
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
        try { Directory.CreateDirectory(folder); } catch { }
        var start = await StorageProvider.TryGetFolderFromPathAsync(folder);
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter = new[] { type, FilePickerFileTypes.All },
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    /// <summary>Where to create a file: the save dialog, opened on the name of the field.</summary>
    async Task<string> PickNewDataFile(string title, string subFolder, string current, string extension, string typeName)
    {
        string full = MachineProfile.ResolveData(current, subFolder) ?? Path.Combine(MachineProfile.DataFolder, subFolder, "New" + extension);
        string folder = Path.GetDirectoryName(full);
        try { Directory.CreateDirectory(folder); } catch { }
        var start = await StorageProvider.TryGetFolderFromPathAsync(folder);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedStartLocation = start,
            SuggestedFileName = Path.GetFileName(full),
            DefaultExtension = extension.TrimStart('.'),
            ShowOverwritePrompt = true,
            FileTypeChoices = new[] { new FilePickerFileType(typeName) { Patterns = new[] { "*" + extension } } },
        });
        return file?.TryGetLocalPath();
    }

    void ShowExpansionMessage(string text)
    {
        _expansionMessage.Text = text;
        _expansionMessage.IsVisible = !string.IsNullOrEmpty(text);
    }

    /// <summary>TEmulator::CreateNewXMEMROM: a blank flash (512 Ko at &FF).</summary>
    async Task CreateXMem()
    {
        var path = await PickNewDataFile("Créer le fichier de la X-Mem", "X-Mem", _xmemFile.Text, ".xmem", "X-Mem (*.xmem)");
        if (path == null) return;
        try
        {
            var data = new byte[CapriceForever.Core.Native.XMEM_ROM_SIZE];
            Array.Fill(data, (byte)0xFF);
            await File.WriteAllBytesAsync(path, data);
            _xmemFile.Text = ShortData(path, "X-Mem");
            _xmem.IsChecked = true;
            ShowExpansionMessage($"X-Mem vierge créée : {path}");
        }
        catch (Exception ex) { ShowExpansionMessage($"Impossible de créer {path} : {ex.Message}"); }
    }

    /// <summary>A new disk image for the X-Mass, 128 or 512 Mo, formatted FAT32.</summary>
    async Task CreateXMass()
    {
        bool big = _xmass512.IsChecked == true;
        var path = await PickNewDataFile($"Créer l'image de la X-Mass ({(big ? "512" : "128")} Mo)", "X-Mass", _xmassFile.Text, ".xmass", "X-Mass (*.xmass)");
        if (path == null) return;
        try
        {
            ShowExpansionMessage("Création de l'image...");
            await Task.Run(() => XMassImage.Create(path, big));
            _xmassFile.Text = ShortData(path, "X-Mass");
            _xmass.IsChecked = true;
            ShowExpansionMessage($"Image de {(big ? "512" : "128")} Mo créée (FAT32) : {path}");
        }
        catch (Exception ex) { ShowExpansionMessage($"Impossible de créer {path} : {ex.Message}"); }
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

    void AddRomRow(Grid g, int row, string label, TextBox box, string defaultName, bool cartridge = false, Func<string> defaultFor = null,
        (string Name, string Label)[] builtIns = null)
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
        if (cartridge) builtIns = Cartridge.BuiltInNames.Select(n => (n, Cartridge.BuiltInLabel(n))).ToArray();
        if (builtIns != null)
        {
            // the system cartridges or the ROMs built into the emulator
            var flyout = new MenuFlyout();
            foreach (var (name, itemLabel) in builtIns)
            {
                var item = new MenuItem { Header = $"{itemLabel}  —  {name}" };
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
            if (_upper.Any(b => IsDkRom(b?.Text))) return;
            for (int i = 1; i < _upper.Length; i++)
            {
                if (i == 7 || _upper[i] == null) continue;
                string t = _upper[i].Text?.Trim();
                if (string.IsNullOrEmpty(t) || t.Equals(MachineProfile.EmptyRom, StringComparison.OrdinalIgnoreCase))
                {
                    _upper[i].Text = MachineProfile.DefaultDkSpeech;
                    return;
                }
            }
        }
        else
            foreach (var b in _upper)
                if (b != null && IsDkRom(b.Text)) b.Text = MachineProfile.EmptyRom;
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
        _p.Speech = _speechSsa1.IsChecked == true ? SpeechSynthesizer.Ssa1
            : _speechDk.IsChecked == true ? SpeechSynthesizer.DkTronics : SpeechSynthesizer.None;
        _p.XMem = _xmem.IsChecked == true;
        _p.XMemFile = Clean(_xmemFile.Text, MachineProfile.DefaultXMemFile);
        _p.XMemSST = _xmemSST.IsChecked == true;
        _p.XMemBoot = _xmemBoot.IsChecked == true;
        _p.XMass = _xmass.IsChecked == true;
        _p.XMassFile = Clean(_xmassFile.Text, MachineProfile.DefaultXMassFile);
        _p.Albireo = _albireo.IsChecked == true;
        _p.SharedFolder = Clean(_sharedFolder.Text, MachineProfile.DefaultSharedFolder);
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
