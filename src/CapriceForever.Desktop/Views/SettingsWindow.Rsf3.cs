// Machine settings: the RSF3 / Symbiface 3 (TMTlogic). Its USB stick and its SD card are two folders of the PC (the
// SD card holds its ROM table CPC/ROMTABLE/BANKnnn/ROMnnn.BIN), its 2 MB of RAM, the ROM 7, its Wi-Fi on the network of
// the PC. Checking it unchecks the Symbiface II and the X-Mem (the same ports, the same ROM numbers), and the other way round.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public sealed partial class SettingsWindow
{
    readonly CheckBox _rsf3 = new() { Content = Lang.T("Settings.Rsf3") };
    readonly TextBox _rsf3Usb = new() { MinWidth = 260 };
    readonly TextBox _rsf3Sd = new() { MinWidth = 260 };
    readonly ComboBox _rsf3Size = new() { MinWidth = 120 };
    readonly CheckBox _rsf3Ram = new() { Content = Lang.T("Settings.Rsf3Ram") };
    readonly CheckBox _rsf3KeepAmsdos = new() { Content = Lang.T("Settings.Rsf3KeepAmsdos") };
    readonly CheckBox _rsf3Network = new() { Content = Lang.T("Settings.Rsf3Network") };
    readonly ComboBox _rsf3Card = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly List<string> _rsf3CardIds = [];              // id of each line of _rsf3Card ("": the system)

    /// <summary>The panel under the check box: folders, size of the stick, RAM, ROM 7, network.</summary>
    Control Rsf3Panel()
    {
        _rsf3.IsChecked = _p.Rsf3;
        _rsf3Usb.Text = _p.Rsf3UsbFolder;
        _rsf3Sd.Text = _p.Rsf3SdFolder;
        _rsf3Ram.IsChecked = _p.Rsf3Ram;
        _rsf3KeepAmsdos.IsChecked = _p.Rsf3KeepAmsdos;
        _rsf3Network.IsChecked = _p.Rsf3Network;
        FillNetworkCards(_rsf3Card, _rsf3CardIds, _p.Rsf3NetworkCard);
        foreach (int mb in Symbiface2Sizes)
            _rsf3Size.Items.Add(mb >= 1024 ? Lang.F("Settings.SizeGB", mb / 1024) : Lang.F("Settings.SizeMB", mb));
        _rsf3Size.SelectedIndex = Array.IndexOf(Symbiface2Sizes, _p.Rsf3UsbDiskMB) is int i and >= 0 ? i : 1;

        // the same ports of the Symbiface II, the same ROM numbers as the X-Mem: one board at a time
        _rsf3.IsCheckedChanged += (_, _) =>
        {
            if (_rsf3.IsChecked != true)
                return;
            _sf2.IsChecked = false;
            _xmem.IsChecked = false;
        };
        foreach (CheckBox other in new[] { _sf2, _xmem })
            other.IsCheckedChanged += (_, _) =>
            {
                if (other.IsChecked == true)
                    _rsf3.IsChecked = false;
            };

        Button BrowseFolder(TextBox box, string title)
        {
            Button b = new() { Content = "..." };
            b.Click += async (_, _) =>
            {
                IStorageFolder start = await StorageProvider.TryGetFolderFromPathAsync(MachineProfile.DataFolder);
                IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, SuggestedStartLocation = start });
                string path = folders.FirstOrDefault()?.LocalPath();
                if (path != null)
                    box.Text = ShortData(path, "");
            };
            return b;
        }
        Grid size = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), Margin = new Thickness(28, 0, 0, 0) };
        TextBlock sizeLabel = new() { Text = Lang.T("Settings.Rsf3UsbSize"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        Grid.SetColumn(_rsf3Size, 1);
        size.Children.Add(sizeLabel);
        size.Children.Add(_rsf3Size);
        foreach (CheckBox c in new[] { _rsf3Ram, _rsf3KeepAmsdos, _rsf3Network })
            c.Margin = new Thickness(28, 0, 0, 0);
        // the network card of the PC used by its Wi-Fi, as for the M4, the Net4CPC and the Cyboard (with the Wi-Fi checked)
        Grid network = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(56, 0, 0, 0) };
        TextBlock cardLabel = new() { Text = Lang.T("Settings.M4NetworkCard"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2) };
        _rsf3Card.Margin = new Thickness(0, 2);
        Grid.SetColumn(_rsf3Card, 1);
        network.Children.Add(cardLabel);
        network.Children.Add(_rsf3Card);
        void EnableCard() => network.IsEnabled = _rsf3Network.IsChecked == true;
        _rsf3Network.IsCheckedChanged += (_, _) => EnableCard();
        EnableCard();
        StackPanel panel = new()
        {
            Spacing = 2,
            Children =
            {
                FileRow(Lang.T("Settings.Rsf3Usb"), _rsf3Usb, BrowseFolder(_rsf3Usb, Lang.T("Settings.Rsf3UsbTitle"))),
                size,
                FileRow(Lang.T("Settings.Rsf3Sd"), _rsf3Sd, BrowseFolder(_rsf3Sd, Lang.T("Settings.Rsf3SdTitle"))),
                Hint(Lang.T("Settings.Rsf3FoldersHint")),
                _rsf3Ram,
                _rsf3KeepAmsdos,
                _rsf3Network,
                network,
                Hint(Lang.T("Settings.Rsf3Hint")),
            },
        };
        void Enable() => panel.IsEnabled = _rsf3.IsChecked == true;
        _rsf3.IsCheckedChanged += (_, _) => Enable();
        Enable();
        return panel;
    }

    /// <summary>OK: the RSF3 into the profile.</summary>
    void SaveRsf3()
    {
        _p.Rsf3 = _rsf3.IsChecked == true;
        _p.Rsf3UsbFolder = Clean(_rsf3Usb.Text, MachineProfile.DefaultRsf3UsbFolder);
        _p.Rsf3SdFolder = Clean(_rsf3Sd.Text, MachineProfile.DefaultRsf3SdFolder);
        _p.Rsf3UsbDiskMB = Symbiface2Sizes[Math.Clamp(_rsf3Size.SelectedIndex, 0, Symbiface2Sizes.Length - 1)];
        _p.Rsf3Ram = _rsf3Ram.IsChecked == true;
        _p.Rsf3KeepAmsdos = _rsf3KeepAmsdos.IsChecked == true;
        _p.Rsf3Network = _rsf3Network.IsChecked == true;
        _p.Rsf3NetworkCard = _rsf3Card.SelectedIndex > 0 && _rsf3Card.SelectedIndex < _rsf3CardIds.Count ? _rsf3CardIds[_rsf3Card.SelectedIndex] : "";
    }

    public CheckBox Rsf3ForTest => _rsf3;
}
