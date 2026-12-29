// CapriceForever.Core - The Wi-Fi of the RSF3 (function 90 of its ARM) on the network of the PC: four TCP client
// sockets (channels 0-3), the lookup of a name, the bytes received kept for the CPC (read on &FD45-&FD48). The
// connections and the lookups run in the background: the status of the Wi-Fi (&FD4E) says busy until they end.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace CapriceForever.Core.Host;

public sealed class Rsf3Network : IDisposable
{
    const int Channels = 4;
    readonly Channel[] _channels = new Channel[Channels];
    Task _pending;                    // a connection or a lookup that runs
    Action<Task> _done;               // what to do once it ended (emulation thread)

    /// <summary>One TCP connection of the CPC.</summary>
    sealed class Channel
    {
        public TcpClient Client;
        public NetworkStream Stream;
        public readonly Queue<byte> Received = new();
        public bool Closed;
    }

    /// <summary>The network of the PC may be used (option of the machine); otherwise the Wi-Fi is offline.</summary>
    public bool Online { get; init; }

    /// <summary>Network card of the PC used (its id, as for the M4); null: the one of the system.</summary>
    public string Card { get; init; }

    /// <summary>Error of the last operation (the error table of the RSF3), 0: none.</summary>
    public int Error { get; set; }

    /// <summary>Status of the Wi-Fi, as &amp;FD4E: 0 idle, 1 busy, 2 error, 3 offline.</summary>
    public byte Status()
    {
        if (!Online)
            return 3;
        if (_pending != null)
        {
            if (!_pending.IsCompleted)
                return 1;
            Task t = _pending;
            _pending = null;
            _done?.Invoke(t);
            _done = null;
        }
        return (byte)(Error != 0 ? 2 : 0);
    }

    /// <summary>A free channel (0-3), 255 when none or offline.</summary>
    public byte FreeChannel()
    {
        if (!Online)
            return 255;
        for (int i = 0; i < Channels; i++)
            if (_channels[i] == null)
                return (byte)i;
        return 255;
    }

    /// <summary>The address of a name, in the background: <paramref name="result"/> gets its 4 bytes (or null).</summary>
    public bool Lookup(string host, Action<byte[]> result)
    {
        if (!Online)
        {
            Error = 31;
            return false;
        }
        Error = 0;
        Task<IPAddress[]> t = Dns.GetHostAddressesAsync(host);
        _pending = t;
        _done = done =>
        {
            IPAddress ip = done.IsCompletedSuccessfully ? Array.Find(t.Result, a => a.AddressFamily == AddressFamily.InterNetwork) : null;
            if (ip == null)
                Error = 40;
            result(ip?.GetAddressBytes());
        };
        return true;
    }

    /// <summary>A connection on channel <paramref name="channel"/> to <paramref name="ip"/>:<paramref name="port"/>, in the background.</summary>
    public bool Connect(int channel, byte[] ip, int port)
    {
        if (!Online)
        {
            Error = 31;
            return false;
        }
        if (channel < 0 || channel >= Channels)
        {
            Error = 25;
            return false;
        }
        if (_channels[channel] != null)
        {
            Error = 35;
            return false;
        }
        Error = 0;
        // the connection goes out by the card chosen (its address), as those of the M4, the Net4CPC and the Cyboard
        IPAddress bind = string.IsNullOrEmpty(Card) ? null : M4Network.BindAddress(Card);
        Channel c = new() { Client = bind != null ? new TcpClient(new IPEndPoint(bind, 0)) : new TcpClient() };
        _channels[channel] = c;
        Task t = c.Client.ConnectAsync(new IPAddress(ip), port);
        _pending = t;
        _done = done =>
        {
            if (!done.IsCompletedSuccessfully)
            {
                Error = 34;
                Close(channel);
                return;
            }
            c.Stream = c.Client.GetStream();
            _ = Task.Run(() => ReceiveLoop(c));
        };
        return true;
    }

    /// <summary>The bytes that arrive on a channel, kept for the CPC until it reads them.</summary>
    static async Task ReceiveLoop(Channel c)
    {
        byte[] buffer = new byte[4096];
        try
        {
            while (true)
            {
                int n = await c.Stream.ReadAsync(buffer).ConfigureAwait(false);
                if (n <= 0)
                    break;
                lock (c.Received)
                    for (int i = 0; i < n; i++)
                        c.Received.Enqueue(buffer[i]);
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or ObjectDisposedException or SocketException)
        {
        }
        c.Closed = true;
    }

    /// <summary>Bytes sent on a channel.</summary>
    public bool Send(int channel, ReadOnlySpan<byte> data)
    {
        Channel c = channel >= 0 && channel < Channels ? _channels[channel] : null;
        if (c?.Stream == null || c.Closed)
        {
            Error = 38;
            return false;
        }
        try
        {
            c.Stream.Write(data);
            Error = 0;
            return true;
        }
        catch (Exception ex) when (ex is System.IO.IOException or ObjectDisposedException or SocketException)
        {
            Error = 34;
            return false;
        }
    }

    /// <summary>Number of bytes received on a channel and not read yet.</summary>
    public int Available(int channel)
    {
        Channel c = channel >= 0 && channel < Channels ? _channels[channel] : null;
        if (c == null)
            return 0;
        lock (c.Received)
            return c.Received.Count;
    }

    /// <summary>The next byte received on a channel (0 when there is none).</summary>
    public byte Read(int channel)
    {
        Channel c = channel >= 0 && channel < Channels ? _channels[channel] : null;
        if (c == null)
            return 0;
        lock (c.Received)
            return c.Received.Count > 0 ? c.Received.Dequeue() : (byte)0;
    }

    /// <summary>State of a channel, as F90,17: 0 open, 1 closed, 2 offline.</summary>
    public byte ChannelState(int channel)
    {
        if (!Online)
            return 2;
        Channel c = channel >= 0 && channel < Channels ? _channels[channel] : null;
        return (byte)(c?.Stream != null && !c.Closed ? 0 : 1);
    }

    /// <summary>The connection of a channel ended (the channel is free again).</summary>
    public void Close(int channel)
    {
        if (channel < 0 || channel >= Channels || _channels[channel] == null)
            return;
        _channels[channel].Client.Dispose();
        _channels[channel] = null;
    }

    /// <summary>Address and MAC address of the card used (for F90,11).</summary>
    public (byte[] Ip, byte[] Mac) CardAddress()
    {
        (IPAddress ip, byte[] mac) = M4Network.CardInfo(Card ?? "");
        byte[] bytes = ip.GetAddressBytes();
        return (bytes.Length == 4 ? bytes : [0, 0, 0, 0], mac.Length == 6 ? mac : [0x02, 0x00, 0xCF, 0x00, 0x00, 0x01]);
    }

    public void Dispose()
    {
        for (int i = 0; i < Channels; i++)
            Close(i);
    }
}
