// Outils > Modifications: the list of the bytes modified, read twice a second (CpcMachine.Modifications.cs).
// "Afficher" chooses Mémoire (the RAM changed by the user, the first 64 KB and the extensions; the ROMs changed) or
// Support (the disks compared with the disk as inserted or saved, the cartridge compared with its file). A line: the
// place (RAM, RAM of an extension, ROM; disk: drive, track, side, sector; cartridge: bank), the address (or the offset
// in the sector, in the bank) and the byte before -> after; bytes that follow each other: one line with the range.
// A double-click opens the window Mémoire at the address (Disquette at the sector, the explorer of the cartridge at the
// bank). "Annuler la ligne" (or Suppr) gives the bytes of the line their values of before again.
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
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed class ModificationsWindow : Window
{
    static readonly FontFamily Mono = new("Consolas,Menlo,DejaVu Sans Mono,monospace");

    readonly MainWindow _main;
    readonly EmulatorRunner _runner;
    readonly ComboBox _show = new()
    {
        ItemsSource = new[] { Lang.T("Modifications.Memory"), Lang.T("Modifications.Media") },
        SelectedIndex = 0,
        MinWidth = 140,
        VerticalAlignment = VerticalAlignment.Center,
    };
    readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Opacity = 0.85 };
    readonly ListBox _list = new() { FontFamily = Mono, FontSize = 13 };
    readonly Button _revert = new() { Content = Lang.T("Modifications.Revert"), IsEnabled = false, Margin = new Thickness(12, 0, 0, 0) };
    readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    List<ModificationRun> _runs = [];
    List<string> _lines = [];
    bool _refreshing;

    public ModificationsWindow(MainWindow main, EmulatorRunner runner)
    {
        _main = main;
        _runner = runner;
        Title = Lang.T("Modifications.Title");
        Icon = main.Icon;
        Width = 620;
        Height = 480;
        MinWidth = 360;
        MinHeight = 200;

        _show.SelectionChanged += async (_, _) => await RefreshAsync();
        _list.DoubleTapped += async (_, _) => await OpenSelected();
        _list.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await OpenSelected();
            }
            else if (e.Key == Key.Delete)
            {
                e.Handled = true;
                await RevertSelected();
            }
        };
        _list.SelectionChanged += (_, _) => _revert.IsEnabled = _list.SelectedIndex >= 0;
        _revert.Click += async (_, _) => await RevertSelected();
        ToolTip.SetTip(_revert, Lang.T("Modifications.RevertTip"));
        DockPanel top = new()
        {
            Margin = new Thickness(0, 0, 0, 6),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children = { new TextBlock { Text = Lang.T("Modifications.Show"), VerticalAlignment = VerticalAlignment.Center }, _show, _revert, _count },
                },
            },
        };
        TextBlock hint = new() { Text = Lang.T("Modifications.Hint"), FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        StackPanel bottom = new() { Children = { _status, hint } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(10), Children = { top, bottom, _list } };

        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        Opened += async (_, _) => await RefreshAsync();
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Shows the memory (0) or the media (1).</summary>
    public void ShowKind(int kind) => _show.SelectedIndex = kind;

    async Task RefreshAsync()
    {
        if (_refreshing || !IsVisible)
            return;
        _refreshing = true;
        try
        {
            bool media = _show.SelectedIndex == 1;
            (List<ModificationRun> runs, Dictionary<int, string> roms) = await _runner.InvokeAsync(m =>
                (media ? m.MediaModifications() : m.MemoryModifications(), m.DebugRoms().ToDictionary(r => r.Block, r => r.Name)));
            if (runs == null || media != (_show.SelectedIndex == 1))
                return;
            // the columns aligned: the place, the address (or the offset), the bytes
            List<(string Place, string Where, string Bytes)> parts = [.. runs.Select(r => PartsOf(r, roms))];
            int placeWidth = parts.Count == 0 ? 0 : parts.Max(p => p.Place.Length);
            int whereWidth = parts.Count == 0 ? 0 : parts.Max(p => p.Where.Length);
            List<string> lines = [.. parts.Select(p => $"{p.Place.PadRight(placeWidth)}  {p.Where.PadRight(whereWidth)}  {p.Bytes}".TrimEnd())];
            _count.Text = runs.Count == 0 ? Lang.T("Modifications.None") : Lang.F("Modifications.Count", runs.Count);
            if (lines.SequenceEqual(_lines))
                return;
            // the same line stays chosen (by its text) when the list changes
            string chosen = _list.SelectedIndex >= 0 && _list.SelectedIndex < _lines.Count ? _lines[_list.SelectedIndex] : null;
            _runs = runs;
            _lines = lines;
            _list.ItemsSource = lines;
            if (chosen != null)
                _list.SelectedIndex = lines.IndexOf(chosen);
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

    /// <summary>The parts of a line: "ROM 7 : AMSDOS", "&amp;C006", "&amp;12 -> &amp;34".</summary>
    static (string Place, string Where, string Bytes) PartsOf(ModificationRun r, Dictionary<int, string> roms)
    {
        string place, where;
        switch (r.Kind)
        {
            case ModificationKind.Ram:
                place = r.Block == 0 ? Lang.T("Modifications.Ram") : Lang.F("Modifications.RamBlock", r.Block * 64, r.Block * 64 + 64);
                where = r.Start == r.End ? $"&{r.Start:X4}" : $"&{r.Start:X4}-&{r.End:X4}";
                break;
            case ModificationKind.Rom:
                place = roms.TryGetValue(r.Block, out string name) ? name : $"ROM {CpcMachine.UpperRomOfBlock(r.Block)}";
                where = r.Start == r.End ? $"&{r.Start:X4}" : $"&{r.Start:X4}-&{r.End:X4}";
                break;
            case ModificationKind.Disk:
                place = Lang.F("Modifications.Sector", r.Drive, r.Track, r.Side, r.SectorId, r.SectorIndex);
                if (r.NewSector)
                    return (place, "", Lang.T("Modifications.NewSector"));
                where = r.Start == r.End ? $"+&{r.Start:X3}" : $"+&{r.Start:X3}-&{r.End:X3}";
                break;
            default:
                place = Lang.F("Modifications.CartridgeBank", r.Bank);
                where = r.Start == r.End ? $"+&{r.Start:X4}" : $"+&{r.Start:X4}-&{r.End:X4}";
                break;
        }
        string bytes = r.Start == r.End && r.Before >= 0 ? $"&{r.Before:X2} -> &{r.After:X2}" : Lang.F("Modifications.Bytes", r.Length);
        return (place, where, bytes);
    }

    /// <summary>Annuler la ligne: the bytes of the line chosen get their values of before again.</summary>
    async Task RevertSelected()
    {
        int i = _list.SelectedIndex;
        if (i < 0 || i >= _runs.Count)
            return;
        ModificationRun r = _runs[i];
        string line = _lines[i];
        bool done = await _runner.InvokeAsync(m => m.RevertModification(r));
        _status.Text = done ? Lang.F("Modifications.Reverted", System.Text.RegularExpressions.Regex.Replace(line.Trim(), @"\s{2,}", "  ")) : Lang.T("Modifications.CannotRevert");
        await RefreshAsync();
        // the next line chosen: the one at the same place
        if (_lines.Count > 0)
            _list.SelectedIndex = Math.Min(i, _lines.Count - 1);
    }

    /// <summary>The line chosen: the window Mémoire at the address, Disquette at the sector, the explorer of the cartridge at the bank.</summary>
    async Task OpenSelected()
    {
        int i = _list.SelectedIndex;
        if (i < 0 || i >= _runs.Count)
            return;
        ModificationRun r = _runs[i];
        switch (r.Kind)
        {
            case ModificationKind.Ram:
            case ModificationKind.Rom:
                {
                    MemoryWindow memory = _main.OpenMemory();
                    await memory.ShowMemory((ushort)r.Start, Lang.T("Modifications.Title"), r.Block);
                    break;
                }
            case ModificationKind.Disk:
                {
                    DiskWindow disk = _main.OpenDiskViewer();
                    await disk.GoToSector(r.Drive, r.Track, r.Side, r.SectorId, r.Start, r.NewSector ? 0 : r.Length);
                    break;
                }
            default:
                {
                    CartridgeWindow cartridge = _main.OpenCartridgeExplorer();
                    await cartridge.ShowBankAt(r.Bank, r.Start);
                    break;
                }
        }
    }

    // ------------------------------------------------------------------ tests
    public IReadOnlyList<string> LinesForTest => _lines;
    public async Task RefreshForTest() => await RefreshAsync();
    public async Task<string> RevertForTest(int index)
    {
        _list.SelectedIndex = index;
        await RevertSelected();
        return _status.Text;
    }

    public async Task OpenForTest(int index)
    {
        _list.SelectedIndex = index;
        await OpenSelected();
    }
}
