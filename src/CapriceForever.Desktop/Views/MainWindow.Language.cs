// File > Language: the languages found in the folder "languages" (and those built in), the one in use checked.
// A change is applied at once: the menus follow by themselves ({v:Tr} in the XAML), the texts written by the code
// are written again, and the tool windows open are closed and opened again, in the new language.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    void InitLanguage()
    {
        LanguageMenu.SubmenuOpened += (_, _) => BuildLanguageMenu();
        BuildLanguageMenu();
    }

    void BuildLanguageMenu()
    {
        LanguageMenu.Items.Clear();
        foreach ((string code, string name) in Lang.Available())
        {
            MenuItem item = new()
            {
                Header = name,
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "language",
                IsChecked = string.Equals(code, Lang.Code, StringComparison.OrdinalIgnoreCase),
            };
            item.Click += (_, _) => SetLanguage(code);
            LanguageMenu.Items.Add(item);
        }
    }

    /// <summary>Changes the language of the interface (kept in the settings).</summary>
    public void SetLanguage(string code)
    {
        if (string.Equals(code, Lang.Code, StringComparison.OrdinalIgnoreCase))
        {
            BuildLanguageMenu();
            return;
        }
        Lang.Load(code);
        _settings.Language = Lang.Code;
        _settings.Save();
        RefreshTexts();
    }

    /// <summary>The texts written by the code (not by the XAML) in the new language.</summary>
    void RefreshTexts()
    {
        BuildLanguageMenu();
        BuildRecentMenus();
        BuildDisplayMenus();
        BuildSlotsMenu();
        foreach (MenuItem item in GainMenu.Items.OfType<MenuItem>())
            if (item.Tag is double g && g == 1)
                item.Header = Lang.T("Main.X1OriginalLevel");
        SetSpeed(_settings.SpeedPercent);
        PasteItem.Header = _pasting ? Lang.T("Main.StopTypingClipboard") : Lang.T("Main.TypeContentClipboard");
        UpdateSnrStatus();
        UpdatePauseButton();
        UpdateStatus();
#if MOBILE
        UpdateMobileDock();
#endif
        ReopenToolWindows();
    }

    /// <summary>The tool windows open (debugger, chips...) closed and opened again: their texts are those of the new language.</summary>
    void ReopenToolWindows()
    {
        Dictionary<string, Action> openers = ToolWindowOpeners();
        List<string> keys = WindowPlacement.OpenKeys.Where(k => IsRestorable(k, openers)).ToList();
        foreach (string key in keys)
            WindowPlacement.Find(key)?.Close();
        Dispatcher.UIThread.Post(() =>
        {
            foreach (string key in keys)
            {
                try
                {
                    if (openers.TryGetValue(key, out Action open))
                        open();
                    else if (key.StartsWith("Composant.") && Enum.TryParse<HardwareComponent>(key["Composant.".Length..], out HardwareComponent c))
                        OpenHardware(c);
                }
                catch (Exception) { /* a window that can not open now */ }
            }
        });
    }

    // ------------------------------------------------------------------ tests
    public Menu MainMenuForTest => MainMenu;
    public string StatusForTest => $"{StatusAudio.Text} / {StatusSpeed.Text}";
    public string LanguageMenuForTest => string.Join(", ", LanguageMenu.Items.OfType<MenuItem>().Select(i => (i.IsChecked ? "*" : "") + i.Header));
}
