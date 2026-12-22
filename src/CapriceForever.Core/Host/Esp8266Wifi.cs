// CapriceForever.Core - ESP8266 WiFi module (AT firmware 1.7) on the serial port of the USIfAC II, made by the network
// of the PC: the network card chosen in the settings (none: that of the system) is its WiFi. Joining an access point
// (AT+CWJAP) always works; the connections (AT+CIPSTART, "TCP" or "UDP") and the server (AT+CIPSERVER) are those of
// the PC. Normal mode (data "+IPD,...") and passthrough mode (AT+CIPMODE=1 then AT+CIPSEND: the bytes go as they come,
// a packet "+++" alone ends it), one or several connections (AT+CIPMUX). The answers to the commands come at once; the
// data received in the background are given to the board at each frame (Tick), at the speed of the serial port.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CapriceForever.Core.Host;

public sealed class Esp8266Wifi : IUsifacSerialModule
{
    const int Links = 5;

    readonly string _interfaceId;
    readonly Action<byte> _send;
    readonly Link[] _links = new Link[Links];
    readonly StringBuilder _line = new();
    readonly List<byte> _sendData = [];               // AT+CIPSEND=n: the bytes awaited
    readonly List<byte> _passthrough = [];            // passthrough mode: the bytes of the frame
    readonly Queue<byte> _out = new();                // answers and data to the board
    bool _echo = true, _mux, _passMode, _passOn, _joined;
    int _sendLeft = -1, _sendLink;
    string _ssid = "";
    Socket _server;
    CancellationTokenSource _serverCancel;

    /// <summary>A connection (link id 0-4).</summary>
    sealed class Link
    {
        public Socket Socket;
        public string Type = "TCP";
        public string Host = "";
        public int Port, LocalPort;
        public bool Server;                               // accepted by AT+CIPSERVER
        public Task<Exception> Connecting;                // AT+CIPSTART running
        public readonly ConcurrentQueue<byte[]> Received = new();
        public byte[] Pending;                            // the rest of a received block
        public int PendingAt;
        public volatile bool Closed;                      // closed by the other side
        public CancellationTokenSource Cancel = new();
    }

    /// <summary>Module whose network is the card <paramref name="interfaceId"/> ("" or null: that of the system).</summary>
    public Esp8266Wifi(string interfaceId, Action<byte> send)
    {
        _interfaceId = string.IsNullOrWhiteSpace(interfaceId) ? null : interfaceId;
        _send = send;
    }

    public void Dispose() => Reset();

    /// <summary>Power on: no connection, echo on, not joined.</summary>
    public void Reset()
    {
        for (int i = 0; i < Links; i++)
            CloseLink(i, false);
        StopServer();
        _echo = true;
        _mux = _passMode = _passOn = _joined = false;
        _sendLeft = -1;
        _line.Clear();
        _out.Clear();
        _passthrough.Clear();
    }

    // ------------------------------------------------------------------ serial port
    /// <summary>A byte sent by the CPC.</summary>
    public void Write(byte b)
    {
        if (_passOn)
        {
            _passthrough.Add(b);
            return;
        }
        if (_sendLeft > 0)
        {
            _sendData.Add(b);
            if (--_sendLeft == 0)
                SendData();
            return;
        }
        if (_echo)
            _out.Enqueue(b);
        if (b == '\n')
        {
            string line = _line.ToString().Trim('\r', '\n', ' ', '\0');
            _line.Clear();
            Command(line);
        }
        else if (_line.Length < 512)
            _line.Append((char)b);
    }

