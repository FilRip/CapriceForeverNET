// CapriceForever.Core - The network of the M4 Board, made by the network of the PC (its WiFi is not emulated): the
// sockets TCP (C_NETSOCKET...), the name lookups (C_NETHOSTIP), the downloads (C_HTTPGET, C_HTTPGETMEM), the network
// status (C_NETSTAT, C_GETNETWORK). The connections go out by the network card chosen in the settings (its address);
// none chosen: the one of the system.
// The connections and receptions run in the background: their state is given to the CPC by the socket table of the
// ROM (sock_info, see CpcMachine.M4.cs), refreshed at each frame and each command.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CapriceForever.Core.Host;

public sealed class M4Network : IDisposable
{
    // status of a socket (sock_info)
    public const byte StatusIdle = 0, StatusConnecting = 1, StatusSending = 2, StatusRemoteClosed = 3, StatusAccepting = 4,
        StatusLookup = 5, StatusError = 0xF0;
    // last command (sock_info)
    const byte LastSend = 1, LastLookup = 2, LastConnect = 3, LastAccept = 4, LastReceive = 5, LastError = 6;

    const int ReceiveBufferMax = 0x10000;

    readonly string _interfaceId;
    readonly M4Socket[] _sockets = new M4Socket[5];         // 0: name lookups, 1-4: sockets of the CPC
    byte[] _httpBuffer = [];

    sealed class M4Socket
    {
        public Socket Socket;                                  // the connection (or the listening socket before accept)
        public Socket Listener;
        public volatile byte Status;
        public volatile byte LastCommand;
        public readonly List<byte> Received = [];
        public byte[] Address = new byte[4];                  // as the CPC gives it (last byte first)
        public ushort Port;
        public CancellationTokenSource Cancel = new();
    }

    /// <summary>Network of the PC by the card <paramref name="interfaceId"/> (null or empty: the one of the system).</summary>
    public M4Network(string interfaceId)
    {
        _interfaceId = string.IsNullOrWhiteSpace(interfaceId) ? null : interfaceId;
        _sockets[0] = new M4Socket();
    }

