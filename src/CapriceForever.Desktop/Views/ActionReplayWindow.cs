// Cheats Mode > Action Replay (TFormActionReplay of the original): finds the address of a counter of a game
// (lives, energy, time...) by comparing the memory written by the Z80 between two moments.
// "Nouvelle recherche" takes a picture of the 64 KB; then Égal / Différent / Plus petit / Plus grand keep only
// the addresses whose byte compares so with its previous value (or with a fixed value). The banks of 16 KB can be
// left out. With few results: a breakpoint on the writes at the address (debugger), its memory, or a poke
// (added: a new value written at once).
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CapriceForever.Core.Cheats;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class ActionReplayWindow : Window
{
    const int AutoShow = 200;           // results shown at once up to this number
    const int MaxShown = 5000;
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly ActionReplaySearch _search = new();
    readonly CheckBox[] _banks = new CheckBox[4];
    readonly RadioButton _previous = new() { Content = "sa valeur précédente", IsChecked = true, GroupName = "ar" };
    readonly RadioButton _fixed = new() { Content = "la valeur", GroupName = "ar" };
    readonly TextBox _value = new() { Width = 90, Text = "&00", FontFamily = Mono };
    readonly TextBlock _count = new() { FontWeight = FontWeight.SemiBold };
    readonly Button _show = new() { Content = "Afficher les résultats" };
    readonly ListBox _list = new() { FontFamily = Mono, FontSize = 13, MinHeight = 160 };
    readonly Button _breakpoint = new() { Content = "Point d'arrêt en écriture" };
    readonly Button _memory = new() { Content = "Voir en mémoire" };
    readonly TextBox _pokeValue = new() { Width = 80, Watermark = "valeur", FontFamily = Mono };
    readonly Button _poke = new() { Content = "Écrire" };
    readonly TextBlock _status = new() { Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    readonly Control[] _resultControls;
    bool _busy;

    public ActionReplayWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = "Action Replay";
        Icon = main.Icon;
        Width = 620;
        Height = 640;
        MinWidth = 480;
        MinHeight = 480;

        var banks = new WrapPanel();
        string[] names = { "&0000-&3FFF", "&4000-&7FFF", "&8000-&BFFF", "&C000-&FFFF" };
        for (int b = 0; b < 4; b++)
        {
            int bank = b;
            _banks[b] = new CheckBox { Content = names[b], IsChecked = true, FontFamily = Mono, Margin = new Thickness(0, 0, 14, 0) };
            _banks[b].IsCheckedChanged += (_, _) =>
            {
                _search.SetBank(bank, _banks[bank].IsChecked == true);
                ShowCount();
            };
            banks.Children.Add(_banks[b]);
        }
        ToolTip.SetTip(banks, "Banques de 16 Ko cherchées (vues par le Z80 en écriture). Une banque décochée est retirée des résultats.");

        _value.GotFocus += (_, _) => _fixed.IsChecked = true;
        ToolTip.SetTip(_value, "Hexadécimal : &0A, #0A, $0A, 0x0A ou 0Ah ; sinon décimal");

        Button Filter(string text, ActionReplayFilter f, string tip)
        {
            var b = new Button { Content = text, MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center };
            b.Click += async (_, _) => await ApplyFilter(f);
            ToolTip.SetTip(b, tip);
            return b;
        }
        var reset = new Button { Content = "Nouvelle recherche", HorizontalContentAlignment = HorizontalAlignment.Center };
        reset.Click += async (_, _) => await Reset();
        ToolTip.SetTip(reset, "Photo de la mémoire : toutes les adresses des banques cochées deviennent des résultats");

        _show.Click += (_, _) => ShowResults();
        _breakpoint.Click += async (_, _) => await AddBreakpoint();
        _memory.Click += async (_, _) => await ShowMemory();
        _poke.Click += async (_, _) => await Poke();
        _list.DoubleTapped += async (_, _) => await ShowMemory();
        ToolTip.SetTip(_breakpoint, "Le débogueur s'arrête quand le programme écrit à cette adresse (la routine qui change le compteur)");
        ToolTip.SetTip(_poke, "Écrit cette valeur à l'adresse choisie (comme Cheats Mode > Poke)");
        _resultControls = new Control[] { _list, _breakpoint, _memory, _pokeValue, _poke };

        var help = new TextBlock
        {
            Text = "1. « Nouvelle recherche » au début de la partie.  2. Perdez une vie puis « Plus petit » (ou « Différent »).  "
                 + "3. Sans perdre de vie, « Égal ».  Recommencez jusqu'à n'avoir que quelques adresses.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Dim,
        };

        var root = new DockPanel { Margin = new Thickness(14) };
        var top = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                help,
                new TextBlock { Text = "Mémoire cherchée :", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) },
                banks,
                new TextBlock { Text = "Comparer chaque octet avec :", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _previous, _fixed, _value } },
                new WrapPanel
                {
                    Margin = new Thickness(0, 4, 0, 0),
                    Children =
                    {
                        reset,
                        Filter("Égal", ActionReplayFilter.Equal, "Garde les octets égaux"),
                        Filter("Différent", ActionReplayFilter.Different, "Garde les octets qui ont changé (ou différents de la valeur)"),
                        Filter("Plus petit", ActionReplayFilter.Lower, "Garde les octets plus petits"),
                        Filter("Plus grand", ActionReplayFilter.Higher, "Garde les octets plus grands"),
                    },
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 6, 0, 0), Children = { _count, _show } },
            },
        };
        foreach (var c in ((WrapPanel)top.Children[5]).Children) c.Margin = new Thickness(0, 0, 8, 6);
        _count.VerticalAlignment = VerticalAlignment.Center;
        var bottom = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                new WrapPanel { Children = { _breakpoint, _memory, _pokeValue, _poke } },
                _status,
            },
        };
        foreach (var c in ((WrapPanel)bottom.Children[0]).Children) c.Margin = new Thickness(0, 0, 8, 4);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 6, 0, 0), Child = _list });
        Content = root;

        _list.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<ListBoxItem>(x))
        {
            Setters = { new Avalonia.Styling.Setter(ListBoxItem.PaddingProperty, new Thickness(8, 3)) },
        });
        Opened += async (_, _) => await Reset();       // as the original: a new search when the window opens
        HideResults();
    }

    // ------------------------------------------------------------------ test helpers
    public Task ResetForTest() => Reset();
    public Task FilterForTest(ActionReplayFilter f, int? value = null)
    {
        if (value is int v) { _value.Text = $"&{v:X2}"; _fixed.IsChecked = true; } else _previous.IsChecked = true;
        return ApplyFilter(f);
    }
    public int CountForTest => _search.Count;
    public string[] ShownForTest => _list.ItemsSource is System.Collections.IEnumerable e ? e.Cast<object>().Select(o => o.ToString()).ToArray() : Array.Empty<string>();
    public void SelectForTest(int i) => _list.SelectedIndex = i;
    public Task<bool> BreakpointForTest() => AddBreakpoint();
    public Task PokeForTest(int value) { _pokeValue.Text = value.ToString(); return Poke(); }
    public string StatusForTest => _status.Text;

    // ------------------------------------------------------------------ search
    Task<byte[]> ReadMemory() => _runner.InvokeAsync(m =>
    {
        var bytes = new byte[ActionReplaySearch.MemorySize];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = m.ReadGraphics(GraphicsMemory.Z80Write, i);
        return bytes;
    });

    async Task Reset()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var memory = await ReadMemory();
            if (memory == null) { _status.Text = "Pas de machine en marche."; return; }
            _search.Reset(memory);
            _status.Text = "Nouvelle recherche : faites évoluer le jeu puis filtrez.";
            ShowCount();
        }
        finally { _busy = false; }
    }

    async Task ApplyFilter(ActionReplayFilter filter)
    {
        if (_busy) return;
        byte? value = null;
        if (_fixed.IsChecked == true)
        {
            if (!PokeWindow.TryParseNumber(_value.Text, out int v) || v < 0 || v > 255) { _status.Text = "Valeur invalide (0 à 255)"; return; }
            value = (byte)v;
        }
        _busy = true;
        try
        {
            var memory = await ReadMemory();
            if (memory == null) { _status.Text = "Pas de machine en marche."; return; }
            int before = _search.Count;
            _search.Filter(memory, filter, value);
            string what = filter switch
            {
                ActionReplayFilter.Equal => "égaux", ActionReplayFilter.Different => "différents",
                ActionReplayFilter.Lower => "plus petits", _ => "plus grands",
            };
            _status.Text = $"Octets {what} à {(value is byte b ? $"&{b:X2}" : "leur valeur précédente")} : {before} → {_search.Count}";
            ShowCount();
        }
        finally { _busy = false; }
    }

    /// <summary>The number of results; the list is shown at once when it is short (UpdateMatchingResult).</summary>
    void ShowCount()
    {
        int n = _search.Count;
        _count.Text = n == 0 ? "Aucun résultat" : n == 1 ? "1 résultat" : $"{n} résultats";
        HideResults();
        if (n > 0 && n <= AutoShow) ShowResults();
        _show.IsEnabled = n > 0 && n > AutoShow;
    }

    void HideResults()
    {
        _list.ItemsSource = null;
        foreach (var c in _resultControls) c.IsEnabled = false;
    }

    void ShowResults()
    {
        var results = _search.Results(MaxShown);
        _list.ItemsSource = results.Select(r => new ResultItem(r)).ToList();
        foreach (var c in _resultControls) c.IsEnabled = results.Count > 0;
        if (_search.Count > MaxShown) _status.Text = $"Les {MaxShown} premiers résultats sont montrés.";
        if (results.Count > 0) _list.SelectedIndex = 0;
    }

    sealed record ResultItem(ActionReplayMatch Match)
    {
        public override string ToString() => Match.Before != Match.Now
            ? $"&{Match.Address:X4} :  {Match.Before:X2} -> {Match.Now:X2}"
            : $"&{Match.Address:X4} :  {Match.Now:X2}";
    }

    int? Selected => _list.SelectedItem is ResultItem r ? r.Match.Address : null;

    // ------------------------------------------------------------------ actions
    async Task<bool> AddBreakpoint()
    {
        if (Selected is not int a) return false;
        var debugger = _main.OpenDebugger();
        bool added = await debugger.ToggleWriteBreakpoint((ushort)a);
        _status.Text = added ? $"Point d'arrêt en écriture à &{a:X4} ajouté dans le débogueur" : $"Point d'arrêt en écriture à &{a:X4} retiré";
        return added;
    }

    async Task ShowMemory()
    {
        if (Selected is not int a) return;
        await _main.OpenDebugger().ShowMemory((ushort)a, "l'Action Replay");
    }

    async Task Poke()
    {
        if (Selected is not int a) return;
        if (!PokeWindow.TryParseNumber(_pokeValue.Text, out int v) || v < 0 || v > 255) { _status.Text = "Valeur invalide (0 à 255)"; return; }
        int before = await _runner.InvokeAsync(m => { byte old = m.PeekZ80((ushort)a); m.PokeZ80((ushort)a, (byte)v); return (int)old; });
        _status.Text = $"&{a:X4} : &{before:X2} → &{v:X2}";
    }
}