    /// <summary>
    /// At each frame: the answers and the data received, at most <paramref name="budget"/> bytes of data (the speed of
    /// the serial port); the bytes of the passthrough mode sent.
    /// </summary>
    public void Tick(int budget, int baud)
    {
        if (_passOn && _passthrough.Count > 0)
        {
            byte[] packet = [.. _passthrough];
            _passthrough.Clear();
            if (packet.Length == 3 && packet[0] == '+' && packet[1] == '+' && packet[2] == '+')
                _passOn = false;                            // "+++": back to the AT commands
            else
                SendTo(0, packet);
        }
        for (int i = 0; i < Links; i++)
        {
            Link l = _links[i];
            if (l == null)
                continue;
            if (l.Connecting is { IsCompleted: true } done)
            {
                l.Connecting = null;
                if (done.Result == null)
                {
                    // a connection of the server: only "id,CONNECT"
                    Text(l.Server ? $"{i},CONNECT\r\n" : _mux ? $"{i},CONNECT\r\n\r\nOK\r\n" : "CONNECT\r\n\r\nOK\r\n");
                    StartReceive(l);
                }
                else
                {
                    _links[i] = null;
                    Text(done.Result is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData }
                        ? "DNS Fail\r\n\r\nERROR\r\n" : "ERROR\r\nCLOSED\r\n");
                }
                continue;
            }
            if (l.Connecting != null)
                continue;
            while (budget > 0 && Next(l) is { } data)
            {
                int n = Math.Min(data.Length, budget);
                byte[] part = data.AsSpan(0, n).ToArray();
                l.PendingAt += n;
                if (l.PendingAt >= l.Pending.Length)
                    l.Pending = null;
                budget -= n;
                if (!_passOn)
                    Text(_mux ? $"\r\n+IPD,{i},{n}:" : $"\r\n+IPD,{n}:");
                foreach (byte b in part)
                    _out.Enqueue(b);
            }
            if (l.Closed && l.Pending == null && l.Received.IsEmpty)
            {
                CloseLink(i, false);
                Text(_mux ? $"{i},CLOSED\r\n" : "CLOSED\r\n");
            }
        }
        Flush();
    }

    /// <summary>The data of a connection not yet given (the rest of the last block, or the next one).</summary>
    static byte[] Next(Link l)
    {
        if (l.Pending == null)
        {
            if (!l.Received.TryDequeue(out byte[] block))
                return null;
            l.Pending = block;
            l.PendingAt = 0;
        }
        return l.Pending.AsSpan(l.PendingAt).ToArray();
    }

    void Text(string s)
    {
        foreach (char c in s)
            _out.Enqueue((byte)c);
    }

    void Flush()
    {
        while (_out.Count > 0)
            _send(_out.Dequeue());
    }

    void Reply(string s)
    {
        Text(s);
        Flush();
    }

    void Ok() => Reply("\r\nOK\r\n");

    void Error() => Reply("\r\nERROR\r\n");

    // ------------------------------------------------------------------ AT commands
    /// <summary>The parameters of "AT+CMD=a,"b",c" (quotes taken off).</summary>
    static List<string> Args(string s)
    {
        List<string> args = [];
        StringBuilder cur = new();
        bool quoted = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && quoted && i + 1 < s.Length)
                cur.Append(s[++i]);
            else if (c == '"')
                quoted = !quoted;
            else if (c == ',' && !quoted)
            {
                args.Add(cur.ToString());
                cur.Clear();
            }
            else
                cur.Append(c);
        }
        args.Add(cur.ToString());
        return args;
    }

    void Command(string line)
    {
        int at = line.IndexOf("AT", StringComparison.OrdinalIgnoreCase);
        if (line.Length == 0)
            return;
        if (at < 0)
        {
            Error();
            return;
        }
        line = line[at..];
        string upper = line.ToUpperInvariant();
        if (upper == "AT")
        {
            Ok();
            return;
        }
        if (upper is "ATE0" or "ATE1")
        {
            _echo = upper == "ATE1";
            Ok();
            return;
        }
        if (!upper.StartsWith("AT+"))
        {
            Error();
            return;
        }
        int eq = line.IndexOf('=');
        string name = (eq < 0 ? upper[3..] : upper[3..eq]).TrimEnd('?');
        bool query = eq < 0 && upper.EndsWith('?');
        List<string> args = eq < 0 ? [] : Args(line[(eq + 1)..]);
        // AT+CWMODE_CUR, AT+CWJAP_DEF...: as the command
        string baseName = name.EndsWith("_CUR") || name.EndsWith("_DEF") ? name[..^4] : name;
        switch (baseName)
        {
            case "RST":
                Ok();
                Reset();
                Reply("\r\nready\r\n");
                break;
            case "GMR":
                Reply("AT version:1.7.4.0(May 11 2020 19:13:04)\r\nSDK version:3.0.4(9532ceb)\r\n" +
                      "compile time:May 27 2020 10:12:17\r\nBin version(Wroom 02):1.7.4\r\n\r\nOK\r\n");
                break;
            case "CWMODE":
                Reply(query ? "+" + name + ":1\r\n\r\nOK\r\n" : "\r\nOK\r\n");
                break;
            case "CWJAP":
                if (query)
                    Reply(_joined ? $"+{name}:\"{_ssid}\",\"00:00:00:00:00:00\",1,-50\r\n\r\nOK\r\n" : "No AP\r\n\r\nOK\r\n");
                else
                {
                    _ssid = args.Count > 0 ? args[0] : "";
                    Reply((_joined ? "WIFI DISCONNECT\r\n" : "") + "WIFI CONNECTED\r\nWIFI GOT IP\r\n\r\nOK\r\n");
                    _joined = true;
                }
                break;
            case "CWQAP":
                _joined = false;
                Reply("\r\nOK\r\nWIFI DISCONNECT\r\n");
                break;
            case "CWLAP":
                Reply($"+CWLAP:(3,\"{(_ssid.Length > 0 ? _ssid : "CAPRICE")}\",-50,\"00:00:00:00:00:00\",1)\r\n\r\nOK\r\n");
                break;
            case "CIFSR":
            case "CIPSTA":
            case "CIPSTAMAC":
                (IPAddress ip, byte[] mac) = M4Network.CardInfo(_interfaceId);
                string macText = string.Join(":", mac.Select(b => b.ToString("x2")));
                Reply(baseName switch
                {
                    "CIFSR" => $"+CIFSR:STAIP,\"{ip}\"\r\n+CIFSR:STAMAC,\"{macText}\"\r\n\r\nOK\r\n",
                    "CIPSTA" => $"+{name}:ip:\"{ip}\"\r\n\r\nOK\r\n",
                    _ => $"+{name}:\"{macText}\"\r\n\r\nOK\r\n",
                });
                break;
            case "CIPMUX":
                if (query)
                    Reply($"+CIPMUX:{(_mux ? 1 : 0)}\r\n\r\nOK\r\n");
                else
                {
                    _mux = args.Count > 0 && args[0].Trim() == "1";
                    Ok();
                }
                break;
            case "CIPMODE":
                if (query)
                    Reply($"+CIPMODE:{(_passMode ? 1 : 0)}\r\n\r\nOK\r\n");
                else
                {
                    _passMode = args.Count > 0 && args[0].Trim() == "1";
                    Ok();
                }
                break;
            case "CIPSTART":
                Start(args);
                break;
            case "CIPSEND":
                Send(args);
                break;
            case "CIPCLOSE":
                int id = _mux && args.Count > 0 && int.TryParse(args[0], out int n) ? n : 0;
                if (id == 5)
                {
                    for (int i = 0; i < Links; i++)
                        CloseLink(i, true);
                    Ok();
                }
                else if (id is >= 0 and < Links && _links[id] != null)
                {
                    CloseLink(id, true);
                    Reply(_mux ? $"{id},CLOSED\r\n\r\nOK\r\n" : "CLOSED\r\n\r\nOK\r\n");
                }
                else
                    Error();
                break;
            case "CIPSTATUS":
                Status();
                break;
            case "CIPSERVER":
                Server(args);
                break;
            case "CIPDOMAIN":
                try
                {
                    IPAddress address = Dns.GetHostAddresses(args.FirstOrDefault() ?? "").First(a => a.AddressFamily == AddressFamily.InterNetwork);
                    Reply($"+CIPDOMAIN:{address}\r\n\r\nOK\r\n");
                }
                catch (Exception)
                {
                    Reply("DNS Fail\r\n\r\nERROR\r\n");
                }
                break;
            case "PING":
                try
                {
                    using System.Net.NetworkInformation.Ping ping = new();
                    System.Net.NetworkInformation.PingReply r = ping.Send(args.FirstOrDefault() ?? "", 2000);
                    Reply(r.Status == System.Net.NetworkInformation.IPStatus.Success ? $"+{Math.Max(1, r.RoundtripTime)}\r\n\r\nOK\r\n" : "+timeout\r\n\r\nERROR\r\n");
                }
                catch (Exception)
                {
                    Reply("+timeout\r\n\r\nERROR\r\n");
                }
                break;
            case "UART":
            case "CWDHCP":
            case "CWAUTOCONN":
            case "CWHOSTNAME":
            case "CIPSTO":
            case "CIPDINFO":
            case "CIPDNS":
            case "CIPRECVMODE":
            case "SLEEP":
            case "SYSSTORE":
            case "RESTORE":
            case "CIPSSLSIZE":
            case "CWSTARTSMART":
            case "CWSTOPSMART":
                Ok();
                break;
            default:
                Error();
                break;
        }
    }

    /// <summary>AT+CIPSTART=[id,]"TCP"|"UDP","host",port[,...]: the connection runs in the background.</summary>
    void Start(List<string> args)
    {
        int id = 0;
        if (_mux)
        {
            if (args.Count == 0 || !int.TryParse(args[0], out id) || id is < 0 or >= Links)
            {
                Error();
                return;
            }
            args.RemoveAt(0);
        }
        if (args.Count < 3 || !int.TryParse(args[2].Trim(), out int port))
        {
            Error();
            return;
        }
        string type = args[0].Trim().ToUpperInvariant();
        if (type is not ("TCP" or "UDP"))
        {
            Error();
            return;
        }
        if (_links[id] != null)
        {
            Reply("ALREADY CONNECTED\r\n\r\nERROR\r\n");
            return;
        }
        Link l = new() { Type = type, Host = args[1].Trim(), Port = port };
        if (type == "UDP" && args.Count > 3 && int.TryParse(args[3].Trim(), out int local))
            l.LocalPort = local;
        _links[id] = l;
        l.Connecting = Connect(l);
    }

    async Task<Exception> Connect(Link l)
    {
        try
        {
            IPAddress[] addresses = IPAddress.TryParse(l.Host, out IPAddress ip) ? [ip] : await Dns.GetHostAddressesAsync(l.Host);
            IPAddress remote = addresses.First(a => a.AddressFamily == AddressFamily.InterNetwork);
            bool udp = l.Type == "UDP";
            Socket s = new(AddressFamily.InterNetwork, udp ? SocketType.Dgram : SocketType.Stream, udp ? ProtocolType.Udp : ProtocolType.Tcp);
            IPAddress bind = M4Network.BindAddress(_interfaceId);
            if (bind != null || l.LocalPort != 0)
                s.Bind(new IPEndPoint(bind ?? IPAddress.Any, l.LocalPort));
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(l.Cancel.Token);
            timeout.CancelAfter(10000);
            await s.ConnectAsync(new IPEndPoint(remote, l.Port), timeout.Token);
            l.Socket = s;
            l.LocalPort = ((IPEndPoint)s.LocalEndPoint).Port;
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <summary>The data of a connection, read in the background.</summary>
    static void StartReceive(Link l)
    {
        Socket s = l.Socket;
        CancellationToken token = l.Cancel.Token;
        _ = Task.Run(async () =>
        {
            byte[] buffer = new byte[4096];
            try
            {
                while (!token.IsCancellationRequested)
                {
                    int n = await s.ReceiveAsync(buffer, SocketFlags.None, token);
                    if (n <= 0 && l.Type == "TCP")
                        break;
                    if (n > 0)
                        l.Received.Enqueue(buffer[..n]);
                }
            }
            catch (Exception)
            {
            }
            l.Closed = true;
        }, token);
    }

    /// <summary>AT+CIPSEND: passthrough mode (no parameter), or [id,]length then the bytes.</summary>
    void Send(List<string> args)
    {
        if (args.Count == 0)
        {
            if (!_passMode || _mux || _links[0]?.Socket == null)
            {
                Error();
                return;
            }
            Reply("\r\nOK\r\n\r\n>");
            _passOn = true;
            _passthrough.Clear();
            return;
        }
        int id = 0, at = 0;
        if (_mux)
        {
            if (!int.TryParse(args[0], out id))
            {
                Error();
                return;
            }
            at = 1;
        }
        if (args.Count <= at || !int.TryParse(args[at].Trim(), out int length) || length is <= 0 or > 2048
            || id is < 0 or >= Links || _links[id]?.Socket == null)
        {
            Error();
            return;
        }
        Reply("\r\nOK\r\n> ");
        _sendLink = id;
        _sendLeft = length;
        _sendData.Clear();
    }

    void SendData()
    {
        _sendLeft = -1;
        bool sent = SendTo(_sendLink, [.. _sendData]);
        Reply($"\r\nRecv {_sendData.Count} bytes\r\n\r\n{(sent ? "SEND OK" : "SEND FAIL")}\r\n");
        _sendData.Clear();
    }

    bool SendTo(int id, byte[] data)
    {
        Socket s = _links[id]?.Socket;
        if (s == null)
            return false;
        try
        {
            s.Send(data);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    void CloseLink(int id, bool byCpc)
    {
        Link l = _links[id];
        if (l == null)
            return;
        _links[id] = null;
        l.Cancel.Cancel();
        try
        {
            l.Socket?.Shutdown(SocketShutdown.Both);
        }
        catch (Exception)
        {
        }
        l.Socket?.Dispose();
        if (byCpc && id == 0)
            _passOn = false;
    }

    /// <summary>AT+CIPSTATUS: 2 joined, 3 connected, 4 disconnected, 5 not joined; then the connections.</summary>
    void Status()
    {
        StringBuilder sb = new();
        bool any = _links.Any(l => l?.Socket != null);
        sb.Append("STATUS:").Append(!_joined ? 5 : any ? 3 : 2).Append("\r\n");
        for (int i = 0; i < Links; i++)
            if (_links[i] is { Socket: not null } l)
                sb.Append($"+CIPSTATUS:{i},\"{l.Type}\",\"{(l.Socket.RemoteEndPoint as IPEndPoint)?.Address}\",{l.Port},{l.LocalPort},{(l.Server ? 1 : 0)}\r\n");
        sb.Append("\r\nOK\r\n");
        Reply(sb.ToString());
    }

    /// <summary>AT+CIPSERVER=1[,port] (with AT+CIPMUX=1): the connections that come get the free link ids.</summary>
    void Server(List<string> args)
    {
        bool on = args.Count > 0 && args[0].Trim() == "1";
        if (!on)
        {
            StopServer();
            Ok();
            return;
        }
        if (!_mux)
        {
            Error();
            return;
        }
        int port = args.Count > 1 && int.TryParse(args[1].Trim(), out int p) ? p : 333;
        StopServer();
        try
        {
            Socket s = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            s.Bind(new IPEndPoint(M4Network.BindAddress(_interfaceId) ?? IPAddress.Any, port));
            s.Listen(5);
            _server = s;
            _serverCancel = new CancellationTokenSource();
            CancellationToken token = _serverCancel.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        Socket client = await s.AcceptAsync(token);
                        Link l = new() { Socket = client, Server = true, Port = ((IPEndPoint)client.RemoteEndPoint).Port, LocalPort = port };
                        l.Connecting = Task.FromResult<Exception>(null);
                        lock (_links)
                        {
                            int free = Array.IndexOf(_links, null);
                            if (free < 0)
                                client.Dispose();
                            else
                                _links[free] = l;
                        }
                    }
                }
                catch (Exception)
                {
                }
            }, token);
            Ok();
        }
        catch (Exception)
        {
            Error();
        }
    }

    void StopServer()
    {
        _serverCancel?.Cancel();
        _server?.Dispose();
        _server = null;
    }
}
