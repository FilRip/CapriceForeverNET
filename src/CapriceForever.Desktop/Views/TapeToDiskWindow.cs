// Cassette > Convertir en disquette: the files of a tape (CDT / TZX, WAV or CSW) copied onto a new disk (DSK),
// DATA or SYSTEM format. The source is by default the tape inserted; the files found are listed (name on the tape,
// type, address, length, name on the disk); the disk can then be put in drive A.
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
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class TapeToDiskWindow : Window
{
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly TextBox _source = new() { MinWidth = 440 };
    readonly TextBox _destination = new() { MinWidth = 440 };
    readonly RadioButton _data = new() { Content = "DATA (178 Ko)", GroupName = "fmt", IsChecked = true };
    readonly RadioButton _system = new() { Content = "SYSTEM (169 Ko, 2 pistes réservées à CP/M)", GroupName = "fmt" };
    readonly CheckBox _insert = new() { Content = "Insérer la disquette dans le lecteur A", IsChecked = true };
    readonly CheckBox _run = new() { Content = "et lancer le programme", IsChecked = false };
    static readonly FontFamily Mono = new("Consolas,Menlo,DejaVu Sans Mono,monospace");
    // list of the files: a check box (copied or not) and the columns
    readonly StackPanel _rows = new() { Spacing = 1 };
    readonly TextBlock _listMessage = new() { FontFamily = Mono, FontSize = 12, Margin = new Thickness(6, 4), TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _selection = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Dim, FontSize = 12 };
    readonly List<CheckBox> _checks = new();
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 660 };
    readonly Button _convert = new() { Content = "Convertir", MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
    List<TapeFile> _files;
    string _filesSource;            // source of _files
    string _autoDestination;
    string _confirmedDestination;   // chosen in the save dialog (its overwrite question already asked)
    int _readVersion;

    public TapeToDiskWindow(MainWindow main, EmulatorRunner runner, string tapePath)
    {
        _main = main;
        _runner = runner;
        Title = "Convertir une cassette en disquette";
        Icon = main.Icon;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;

        var browseSource = new Button { Content = "..." };
        browseSource.Click += async (_, _) => await PickSource();
        var browseDestination = new Button { Content = "..." };
        browseDestination.Click += async (_, _) => await PickDestination();
        _source.LostFocus += async (_, _) => await ReadTape();
        _source.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) await ReadTape(); };
        _insert.IsCheckedChanged += (_, _) => _run.IsEnabled = _insert.IsChecked == true;
        _convert.Click += async (_, _) => await Convert();

        Control Row(string label, params Control[] c)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            p.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Width = 150 });
            foreach (var x in c) p.Children.Add(x);
            return p;
        }
        var checkAll = new Button { Content = "Tout cocher" };
        checkAll.Click += (_, _) => SetAll(true);
        var checkNone = new Button { Content = "Tout décocher" };
        checkNone.Click += (_, _) => SetAll(false);
        var close = new Button { Content = "Fermer", MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
        close.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 10,
            Children =
            {
                Row("Cassette :", _source, browseSource),
                new TextBlock { Text = "Fichiers de la cassette (seuls les fichiers cochés sont copiés) :" },
                new Border
                {
                    BorderBrush = Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3),
                    Height = 220, Width = 720,
                    Child = new ScrollViewer
                    {
                        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                        Content = new StackPanel { Children = { _rows, _listMessage } },
                    },
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { checkAll, checkNone, _selection } },
                Row("Disquette à créer :", _destination, browseDestination),
                Row("Format :", _data, _system),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(158, 0, 0, 0), Children = { _insert, _run } },
                new TextBlock
                {
                    Foreground = Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 660,
                    Text = "Seuls les fichiers enregistrés au format standard du CPC (SAVE du BASIC, firmware) sont lus ; les chargeurs "
                        + "spéciaux (turbo, protections) ne sont pas reconnus. Un chargeur BASIC qui charge ses fichiers par leur nom "
                        + "fonctionne en général aussi depuis la disquette (AMSDOS cherche NOM, NOM.BAS puis NOM.BIN). Un programme qui "
                        + "occupe aussi la mémoire que l'AMSDOS se réserve ne tient pas en mémoire depuis la disquette (« Memory full »).",
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 6, 0, 0), Children = { _convert, close },
                },
                _status,
            },
        };

        if (tapePath != null && File.Exists(tapePath) && IsTape(tapePath)) _source.Text = tapePath;
        Opened += async (_, _) => await ReadTape();
    }

    static bool IsTape(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cdt" or ".tzx" or ".wav" or ".csw";

    // ------------------------------------------------------------------ test helpers
    public void SetForTest(string source, string destination, bool system, bool insert, bool run)
    {
        _source.Text = source; _destination.Text = destination; _confirmedDestination = destination;
        _system.IsChecked = system; _data.IsChecked = !system; _insert.IsChecked = insert; _run.IsChecked = run;
    }
    public Task ReadForTest() => ReadTape();
    public Task ConvertForTest() => Convert();
    public string StatusForTest => _status.Text;
    public string ListForTest => _listMessage.Text + string.Join("\n", _files?.Select(f =>
        $"[{(f.Selected && f.Data != null ? "x" : " ")}] {f.TapeName,-16} {f.DiskFullName,-14} {(f.Written ? "écrit" : f.Problem ?? (f.Selected ? "lisible" : "non coché"))}") ?? Array.Empty<string>());
    /// <summary>Checks (or not) the file <paramref name="index"/> of the list.</summary>
    public void CheckForTest(int index, bool check) => _checks[index].IsChecked = check;
    public int FileCountForTest => _checks.Count;

    async Task PickSource()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Cassette à convertir",
            FileTypeFilter = new[] { new FilePickerFileType("Cassettes (CDT, TZX, WAV, CSW)") { Patterns = new[] { "*.cdt", "*.tzx", "*.wav", "*.csw", "*.CDT", "*.TZX", "*.WAV", "*.CSW" } } },
        });
        string path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path == null) return;
        _source.Text = path;
        await ReadTape();
    }

    async Task PickDestination()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Disquette à créer",
            SuggestedFileName = Path.GetFileName(string.IsNullOrWhiteSpace(_destination.Text) ? "cassette.dsk" : _destination.Text),
            DefaultExtension = "dsk",
            FileTypeChoices = new[] { new FilePickerFileType("Disquettes (DSK)") { Patterns = new[] { "*.dsk", "*.DSK" } } },
            ShowOverwritePrompt = true,
        });
        string path = file?.TryGetLocalPath();
        if (path == null) return;
        _destination.Text = path;
        _confirmedDestination = path;
    }

    void UpdateDestination(string src)
    {
        string proposed = Path.ChangeExtension(src, ".dsk");
        if (string.IsNullOrEmpty(_destination.Text) || _destination.Text == _autoDestination)
        {
            _destination.Text = proposed;
            _autoDestination = proposed;
        }
    }

    /// <summary>Reads the files of the tape and lists them.</summary>
    async Task ReadTape()
    {
        string src = _source.Text?.Trim();
        if (string.IsNullOrEmpty(src) || !File.Exists(src))
        {
            _files = null; _filesSource = null;
            ShowList(null, null, string.IsNullOrEmpty(src) ? "" : "Fichier introuvable.");
            return;
        }
        if (src == _filesSource && _files != null) return;
        int version = ++_readVersion;
        UpdateDestination(src);
        ShowList(null, null, "Lecture de la cassette...");
        _convert.IsEnabled = false;
        try
        {
            var (files, note) = await Read(src);
            if (version != _readVersion) return;
            TapeToDisk.AssignNames(files);
            _files = files;
            _filesSource = src;
            ShowList(files, null, note);
            _status.Text = files.Count == 0 ? "Aucun fichier au format standard du CPC sur cette cassette."
                : $"{files.Count(f => f.Data != null)} fichier(s) lisible(s) sur {files.Count}.";
        }
        catch (Exception ex)
        {
            if (version != _readVersion) return;
            _files = null; _filesSource = null;
            ShowList(null, null, "");
            _status.Text = "Lecture impossible : " + ex.Message;
        }
        finally { if (version == _readVersion) _convert.IsEnabled = true; }
    }

    /// <summary>The files of a tape: CDT / TZX blocks read directly; WAV, CSW (and CDT of recorded sound) decoded first.</summary>
    async Task<(List<TapeFile> Files, string Note)> Read(string src)
    {
        byte[] image = await File.ReadAllBytesAsync(src);
        string ext = Path.GetExtension(src).ToLowerInvariant();
        TapePulses pulses = null;
        string note = null;
        if (ext is ".wav") pulses = await Task.Run(() => TapeConverter.FromWav(image));
        else if (ext is ".csw") pulses = await Task.Run(() => TapeConverter.FromCsw(image));
        else
        {
            var blocks = TapeToDisk.CdtDataBlocks(image, out int others);
            var files = TapeToDisk.ReadFiles(blocks);
            if (files.Count > 0 || others == 0) return (files, null);
            // sound recorded in the CDT (&15, &18, &19): played by the engine, then decoded
            pulses = await _runner.InvokeAsync(m => m.CdtToPulses(image));
            if (pulses == null) return (files, null);
            note = "(cassette en enregistrement direct : décodée depuis le son)";
        }
        var cdt = await Task.Run(() => TapeConverter.ToCdt(pulses, CdtMethod.DataBlocks));
        var decoded = TapeToDisk.ReadFiles(TapeToDisk.CdtDataBlocks(cdt.File, out _));
        return (decoded, note);
    }

    static readonly int[] ColumnWidths = { 175, 120, 70, 60, 65, 120 };

    static Grid Line(IEnumerable<Control> cells, bool header)
    {
        var g = new Grid { Margin = new Thickness(6, header ? 4 : 0, 6, header ? 3 : 0) };
        foreach (int w in ColumnWidths) g.ColumnDefinitions.Add(new ColumnDefinition(w, GridUnitType.Pixel));
        g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        int c = 0;
        foreach (var cell in cells) { Grid.SetColumn(cell, c++); g.Children.Add(cell); }
        return g;
    }

    static TextBlock Cell(string text, bool right = false, IBrush brush = null)
    {
        var t = new TextBlock
        {
            Text = text, FontFamily = Mono, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, right ? 12 : 4, 0),
        };
        if (brush != null) t.Foreground = brush;
        return t;
    }

    /// <summary>The files of the tape, a check box each (a file that cannot be read has none checked).</summary>
    void ShowList(List<TapeFile> files, TapeToDiskResult result, string message)
    {
        _rows.Children.Clear();
        _checks.Clear();
        if (files != null && files.Count > 0)
        {
            _rows.Children.Add(Line(new Control[]
            {
                Cell("Nom sur la cassette", brush: Dim), Cell("Type", brush: Dim), Cell("Adresse", brush: Dim), Cell("Exéc.", brush: Dim),
                Cell("Taille", true, Dim), Cell("Sur la disquette", brush: Dim), Cell("État", brush: Dim),
            }, true));
            foreach (var f in files)
            {
                bool readable = f.Data != null;
                string name = string.IsNullOrEmpty(f.TapeName) ? "(sans nom)" : f.TapeName;
                var check = new CheckBox
                {
                    Content = new TextBlock { Text = name, FontFamily = Mono, FontSize = 12 },
                    IsChecked = readable && f.Selected, IsEnabled = readable, MinHeight = 24, Padding = new Thickness(4, 0, 0, 0),
                };
                var file = f;
                check.IsCheckedChanged += (_, _) => { file.Selected = check.IsChecked == true; UpdateSelection(); };
                _checks.Add(check);
                string state = !readable ? f.Problem
                    : result != null ? (f.Written ? "écrit" : f.Selected ? f.Problem : "non copié")
                    : "lisible";
                _rows.Children.Add(Line(new Control[]
                {
                    check, Cell(f.TypeName), Cell($"&{f.Load:X4}"), Cell($"&{f.Entry:X4}"), Cell(f.Length.ToString(), true),
                    Cell(f.DiskFullName), Cell(state),
                }, false));
            }
        }
        _listMessage.Text = files != null && files.Count == 0 ? "(aucun fichier trouvé)" + (message != null ? "\n" + message : "") : message ?? "";
        _listMessage.IsVisible = !string.IsNullOrEmpty(_listMessage.Text);
        UpdateSelection();
    }

    void SetAll(bool check)
    {
        foreach (var c in _checks) if (c.IsEnabled) c.IsChecked = check;
    }

    void UpdateSelection()
    {
        if (_files == null || _checks.Count == 0) { _selection.Text = ""; return; }
        var chosen = _files.Where(f => f.Selected && f.Data != null).ToList();
        _selection.Text = $"{chosen.Count} fichier(s) coché(s), {chosen.Sum(f => (f.Length + (f.IsAscii ? 0 : 128) + 1023) / 1024)} Ko";
    }

    async Task Convert()
    {
        string src = _source.Text?.Trim(), dst = _destination.Text?.Trim();
        if (string.IsNullOrEmpty(src) || !File.Exists(src)) { _status.Text = "Choisissez la cassette à convertir."; return; }
        if (string.IsNullOrEmpty(dst)) { _status.Text = "Choisissez la disquette à créer."; return; }
        if (!dst.EndsWith(".dsk", StringComparison.OrdinalIgnoreCase)) dst += ".dsk";
        if (_files == null || _filesSource != src) await ReadTape();
        if (_files == null) return;
        if (!_files.Any(f => f.Data != null)) { _status.Text = "Aucun fichier lisible à copier sur la disquette."; return; }
        if (!_files.Any(f => f.Data != null && f.Selected)) { _status.Text = "Cochez au moins un fichier à copier sur la disquette."; return; }
        if (File.Exists(dst) && !string.Equals(dst, _confirmedDestination, StringComparison.Ordinal))
        {
            int answer = await _main.AskForTool("Convertir en disquette", $"{Path.GetFileName(dst)} existe déjà.\nLe remplacer ?", "Remplacer", "Annuler");
            if (answer != 0) return;
        }
        _convert.IsEnabled = false;
        try
        {
            var format = _system.IsChecked == true ? BlankDiskFormat.System : BlankDiskFormat.Data;
            var result = await Task.Run(() => TapeToDisk.Convert(_files, format));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dst)));
            await File.WriteAllBytesAsync(dst, result.Disk);
            _destination.Text = dst;
            ShowList(_files, result, null);
            int failed = _files.Count(f => f.Selected && !f.Written);
            _status.Text = $"Écrit : {Path.GetFileName(dst)} ({(format == BlankDiskFormat.System ? "SYSTEM" : "DATA")}), "
                + $"{result.Written} fichier(s), {result.FreeKB} Ko libres"
                + (failed > 0 ? $" ; {failed} fichier(s) non copié(s) (voir la liste)." : ".");
            if (_insert.IsChecked == true && result.Written > 0)
                await _main.InsertConvertedDisk(dst, _run.IsChecked == true);
        }
        catch (Exception ex) { _status.Text = "Conversion impossible : " + ex.Message; }
        finally { _convert.IsEnabled = true; }
    }
}
