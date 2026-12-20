// Réseau > Créer une partie / Rejoindre une partie: two players, each on his computer, play the same game (see
// Core/Host/CpcMachine.Net.cs and Core/Net/NetLink.cs). The host waits for the other player, sends him the whole
// state of its machine, and both machines start again from that state; then each one plays with his own keyboard
// and joysticks, the keys of the two players go to the two CPCs.
// Only the host changes the machine: its disks, tape, resets, STOP of the Multiface II go to the two machines (at
// the same frame, CpcMachine.Net.cs); a snapshot, a cartridge or other settings restart its machine, and its whole
// state is sent again (NetResyncAfter). The speed is that of the host (the maximum speed is refused: the two
// machines must go at the same speed); the sound (volume, cut) stays that of each player.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using CapriceForever.Core.Host;
using CapriceForever.Core.Net;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    NetLink _net;
    int _speedBeforeNet;            // guest: its own speed, back at the end of the game

    /// <summary>A network game is going on (the actions that would make the two machines different are refused).</summary>
    public bool InNetGame => _net != null;

    void InitNet() => UpdateNetMenu();

    void UpdateNetMenu()
    {
        NetHostItem.IsEnabled = NetJoinItem.IsEnabled = _net == null;
        NetLeaveItem.IsEnabled = _net != null;
    }

    /// <summary>Guest of a network game: the action on the machine is refused (message), true (only the host does it).</summary>
    bool NetRefuses()
    {
        if (_net == null || _net.IsHost)
            return false;
        ShowMessage(Lang.T("Menu.Network"), Lang.T("Net.HostOnly"));
        return true;
    }

    /// <summary>During a network game: the action is refused on both sides (message), true.</summary>
    bool NetRefusesAll()
    {
        if (_net == null)
            return false;
        ShowMessage(Lang.T("Menu.Network"), Lang.T("Net.NotDuringGame"));
        return true;
    }

    /// <summary>
    /// Host of a network game: <paramref name="then"/> (the end of a restart of the machine: snapshot, cartridge,
    /// settings) is followed by the sending of the whole new machine; both sides start again from it.
    /// </summary>
    Action<CpcMachine> NetResyncAfter(Action<CpcMachine> then)
    {
        if (_net?.IsHost != true)
            return then;
        return m =>
        {
            try
            {
                then?.Invoke(m);
            }
            finally
            {
                NetResyncNow(m);
            }
        };
    }

    /// <summary>Host of a network game (emulation thread): the machine as it is now is sent again (snapshot loaded...).</summary>
    void NetResyncNow(CpcMachine m)
    {
        NetLink link = _net;
        if (link?.IsHost != true || link.IsClosed)
            return;
        m.StopNetGame();
        byte[] state = m.SaveNetState();
        link.Resync(state);
        Dispatcher.UIThread.Post(async () =>
        {
            if (_net != link)
                return;
            try
            {
                await StartNetGame(link, state, resync: true);
            }
            catch (Exception ex)
            {
                ShowMessage(Lang.T("Menu.Network"), ex.Message);
            }
        });
    }

    string NetStatus() => _net == null ? "" :
        "  " + Lang.F(_net.IsHost ? "Net.StatusHost" : "Net.StatusGuest", _net.PeerAddress) +
        (_net.Waiting ? " " + Lang.T("Net.StatusWaiting") : "") +
        (_net.DesyncFrame >= 0 ? " " + Lang.T("Net.StatusDesync") : "");

    // ------------------------------------------------------------------ menu
    async void OnNetHost(object sender, RoutedEventArgs e)
    {
        if (_net != null)
            return;
        string addresses = string.Join(", ", NetLink.LocalAddresses());
        await NetDialog(Lang.T("Net.CreateTitle"),
            Lang.F("Net.CreateText", string.IsNullOrEmpty(addresses) ? "?" : addresses),
            askAddress: false, Lang.T("Net.Wait"),
            async (address, port, cancel, status) =>
            {
                status(Lang.F("Net.WaitingOnPort", port));
                byte[] state = null;
                NetLink link = await NetLink.HostAsync(port, async () =>
                {
                    status(Lang.T("Net.SendingState"));
                    state = await _runner.InvokeAsync(m => m.SaveNetState());
                    return state ?? throw new InvalidOperationException(Lang.T("Net.NoMachine"));
                }, cancel);
                _settings.NetPort = port;
                _settings.Save();
                await StartNetGame(link, state);
            });
    }

    async void OnNetJoin(object sender, RoutedEventArgs e)
    {
        if (_net != null)
            return;
        await NetDialog(Lang.T("Net.JoinTitle"), Lang.T("Net.JoinText"), askAddress: true, Lang.T("Net.Join"),
            async (address, port, cancel, status) =>
            {
                status(Lang.F("Net.Connecting", address, port));
                (NetLink link, byte[] state) = await NetLink.JoinAsync(address, port, cancel);
                _settings.NetAddress = address;
                _settings.NetPort = port;
                _settings.Save();
                await StartNetGame(link, state);
            });
    }

    void OnNetLeave(object sender, RoutedEventArgs e) => LeaveNetGame();

    /// <summary>Réseau > Remapper les touches envoyées (saved; applied at once if a game is going on).</summary>
    async void OnNetRemap(object sender, RoutedEventArgs e) => await OpenNetRemap();

    public async Task OpenNetRemap(Action<NetRemapWindow> test = null)
    {
        int layout = (_profile?.Device ?? -1) switch
        {
            Core.Native.CPC_MODEL_464_FR or Core.Native.CPC_MODEL_664_FR or Core.Native.CPC_MODEL_6128_FR
                or Core.Native.PLUS_MODEL_464_FR or Core.Native.PLUS_MODEL_6128_FR => 1,
            Core.Native.CPC_MODEL_464_SP or Core.Native.CPC_MODEL_6128_SP
                or Core.Native.PLUS_MODEL_464_SP or Core.Native.PLUS_MODEL_6128_SP => 2,
            _ => 0,
        };
        ReleaseAllKeys();
        NetRemapWindow dlg = new(_settings.NetRemap, layout, _settings.KeyboardJoystick,
            () => _runner.InvokeAsync(m => m.LocalKeys()))
        {
            Icon = Icon
        };
        if (test != null)
            dlg.Opened += (_, _) => Dispatcher.UIThread.Post(() => test(dlg));
        await dlg.ShowDialog(this);
        if (dlg.Result != null)
        {
            _settings.NetRemap = dlg.Result;
            _settings.Save();
            List<(byte From, byte To)> active = NetRemapWindow.Active(dlg.Result);
            _runner.Post(m => m.SetNetRemap(active));
        }
        Screen.Focus();
    }

    /// <summary>This player leaves the game (the other one is told); the machine goes on alone.</summary>
    public void LeaveNetGame()
    {
        NetLink link = _net;
        if (link == null)
            return;
        _net = null;
        link.Leave();
        _runner.Post(m => m.StopNetGame());
        NetGameOver(link);
    }

    /// <summary>End of the game on this side: the speed of the emulation is free again (the guest finds its own).</summary>
    void NetGameOver(NetLink link)
    {
        _runner.NoFastMode = false;
        if (!link.IsHost)
            SetSpeed(_speedBeforeNet);
        UpdateNetMenu();
        UpdateStatus();
    }

    // ------------------------------------------------------------------ game
    /// <summary>The machine of this side starts again from the state of the host (the host too: same way, same state).</summary>
    async Task StartNetGame(NetLink link, byte[] state, bool resync = false)
    {
        CpcMachine.Snr2File f;
        try
        {
            f = CpcMachine.Snr2File.Read(state);
        }
        catch (Exception)
        {
            link.Leave();
            throw;
        }
        await StopSnr();
        ReleaseAllKeys();
        if (!link.IsHost)
        {
            // the disks of the host, not those of this computer: nothing to write back here
            _diskPaths[0] = _diskPaths[1] = null;
            _tapePath = null;
        }
        if (!resync)
        {
            _net = link;
            link.Desynchronized += frame => Dispatcher.UIThread.Post(() =>
            {
                Flash(Lang.T("Net.Desync"));
                UpdateStatus();
            });
            // no maximum speed: the two machines go at the speed of the host
            _runner.Turbo = false;
            TurboItem.IsChecked = false;
            _runner.NoFastMode = true;
            if (link.IsHost)
                link.SendSpeed(_settings.SpeedPercent);
            else
            {
                _speedBeforeNet = _settings.SpeedPercent;
                link.SpeedChanged += percent => Dispatcher.UIThread.Post(() =>
                {
                    if (_net == link)
                        ApplyHostSpeed(percent);
                });
            }
        }
        _runner.Restart(f.Settings, m =>
        {
            m.RunFrame();
            m.RunFrame();
            m.LoadNetState(f);
            m.NetGameEnded += reason => Dispatcher.UIThread.Post(() => OnNetGameEnded(link, reason));
            // the host restarted its machine: this one starts again from it
            m.NetStateReceived += s => Dispatcher.UIThread.Post(async () =>
            {
                if (_net != link)
                    return;
                try
                {
                    await StartNetGame(link, s, resync: true);
                }
                catch (Exception ex)
                {
                    LeaveNetGame();
                    ShowMessage(Lang.T("Menu.Network"), ex.Message);
                }
            });
            m.SetNetRemap(NetRemapWindow.Active(_settings.NetRemap));
            m.StartNetGame(link);
        });
        UpdateNetMenu();
        UpdateStatus();
        Screen.Focus();
    }

    /// <summary>The game ended by itself (the other player left, link lost).</summary>
    void OnNetGameEnded(NetLink link, string reason)
    {
        if (_net != link)
            return;            // left by this player
        _net = null;
        NetGameOver(link);
        ShowMessage(Lang.T("Menu.Network"), Lang.F("Net.Ended", reason));
    }

    /// <summary>Guest: the speed chosen by the host (its own comes back at the end of the game).</summary>
    void ApplyHostSpeed(int percent)
    {
        int mine = _speedBeforeNet;
        SetSpeed(percent);
        _speedBeforeNet = mine;
    }

    // ------------------------------------------------------------------ dialog box
    /// <summary>
    /// Address (guest) and port, then the button runs <paramref name="run"/> (its progress in the box; Annuler stops
    /// it); the box closes when it succeeds, and shows its error otherwise.
    /// </summary>
    Task NetDialog(string title, string text, bool askAddress, string action,
        Func<string, int, CancellationToken, Action<string>, Task> run)
    {
        TaskCompletionSource done = new();
        TextBox address = new() { Text = _settings.NetAddress ?? "", Watermark = "192.168.1.20", MinWidth = 220 };
        NumericUpDown port = new()
        {
            Value = _settings.NetPort is > 0 and < 65536 ? _settings.NetPort : NetLink.DefaultPort,
            Minimum = 1,
            Maximum = 65535,
            Increment = 1,
            FormatString = "0",
            MinWidth = 140,
        };
        TextBlock status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 20 };
        Button go = new() { Content = action, MinWidth = 110, IsDefault = true };
        Button cancel = new() { Content = Lang.T("Main.Cancel"), MinWidth = 110, IsCancel = true };
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 8, ColumnSpacing = 12 };
        void Row(int row, string label, Control c)
        {
            TextBlock t = new() { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(t, row);
            Grid.SetRow(c, row);
            Grid.SetColumn(c, 1);
            grid.Children.Add(t);
            grid.Children.Add(c);
        }
        if (askAddress)
            Row(0, Lang.T("Net.Address"), address);
        Row(1, Lang.T("Net.Port"), port);
        Window dlg = new()
        {
            Icon = Icon,
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                MaxWidth = 520,
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    grid,
                    status,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { go, cancel } },
                },
            },
        };
        CancellationTokenSource running = null;
        go.Click += async (_, _) =>
        {
            string host = address.Text?.Trim() ?? "";
            if (askAddress && host.Length == 0)
            {
                status.Text = Lang.T("Net.GiveAddress");
                return;
            }
            running = new CancellationTokenSource();
            go.IsEnabled = address.IsEnabled = port.IsEnabled = false;
            try
            {
                await run(host, (int)(port.Value ?? NetLink.DefaultPort), running.Token,
                    s => Dispatcher.UIThread.Post(() => status.Text = s));
                running = null;
                dlg.Close();
            }
            catch (Exception ex)
            {
                bool cancelled = running?.IsCancellationRequested == true;
                running = null;
                go.IsEnabled = address.IsEnabled = port.IsEnabled = true;
                status.Text = cancelled ? "" : Lang.F("Net.Failed", ex.Message);
            }
        };
        cancel.Click += (_, _) =>
        {
            if (running != null)
                running.Cancel();
            else
                dlg.Close();
        };
        dlg.Closed += (_, _) =>
        {
            running?.Cancel();
            done.TrySetResult();
        };
        dlg.ShowDialog(this);
        return done.Task;
    }

    // ------------------------------------------------------------------ tests
    public Task HostNetGameForTest(int port) => NetHostForTest(port);
    async Task NetHostForTest(int port)
    {
        byte[] state = null;
        NetLink link = await NetLink.HostAsync(port, async () => state = await _runner.InvokeAsync(m => m.SaveNetState()), CancellationToken.None);
        await StartNetGame(link, state);
    }
    public async Task JoinNetGameForTest(string address, int port)
    {
        (NetLink link, byte[] state) = await NetLink.JoinAsync(address, port, CancellationToken.None);
        await StartNetGame(link, state);
    }
    public NetLink NetLinkForTest => _net;
}