    // ------------------------------------------------------------------ network cards
    /// <summary>The network cards of the PC that work (up, with an IPv4 address): id, name to show.</summary>
    public static List<(string Id, string Name)> Interfaces()
    {
        List<(string, string)> list = [];
        try
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                IPAddress ip = IPv4(n);
                if (ip == null)
                    continue;
                string description = n.Description != n.Name && !string.IsNullOrEmpty(n.Description) ? $" - {n.Description}" : "";
                list.Add((n.Id, $"{n.Name}{description} ({ip})"));
            }
        }
        catch (Exception)
        {
        }
        return list;
    }

    static IPAddress IPv4(NetworkInterface n)
    {
        try
        {
            return n.GetIPProperties().UnicastAddresses.Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The card chosen (null: none chosen, or not there any more).</summary>
    NetworkInterface Card()
    {
        if (_interfaceId == null)
            return null;
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == _interfaceId);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The card used: the one chosen, or the one of the default route (the first that works).</summary>
    NetworkInterface UsedCard()
    {
        NetworkInterface card = Card();
        if (card != null)
            return card;
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && IPv4(n) != null)
                .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                .FirstOrDefault();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Local address of the connections: that of the card chosen, null for the system.</summary>
    IPAddress LocalAddress() => Card() is NetworkInterface n ? IPv4(n) : null;

    /// <summary>Local address of the connections by the card <paramref name="interfaceId"/>: null for the system.</summary>
    public static IPAddress BindAddress(string interfaceId) => new M4Network(interfaceId).LocalAddress();

    /// <summary>Address and MAC address of the card used for <paramref name="interfaceId"/> (empty: that of the system).</summary>
    public static (IPAddress Ip, byte[] Mac) CardInfo(string interfaceId)
    {
        NetworkInterface card = new M4Network(interfaceId).UsedCard();
        if (card == null)
            return (IPAddress.Loopback, new byte[6]);
        byte[] mac;
        try
        {
            mac = card.GetPhysicalAddress().GetAddressBytes();
        }
        catch (Exception)
        {
            mac = [];
        }
        return (IPv4(card) ?? IPAddress.Loopback, mac.Length == 6 ? mac : new byte[6]);
    }

    /// <summary>
    /// The settings of the card used for <paramref name="interfaceId"/> (empty: the card of the default route); null
    /// when no card works.
    /// </summary>
    public static HostNetworkCard CardSettings(string interfaceId)
    {
        NetworkInterface card = new M4Network(interfaceId).UsedCard();
        if (card == null)
            return null;
        try
        {
            IPInterfaceProperties p = card.GetIPProperties();
            UnicastIPAddressInformation unicast = p.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            if (unicast == null)
                return null;
            IPAddress mask = unicast.IPv4Mask;
            if (mask == null || mask.Equals(IPAddress.Any))
                mask = IPAddress.Parse("255.255.255.0");
            IPAddress gateway = p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(g => g.AddressFamily == AddressFamily.InterNetwork) ?? IPAddress.Any;
            IPAddress dns = p.DnsAddresses.FirstOrDefault(d => d.AddressFamily == AddressFamily.InterNetwork) ?? gateway;
            byte[] mac = card.GetPhysicalAddress().GetAddressBytes();
            return new HostNetworkCard(unicast.Address, mask, gateway, dns, mac.Length == 6 ? mac : [0x00, 0x08, 0xDC, 0x01, 0x02, 0x03]);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ status
    /// <summary>C_NETSTAT: a text, then the status (5: connected, 4: connection failed).</summary>
    public byte[] NetStat()
    {
        NetworkInterface card = UsedCard();
        bool up = card != null;
        string text = up ? $"Connected to {card.Name} (network of the PC), IP: {IPv4(card)}\r\n" : "No network card working.\r\n";
        return [.. Encoding.ASCII.GetBytes(text), 0, (byte)(up ? 5 : 4)];
    }

    /// <summary>C_GETNETWORK: name, ssid, password, ip, netmask, gateway, dns 1 and 2, dhcp, timezone, ntp, mac.</summary>
    public byte[] GetNetwork()
    {
        byte[] s = new byte[196];
        void Text(int offset, int length, string text)
        {
            byte[] b = Encoding.ASCII.GetBytes(text ?? "");
            Array.Copy(b, 0, s, offset, Math.Min(b.Length, length - 1));
        }
        void Ip(int offset, IPAddress ip)
        {
            if (ip != null && ip.AddressFamily == AddressFamily.InterNetwork)
                ip.GetAddressBytes().CopyTo(s, offset);
        }
        Text(0, 16, "M4");
        NetworkInterface card = UsedCard();
        if (card != null)
        {
            try
            {
                IPInterfaceProperties p = card.GetIPProperties();
                Text(16, 32, card.Name);
                UnicastIPAddressInformation u = p.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                Ip(112, u?.Address);
                Ip(116, u?.IPv4Mask);
                Ip(120, p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork));
                IPAddress[] dns = p.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToArray();
                Ip(124, dns.ElementAtOrDefault(0));
                Ip(128, dns.ElementAtOrDefault(1));
                s[132] = 1;                                     // DHCP
                byte[] mac = card.GetPhysicalAddress().GetAddressBytes();
                Array.Copy(mac, 0, s, 190, Math.Min(6, mac.Length));
            }
            catch (Exception)
            {
            }
        }
        Text(140, 48, "pool.ntp.org");
        return s;
    }

    // ------------------------------------------------------------------ socket table
    /// <summary>
    /// The 16 bytes of each socket (sock_info): status, last command, bytes received (2), address (4, last byte
    /// first), port (2), 6 bytes not used.
    /// </summary>
    public byte[] SocketTable()
    {
        byte[] table = new byte[5 * 16];
        for (int i = 0; i < _sockets.Length; i++)
        {
            M4Socket s = _sockets[i];
            if (s == null)
                continue;
            int count;
            lock (s.Received)
                count = Math.Min(s.Received.Count, 0xFFFF);
            int o = i * 16;
            table[o] = s.Status;
            table[o + 1] = s.LastCommand;
            table[o + 2] = (byte)count;
            table[o + 3] = (byte)(count >> 8);
            s.Address.CopyTo(table, o + 4);
            table[o + 8] = (byte)s.Port;
            table[o + 9] = (byte)(s.Port >> 8);
        }
        return table;
    }

    // ------------------------------------------------------------------ sockets
    /// <summary>C_NETSOCKET (domain, type, protocol): a socket (1-4), 0xFF when there is none free or the type is not TCP.</summary>
    public byte NewSocket(byte type)
    {
        if (type != 0 && type != 1)                                 // TCP only (SOCK_STREAM)
            return 0xFF;
        for (int i = 1; i < _sockets.Length; i++)
            if (_sockets[i] == null)
            {
                _sockets[i] = new M4Socket();
                return (byte)i;
            }
        return 0xFF;
    }

    M4Socket Get(int socket) => socket >= 1 && socket < _sockets.Length ? _sockets[socket] : null;

    static IPAddress CpcAddress(byte[] data, int offset) => new([data[offset + 3], data[offset + 2], data[offset + 1], data[offset]]);

    Socket NewTcp()
    {
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        if (LocalAddress() is IPAddress local)
            socket.Bind(new IPEndPoint(local, 0));
        return socket;
    }

    /// <summary>C_NETCONNECT: the connection starts (status 1, then 0 when connected, an error otherwise).</summary>
    public byte Connect(int socket, byte[] data)
    {
        M4Socket s = Get(socket);
        if (s == null || data.Length < 7)
            return 0xFF;
        IPAddress ip = CpcAddress(data, 1);
        int port = data[5] | data[6] << 8;
        try
        {
            s.Socket?.Dispose();
            s.Socket = NewTcp();
        }
        catch (Exception)
        {
            s.Status = StatusError;
            return 0xFF;
        }
        Array.Copy(data, 1, s.Address, 0, 4);
        s.Port = (ushort)port;
        s.Status = StatusConnecting;
        s.LastCommand = LastConnect;
        Socket tcp = s.Socket;
        CancellationToken token = s.Cancel.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await tcp.ConnectAsync(new IPEndPoint(ip, port), timeout.Token);
                s.Status = StatusIdle;
                Receive(s, tcp, token);
            }
            catch (Exception)
            {
                s.Status = StatusError;
                s.LastCommand = LastError;
            }
        });
        return 0;
    }

    /// <summary>What a connection receives goes into the buffer of the socket (max 64 KB, the reading waits).</summary>
    static void Receive(M4Socket s, Socket tcp, CancellationToken token)
    {
        _ = Task.Run(async () =>
        {
            byte[] buffer = new byte[4096];
            try
            {
                while (!token.IsCancellationRequested)
                {
                    int free;
                    lock (s.Received)
                        free = ReceiveBufferMax - s.Received.Count;
                    if (free <= 0)
                    {
                        await Task.Delay(10, token);
                        continue;
                    }
                    int n = await tcp.ReceiveAsync(buffer.AsMemory(0, Math.Min(free, buffer.Length)), SocketFlags.None, token);
                    if (n <= 0)
                        break;
                    lock (s.Received)
                        s.Received.AddRange(buffer.AsSpan(0, n).ToArray());
                }
            }
            catch (Exception)
            {
            }
            if (!token.IsCancellationRequested)
                s.Status = StatusRemoteClosed;
        });
    }

    /// <summary>C_NETSEND: the bytes sent (0), 0xFF if the socket is not connected.</summary>
    public byte Send(int socket, ReadOnlySpan<byte> data)
    {
        M4Socket s = Get(socket);
        if (s?.Socket == null || !s.Socket.Connected)
            return 0xFF;
        try
        {
            s.LastCommand = LastSend;
            int sent = 0;
            while (sent < data.Length)
                sent += s.Socket.Send(data[sent..]);
            return 0;
        }
        catch (Exception)
        {
            s.Status = StatusError;
            s.LastCommand = LastError;
            return 0xFF;
        }
    }

    /// <summary>C_NETRECV: 0, the size given (2), the bytes; 0xFF when the socket is not there.</summary>
    public byte[] Receive(int socket, int size)
    {
        M4Socket s = Get(socket);
        if (s == null)
            return [0xFF];
        byte[] bytes;
        lock (s.Received)
        {
            int n = Math.Min(Math.Min(size, 0x800), s.Received.Count);
            bytes = s.Received.GetRange(0, n).ToArray();
            s.Received.RemoveRange(0, n);
        }
        s.LastCommand = LastReceive;
        return [0, (byte)bytes.Length, (byte)(bytes.Length >> 8), .. bytes];
    }

    /// <summary>C_NETCLOSE: the socket is free again.</summary>
    public byte Close(int socket)
    {
        M4Socket s = Get(socket);
        if (s == null)
            return 0xFF;
        Free(s);
        _sockets[socket] = null;
        return 0;
    }

    static void Free(M4Socket s)
    {
        s.Cancel.Cancel();
        try
        {
            s.Socket?.Dispose();
            s.Listener?.Dispose();
        }
        catch (Exception)
        {
        }
    }

    /// <summary>C_NETBIND: address (0.0.0.0: all, or that of the card) and port of a server socket.</summary>
    public byte Bind(int socket, byte[] data)
    {
        M4Socket s = Get(socket);
        if (s == null || data.Length < 7)
            return 0xFF;
        try
        {
            IPAddress ip = CpcAddress(data, 1);
            if (ip.Equals(IPAddress.Any) && LocalAddress() is IPAddress local)
                ip = local;
            s.Listener?.Dispose();
            s.Listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            s.Listener.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            s.Listener.Bind(new IPEndPoint(ip, data[5] | data[6] << 8));
            return 0;
        }
        catch (Exception)
        {
            return 0xFF;
        }
    }

    /// <summary>C_NETLISTEN.</summary>
    public byte Listen(int socket)
    {
        M4Socket s = Get(socket);
        if (s?.Listener == null)
            return 0xFF;
        try
        {
            s.Listener.Listen(1);
            return 0;
        }
        catch (Exception)
        {
            return 0xFF;
        }
    }

    /// <summary>C_NETACCEPT: waits for a client (status 4, then 0 with its address and port).</summary>
    public byte Accept(int socket)
    {
        M4Socket s = Get(socket);
        if (s?.Listener == null)
            return 0xFF;
        s.Status = StatusAccepting;
        s.LastCommand = LastAccept;
        Socket listener = s.Listener;
        CancellationToken token = s.Cancel.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                Socket client = await listener.AcceptAsync(token);
                client.NoDelay = true;
                s.Socket?.Dispose();
                s.Socket = client;
                if (client.RemoteEndPoint is IPEndPoint remote)
                {
                    byte[] b = remote.Address.MapToIPv4().GetAddressBytes();
                    s.Address = [b[3], b[2], b[1], b[0]];
                    s.Port = (ushort)remote.Port;
                }
                lock (s.Received)
                    s.Received.Clear();
                s.Status = StatusIdle;
                Receive(s, client, token);
            }
            catch (Exception)
            {
                if (!token.IsCancellationRequested)
                {
                    s.Status = StatusError;
                    s.LastCommand = LastError;
                }
            }
        });
        return 0;
    }

    /// <summary>C_NETHOSTIP: the lookup starts (1); its address in the socket 0 (status 5, then 0 or an error).</summary>
    public byte LookUp(string name)
    {
        M4Socket s = _sockets[0];
        s.Status = StatusLookup;
        s.LastCommand = LastLookup;
        name = (name ?? "").Trim();
        _ = Task.Run(async () =>
        {
            try
            {
                IPAddress ip = IPAddress.TryParse(name, out IPAddress parsed) ? parsed
                    : (await Dns.GetHostAddressesAsync(name)).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                if (ip == null)
                    throw new SocketException();
                byte[] b = ip.GetAddressBytes();
                s.Address = [b[3], b[2], b[1], b[0]];
                s.Status = StatusIdle;
            }
            catch (Exception)
            {
                s.Status = StatusError;
                s.LastCommand = LastError;
            }
        });
        return 1;
    }

    // ------------------------------------------------------------------ HTTP
    HttpClient Http()
    {
        IPAddress local = LocalAddress();
        SocketsHttpHandler handler = new() { ConnectTimeout = TimeSpan.FromSeconds(15) };
        if (local != null)
            handler.ConnectCallback = async (context, token) =>
            {
                Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                socket.Bind(new IPEndPoint(local, 0));
                IPAddress[] addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
                await socket.ConnectAsync(addresses.First(a => a.AddressFamily == AddressFamily.InterNetwork), context.DnsEndPoint.Port, token);
                return new NetworkStream(socket, true);
            };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }

    /// <summary>"host:port/file" (or with http://) as an URL.</summary>
    static Uri Url(string text)
    {
        text = (text ?? "").Trim();
        if (!text.Contains("://"))
            text = "http://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out Uri uri) ? uri : null;
    }

    byte[] Download(string url, int max)
    {
        Uri uri = Url(url) ?? throw new ArgumentException("Bad URL.");
        using HttpClient http = Http();
        using HttpResponseMessage response = http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using Stream stream = response.Content.ReadAsStream();
        using MemoryStream m = new();
        byte[] buffer = new byte[8192];
        int n;
        while (m.Length < max && (n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, max - m.Length))) > 0)
            m.Write(buffer, 0, n);
        return m.ToArray();
    }

    /// <summary>C_HTTPGET: the file downloaded into a folder (the current one of the SD card): the text to show.</summary>
    public string HttpGet(string url, string folder)
    {
        try
        {
            Uri uri = Url(url) ?? throw new ArgumentException("Bad URL.");
            string name = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
            if (string.IsNullOrWhiteSpace(name))
                name = "index.html";
            name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            byte[] data = Download(url, 16 * 1024 * 1024);
            File.WriteAllBytes(Path.Combine(folder, name), data);
            return $"Downloaded {name} ({data.Length} bytes)\r\n";
        }
        catch (Exception ex)
        {
            return $"Download failed: {ex.Message}\r\n";
        }
    }

    /// <summary>C_HTTPGETMEM: the start of the file (at most <paramref name="max"/> bytes) kept for C_COPYBUF; its size.</summary>
    public int HttpGetMem(string url, int max)
    {
        try
        {
            _httpBuffer = Download(url, Math.Min(max, 0xFFFF));
        }
        catch (Exception)
        {
            _httpBuffer = [];
        }
        return _httpBuffer.Length;
    }

    /// <summary>C_COPYBUF: bytes of the file downloaded by C_HTTPGETMEM.</summary>
    public byte[] CopyBuffer(int offset, int size)
    {
        size = Math.Min(size, 0x800);
        byte[] result = new byte[size];
        if (offset < _httpBuffer.Length)
            Array.Copy(_httpBuffer, offset, result, 0, Math.Min(size, _httpBuffer.Length - offset));
        return result;
    }

    /// <summary>All the sockets closed (reset of the CPC).</summary>
    public void Reset()
    {
        for (int i = 0; i < _sockets.Length; i++)
        {
            if (_sockets[i] != null)
                Free(_sockets[i]);
            _sockets[i] = null;
        }
        _sockets[0] = new M4Socket();
        _httpBuffer = [];
    }

    public void Dispose() => Reset();
}
