// Machine settings: the Cyboard (a Symbiface II with a network, github.com/salafek/cyboard-for-cpc): the image of its
// Compact Flash card (chosen, or made as the disk of the X-Mass: 128 or 512 MB, FAT32) and the network card of the PC
// used by its W5100S. Checking it unchecks the X-Mass and the Net4CPC (the same ports), and the other way round.
using System;
using System.Collections.Generic;
using System.IO;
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
    const string CyboardFolder = "Cyboard";

    readonly CheckBox _cyboard = new() { Content = Lang.T("Settings.Cyboard") };
    readonly TextBox _cyboardFile = new() { MinWidth = 260 };
    readonly RadioButton _cyboard128 = new() { Content = "128M", GroupName = "cyboardsize" };
    readonly RadioButton _cyboard512 = new() { Content = "512M", GroupName = "cyboardsize", IsChecked = true };
    readonly ComboBox _cyboardNetwork = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly List<string> _cyboardNetworkIds = [];          // id of each line of _cyboardNetwork ("": the system)
    readonly TextBlock _cyboardMessage = new() { FontSize = 12, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(28, 0, 0, 0) };

    /// <summary>The panel under the check box: card, size of a new image, network card, ports.</summary>
    Control CyboardPanel()
    {
        _cyboard.IsChecked = _p.Cyboard;
        _cyboardFile.Text = _p.CyboardCfFile;
        FillNetworkCards(_cyboardNetwork, _cyboardNetworkIds, _p.CyboardNetwork);
        try
        {
            string path = _p.CyboardCfPath;
            if (File.Exists(path))
                _cyboard128.IsChecked = new FileInfo(path).Length <= XMassImage.Size128;
        }
        catch
        {
        }
        _cyboard512.IsChecked = _cyboard128.IsChecked != true;
        // the same ports: one board at a time
        _cyboard.IsCheckedChanged += (_, _) =>
        {
            if (_cyboard.IsChecked != true)
                return;
            _xmass.IsChecked = false;
            _net4cpc.IsChecked = false;
        };
        _xmass.IsCheckedChanged += (_, _) =>
        {
            if (_xmass.IsChecked == true)
                _cyboard.IsChecked = false;
        };
        _net4cpc.IsCheckedChanged += (_, _) =>
        {
            if (_net4cpc.IsChecked == true)
                _cyboard.IsChecked = false;
        };

        Button browse = new() { Content = "..." };
        Button create = new() { Content = Lang.T("Settings.Create") };
        browse.Click += async (_, _) =>
        {
            string path = await PickDataFile(Lang.T("Settings.CyboardCard"), CyboardFolder,
                new FilePickerFileType("Compact Flash (*.img, *.xmass)") { Patterns = ["*.img", "*.IMG", "*.xmass", "*.XMASS"] });
            if (path != null)
                _cyboardFile.Text = ShortData(path, CyboardFolder);
        };
        create.Click += async (_, _) => await CreateCyboardImage();
        Grid network = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(28, 0, 0, 0) };
        TextBlock label = new() { Text = Lang.T("Settings.M4NetworkCard"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        _cyboardNetwork.Margin = new Thickness(0, 2);
        Grid.SetColumn(_cyboardNetwork, 1);
        network.Children.Add(label);
        network.Children.Add(_cyboardNetwork);
        StackPanel panel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.CyboardCard"), _cyboardFile, browse, create),
                Radios(Lang.T("Settings.SizeImageCreate"), _cyboard128, _cyboard512),
                network,
                Hint(Lang.T("Settings.CyboardHint")),
                _cyboardMessage,
            },
        };
        void Enable() => panel.IsEnabled = _cyboard.IsChecked == true;
        _cyboard.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return panel;
    }

    /// <summary>A new image for the Compact Flash card (as the disk of the X-Mass: 128 or 512 MB, FAT32).</summary>
    async Task CreateCyboardImage()
    {
        bool big = _cyboard512.IsChecked == true;
        string path = await PickNewDataFile(Lang.F("Settings.CreateCyboardImageMB", big ? "512" : "128"), CyboardFolder, _cyboardFile.Text, ".img", "Compact Flash (*.img)");
        if (path == null)
            return;
        void Message(string text)
        {
            _cyboardMessage.Text = text;
            _cyboardMessage.IsVisible = true;
        }
        try
        {
            Message(Lang.T("Settings.CreatingImage"));
            await Task.Run(() => XMassImage.Create(path, big));
            _cyboardFile.Text = ShortData(path, CyboardFolder);
            Message(Lang.F("Settings.MBImageCreatedFAT32", big ? "512" : "128", path));
        }
        catch (Exception ex)
        {
            Message(Lang.F("Settings.CannotCreate", path, ex.Message));
        }
    }

    /// <summary>OK: the Cyboard into the profile.</summary>
    void SaveCyboard()
    {
        _p.Cyboard = _cyboard.IsChecked == true;
        _p.CyboardCfFile = Clean(_cyboardFile.Text, MachineProfile.DefaultCyboardCfFile);
        _p.CyboardNetwork = _cyboardNetwork.SelectedIndex > 0 && _cyboardNetwork.SelectedIndex < _cyboardNetworkIds.Count
            ? _cyboardNetworkIds[_cyboardNetwork.SelectedIndex] : "";
    }

    public CheckBox CyboardForTest => _cyboard;
}
