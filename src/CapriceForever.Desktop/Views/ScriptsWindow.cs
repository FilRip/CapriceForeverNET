// Cheats > Scripts: the script is typed in the window, loaded from or saved to a text file, run (Exécuter, then
// Arrêter while it runs), and the list of the commands is shown by Instructions. The line running is shown below.
// The text and the file of the script are kept from one start to the next.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using CapriceForever.Desktop.Scripts;

namespace CapriceForever.Desktop.Views;

public sealed class ScriptsWindow : Window
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");
    static readonly IBrush Dim = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
    static readonly IBrush Warning = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40));
    static FilePickerFileType ScriptFiles => new(Lang.T("Scripts.ScriptsTxtScript")) { Patterns = new[] { "*.txt", "*.script", "*.TXT", "*.SCRIPT" } };

    readonly MainWindow _main;
    readonly AppSettings _settings;
    readonly TextBox _editor = new()
    {
        AcceptsReturn = true,
        AcceptsTab = true,
        FontFamily = Mono,
        FontSize = 13,
        TextWrapping = TextWrapping.NoWrap,
        Watermark = Lang.T("Scripts.ScriptOneCommandPerLineNresetNwait"),
    };
    readonly Button _run = new() { Content = Lang.T("Scripts.Run"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
    readonly TextBlock _file = new() { Foreground = Dim, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontFamily = Mono, FontSize = 12 };
    readonly DispatcherTimer _timer;
    string _path;
    Window _instructions;

    public ScriptsWindow(MainWindow main, AppSettings settings)
    {
        _main = main;
        _settings = settings;
        Title = Lang.T("Scripts.Scripts");
        Icon = main.Icon;
        Width = 760;
        Height = 560;
        MinWidth = 520;
        MinHeight = 320;

        _editor.Text = settings.ScriptText ?? "";
        _path = settings.ScriptPath;
        ShowFile();
        _editor.TextChanged += (_, _) => _settings.ScriptText = _editor.Text;

        Button load = new() { Content = Lang.T("Scripts.Load"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button save = new() { Content = Lang.T("Scripts.Save"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button help = new() { Content = Lang.T("Scripts.Instructions"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        load.Click += async (_, _) => await Load();
        save.Click += async (_, _) => await Save();
        _run.Click += (_, _) => RunOrStop();
        help.Click += (_, _) => ShowInstructions();

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, Children = { load, save, _run, help } };
        DockPanel top = new() { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(buttons, Dock.Left);
        top.Children.Add(buttons);
        _file.Margin = new Thickness(12, 0, 0, 0);
        top.Children.Add(_file);

        DockPanel root = new() { Margin = new Thickness(12) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(_status);
        root.Children.Add(_editor);
        Content = root;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => ShowProgress());
        Opened += (_, _) =>
        {
            _timer.Start();
            ShowProgress();
            _editor.Focus();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _instructions?.Close();
        };
    }

    void ShowFile() => _file.Text = _path != null ? Path.GetFileName(_path) : Lang.T("Scripts.ScriptNotSaved");

    void Status(string text, bool warning = false)
    {
        _status.Text = text;
        _status.Foreground = warning ? Warning : Brushes.White;
    }

    // ------------------------------------------------------------------ run
    public void RunOrStop()
    {
        if (_main.RunningScript != null)
        {
            _main.StopScript();
            return;
        }
        string warnings = "";
        CheatScript script = _main.RunScript(_editor.Text ?? "", _path != null ? Path.GetDirectoryName(_path) : null, msg =>
        {
            // the lines not recognised stay shown with the end of the script
            Status(warnings + msg, warnings.Length > 0 || msg.Contains(Lang.T("Scripts.Stopped")) || msg.Contains(Lang.T("Scripts.None")));
            ShowProgress();
        });
        warnings = script.Warnings.Count > 0 ? string.Join("\n", script.Warnings) + "\n" : "";
        if (script.Warnings.Count > 0)
            Status(string.Join("\n", script.Warnings), warning: true);
        else if (script.Running)
            Status("");
        ShowProgress();
    }

    void ShowProgress()
    {
        CheatScript script = _main.RunningScript;
        _run.Content = script != null ? Lang.T("Scripts.Stop") : Lang.T("Scripts.Run");
        if (script == null)
            return;
        string line = Lang.F("Scripts.RunningLine", script.CurrentLine, script.CurrentText);
        string warnings = script.Warnings.Count > 0 ? string.Join("\n", script.Warnings) + "\n" : "";
        Status(warnings + line, warning: false);
    }

    // ------------------------------------------------------------------ files
    async Task Load()
    {
        IStorageFolder start = _path != null ? await StorageProvider.TryGetFolderFromPathAsync(Path.GetDirectoryName(_path)) : null;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Lang.T("Scripts.LoadScript"),
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter = new[] { ScriptFiles, FilePickerFileTypes.All },
        });
        string path = files.Count > 0 ? files[0].LocalPath() : null;
        if (path == null)
            return;
        try
        {
            _editor.Text = await File.ReadAllTextAsync(path);
        }
        catch (Exception ex)
        {
            Status(ex.Message, true);
            return;
        }
        _path = path;
        _settings.ScriptPath = path;
        ShowFile();
        Status(Lang.F("Scripts.ScriptLoaded", path));
    }

    async Task Save()
    {
        IStorageFolder start = _path != null ? await StorageProvider.TryGetFolderFromPathAsync(Path.GetDirectoryName(_path)) : null;
        IStorageFile file = await StorageProvider.SaveFileAsync(new FilePickerSaveOptions
        {
            Title = Lang.T("Scripts.SaveScript"),
            SuggestedStartLocation = start,
            ShowOverwritePrompt = true,
            SuggestedFileName = _path != null ? Path.GetFileName(_path) : "script.txt",
            DefaultExtension = "txt",
            FileTypeChoices = new[] { ScriptFiles },
        });
        string path = file?.LocalPath();
        if (path == null)
            return;
        try
        {
            await File.WriteAllTextAsync(path, _editor.Text ?? "");
        }
        catch (Exception ex)
        {
            Status(ex.Message, true);
            return;
        }
        _path = path;
        _settings.ScriptPath = path;
        ShowFile();
        Status(Lang.F("Scripts.ScriptSaved", path));
    }

    // ------------------------------------------------------------------ instructions
    void ShowInstructions()
    {
        if (_instructions != null)
        {
            _instructions.Activate();
            return;
        }
        SelectableTextBlock text = new() { Text = Scripts.ScriptInstructions.Text, FontFamily = Mono, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14) };
        _instructions = new Window
        {
            Title = Lang.T("Scripts.ScriptsInstructions"),
            Icon = Icon,
            Width = 720,
            Height = 700,
            Content = new ScrollViewer { Content = text },
        };
        WindowPlacement.Attach(_instructions, "ScriptsInstructions", _settings);
        _instructions.Closed += (_, _) => _instructions = null;
        _instructions.Show(this);
    }

    // ------------------------------------------------------------------ tests
    public string ScriptText
    {
        get => _editor.Text; set => _editor.Text = value;
    }
    public string StatusText => _status.Text;
    public Window InstructionsWindow => _instructions;
    public void OpenInstructions() => ShowInstructions();
}
