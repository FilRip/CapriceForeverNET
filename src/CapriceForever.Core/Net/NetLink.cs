// CapriceForever.Core - The network link of a game for two players (TCP): the host waits for the other player,
// sends him the whole state of its machine, then the two sides exchange their keys frame by frame (lockstep).
//
// Protocol (all little endian):
//   hello      host -> guest: "CPCNET" + version byte + delay byte (frames)
//   state      host -> guest: int32 size + the state (CpcMachine.SaveNetState)
//   then, both ways, messages of one type byte:
//     1 keys   int32 frame + 10 bytes (matrix of the keys pressed on that side, for that frame)
//     2 hash   int32 frame + uint64 (imprint of the machine at the start of that frame, every 50 frames)
//     3 bye    the other player leaves
//     4 event  int32 frame + int32 size + an action of the host on the machine (type + data of an SNR 2 event),
//              sent before the keys of that frame (TCP keeps the order: it is there when the keys are)
//     5 state  host -> guest: int32 size + the whole state again (the host restarted its machine); the frames
//              count again from 0
//     6 ready  guest -> host: the state was received (what the guest sent before it is of the old game: forgotten)
//     7 speed  host -> guest: int32 speed of the emulation in %
//
// The keys of the frame n are sent at the frame n - Delay: they are there in time even with some delay on the
// network (Delay frames of 20 ms), and both sides apply them at the start of the same frame.
//
// TCP and not UDP: simpler, nothing lost and in order. On a local network or a good connection it is enough; on
// an Internet link that loses packets, a lost packet holds the two games until it is sent again (UDP with the keys
// of the last frames repeated in each packet, as GGPO or RetroArch do, would hold less).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Net;

public sealed class NetLink : INetPlay, IDisposable
{
    public const int DefaultPort = 6128;
    public const int DefaultDelay = 3;
    const byte Version = 2;
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("CPCNET");
    const byte MsgKeys = 1, MsgHash = 2, MsgBye = 3, MsgEvent = 4, MsgState = 5, MsgReady = 6, MsgSpeed = 7;
    const int HashEvery = 50;
    /// <summary>The other side has sent nothing for this long: the link is lost.</summary>
    const int TimeoutMs = 20000;

    readonly TcpClient _client;
    readonly NetworkStream _stream;
    readonly Thread _reader;
    readonly object _lock = new();
    readonly Dictionary<long, byte[]> _localKeys = [];
    readonly Dictionary<long, byte[]> _remoteKeys = [];
    readonly Dictionary<long, ulong> _localHash = [];
    readonly Dictionary<long, ulong> _remoteHash = [];
    readonly Dictionary<long, List<byte[]>> _localEvents = [];
    readonly Dictionary<long, List<byte[]>> _remoteEvents = [];
    byte[] _newState;               // guest: the host sent its machine again
    bool _waitReady;                // host: what the guest sends is of the old game until its "ready"
    long _frame;
    volatile bool _closed;
    volatile string _endReason;
    long _lastReceived = Environment.TickCount64;

    public bool IsHost { get; }
    public int Delay { get; }
    /// <summary>Address of the other player.</summary>
    public string PeerAddress { get; }
    /// <summary>Frames run since the start of the game.</summary>
    public long Frame => Interlocked.Read(ref _frame);
    /// <summary>The emulation waits for the keys of the other player now (the other side is late, or paused).</summary>
    public bool Waiting { get; private set; }
    /// <summary>The two machines are no longer identical (imprints different): frame where it was seen, or -1.</summary>
    public long DesyncFrame { get; private set; } = -1;
    public string EndReason => _endReason;
    public bool IsClosed => _closed;

    /// <summary>The other player left, or the link was lost.</summary>
    public event Action<string> Ended;
    /// <summary>The two machines are no longer identical (once).</summary>
    public event Action<long> Desynchronized;
    /// <summary>Guest: the host changed the speed of the emulation (in %).</summary>
    public event Action<int> SpeedChanged;

    NetLink(TcpClient client, bool host, int delay)
    {
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        IsHost = host;
        Delay = delay;
        PeerAddress = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
        _reader = new Thread(ReadLoop) { IsBackground = true, Name = "Network game" };
    }

    // ------------------------------------------------------------------ start
    /// <summary>
    /// Host: waits for the other player on <paramref name="port"/>, then sends him the state given by
    /// <paramref name="state"/> (called once he is there). The link is ready to play from that state.
    /// </summary>
    public static async Task<NetLink> HostAsync(int port, Func<Task<byte[]>> state, CancellationToken cancel, int delay = DefaultDelay)
    {
        // IPv4 and IPv6 when the system has both, IPv4 alone otherwise
        TcpListener listener;
        try
        {
            listener = new TcpListener(IPAddress.IPv6Any, port);
            listener.Server.DualMode = true;
            listener.Start(1);
        }
        catch (Exception)
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start(1);
        }
        TcpClient client;
        try
        {
            using (cancel.Register(() => listener.Stop()))
            {
                try
                {
                    client = await listener.AcceptTcpClientAsync(cancel);
                }
                catch (Exception) when (cancel.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancel);
                }
            }
        }
        finally
        {
            listener.Stop();
        }
        try
        {
            NetLink link = new(client, true, delay);
            NetworkStream s = link._stream;
            byte[] hello = new byte[Magic.Length + 2];
            Magic.CopyTo(hello, 0);
            hello[Magic.Length] = Version;
            hello[Magic.Length + 1] = (byte)delay;
            await s.WriteAsync(hello, cancel);
            byte[] data = await state();
            await s.WriteAsync(BitConverter.GetBytes(data.Length), cancel);
            await s.WriteAsync(data, cancel);
            await s.FlushAsync(cancel);
            link._reader.Start();
            return link;
        }
        catch (Exception)
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>Guest: connects to the host and receives the state of its machine.</summary>
    public static async Task<(NetLink Link, byte[] State)> JoinAsync(string host, int port, CancellationToken cancel)
    {
        TcpClient client = new() { NoDelay = true };
        try
        {
            await client.ConnectAsync(host, port, cancel);
            NetworkStream s = client.GetStream();
            byte[] hello = await ReadExactAsync(s, Magic.Length + 2, cancel);
            if (!hello.AsSpan(0, Magic.Length).SequenceEqual(Magic))
                throw new InvalidDataException(Lang.T("Net.NotAGame"));
            if (hello[Magic.Length] != Version)
                throw new InvalidDataException(Lang.T("Net.OtherVersion"));
            int delay = hello[Magic.Length + 1];
            int size = BitConverter.ToInt32(await ReadExactAsync(s, 4, cancel));
            if (size <= 0 || size > 64 * 1024 * 1024)
                throw new InvalidDataException(Lang.T("Net.NotAGame"));
            byte[] state = await ReadExactAsync(s, size, cancel);
            NetLink link = new(client, false, delay);
            link._reader.Start();
            return (link, state);
        }
        catch (Exception)
        {
            client.Dispose();
            throw;
        }
    }

    static async Task<byte[]> ReadExactAsync(Stream s, int count, CancellationToken cancel)
    {
        byte[] buffer = new byte[count];
        int done = 0;
        while (done < count)
        {
            int n = await s.ReadAsync(buffer.AsMemory(done, count - done), cancel);
            if (n <= 0)
                throw new IOException(Lang.T("Net.ConnectionLost"));
            done += n;
        }
        return buffer;
    }

    // ------------------------------------------------------------------ frames
    /// <summary>On the emulation thread, at the start of each frame (CpcMachine.NetFrame).</summary>
    public NetFrameData Exchange(byte[] localKeys, List<byte[]> localEvents, Func<ulong> stateHash)
    {
        if (_closed)
            return null;
        // guest: the host restarted, its machine is there
        byte[] state;
        lock (_lock)
        {
            state = _newState;
            _newState = null;
            if (state != null)
            {
                _frame = 0;
                _localKeys.Clear();
                _localEvents.Clear();
                _localHash.Clear();
            }
        }
        if (state != null)
        {
            try
            {
                Send([MsgReady]);
            }
            catch (Exception)
            {
                Close(Lang.T("Net.ConnectionLost"), false);
                return null;
            }
            return new NetFrameData { NewState = state };
        }

        long n = _frame;
        try
        {
            // the actions and the keys of this side, for the frame n + Delay
            int at = (int)(n + Delay);
            if (localEvents is { Count: > 0 })
            {
                lock (_lock)
                    _localEvents[at] = localEvents;
                foreach (byte[] e in localEvents)
                {
                    byte[] em = new byte[1 + 4 + 4 + e.Length];
                    em[0] = MsgEvent;
                    BitConverter.TryWriteBytes(em.AsSpan(1), at);
                    BitConverter.TryWriteBytes(em.AsSpan(5), e.Length);
                    e.CopyTo(em, 9);
                    Send(em);
                }
            }
            lock (_lock)
                _localKeys[at] = localKeys;
            byte[] msg = new byte[1 + 4 + 10];
            msg[0] = MsgKeys;
            BitConverter.TryWriteBytes(msg.AsSpan(1), at);
            Array.Copy(localKeys, 0, msg, 5, 10);
            Send(msg);
            if (n % HashEvery == 0)
            {
                ulong h = stateHash();
                byte[] hm = new byte[1 + 4 + 8];
                hm[0] = MsgHash;
                BitConverter.TryWriteBytes(hm.AsSpan(1), (int)n);
                BitConverter.TryWriteBytes(hm.AsSpan(5), h);
                Send(hm);
                lock (_lock)
                    if (_newState == null)
                    {
                        _localHash[n] = h;
                        CompareHashes();
                    }
            }
        }
        catch (Exception)
        {
            Close(Lang.T("Net.ConnectionLost"), false);
            return null;
        }

        // the keys of the other side for this frame (the first Delay frames: none)
        byte[] local = null, remote = null;
        List<byte[]> events = null;
        bool timeout = false, restart = false;
        lock (_lock)
        {
            if (n >= Delay)
            {
                while (!_remoteKeys.ContainsKey(n) && !_closed && _newState == null)
                {
                    Waiting = true;
                    Monitor.Wait(_lock, 50);
                    if (Environment.TickCount64 - Interlocked.Read(ref _lastReceived) > TimeoutMs)
                    {
                        timeout = true;
                        break;
                    }
                }
                Waiting = false;
                restart = _newState != null;
                if (!_closed && !timeout && !restart)
                {
                    remote = _remoteKeys[n];
                    _remoteKeys.Remove(n);
                    _localKeys.Remove(n, out local);
                }
            }
            else
                restart = _newState != null;
            if (!restart)
            {
                // the actions of the host for this frame (on this side or received)
                if (_localEvents.Remove(n, out List<byte[]> mine))
                    events = mine;
                if (_remoteEvents.Remove(n, out List<byte[]> theirs))
                {
                    events ??= [];
                    events.AddRange(theirs);
                }
            }
        }
        if (timeout)
            Close(Lang.T("Net.NoAnswer"), false);
        if (_closed)
            return null;
        // the state of the host came while waiting: the frame is not run, the machine starts again from it
        if (restart)
            return Exchange(localKeys, null, stateHash);
        byte[] matrix = new byte[10];
        for (int i = 0; i < 10; i++)
            matrix[i] = (byte)((local?[i] ?? 0xFF) & (remote?[i] ?? 0xFF));
        _frame = n + 1;
        return new NetFrameData { Matrix = matrix, Events = events };
    }

    /// <summary>
    /// Host: its machine restarted (snapshot, cartridge, settings): sends its whole state again; the frames count
    /// again from 0. Call it when no machine plays with this link (the game stopped on the old one, the new one
    /// starts it again from <paramref name="state"/>).
    /// </summary>
    public void Resync(byte[] state)
    {
        if (!IsHost || _closed)
            return;
        lock (_lock)
        {
            _frame = 0;
            _localKeys.Clear();
            _remoteKeys.Clear();
            _localHash.Clear();
            _remoteHash.Clear();
            _localEvents.Clear();
            _remoteEvents.Clear();
            _waitReady = true;
            DesyncFrame = -1;
        }
        byte[] m = new byte[1 + 4 + state.Length];
        m[0] = MsgState;
        BitConverter.TryWriteBytes(m.AsSpan(1), state.Length);
        state.CopyTo(m, 5);
        try
        {
            Send(m);
        }
        catch (Exception)
        {
            Close(Lang.T("Net.ConnectionLost"), false);
        }
    }

    /// <summary>Host: the speed of the emulation (in %) is that of the guest too.</summary>
    public void SendSpeed(int percent)
    {
        if (!IsHost || _closed)
            return;
        byte[] m = new byte[5];
        m[0] = MsgSpeed;
        BitConverter.TryWriteBytes(m.AsSpan(1), percent);
        try
        {
            Send(m);
        }
        catch (Exception)
        {
            Close(Lang.T("Net.ConnectionLost"), false);
        }
    }

    readonly object _writeLock = new();

    void Send(byte[] message)
    {
        lock (_writeLock)
            _stream.Write(message);
    }

    void CompareHashes()
    {
        foreach ((long frame, ulong h) in _localHash)
        {
            if (!_remoteHash.TryGetValue(frame, out ulong other))
                continue;
            if (other != h && DesyncFrame < 0)
            {
                DesyncFrame = frame;
                long f = frame;
                ThreadPool.QueueUserWorkItem(_ => Desynchronized?.Invoke(f));
            }
        }
        // what was compared is forgotten
        List<long> done = [];
        foreach (long frame in _localHash.Keys)
            if (_remoteHash.ContainsKey(frame))
                done.Add(frame);
        foreach (long frame in done)
        {
            _localHash.Remove(frame);
            _remoteHash.Remove(frame);
        }
    }

    void ReadLoop()
    {
        try
        {
            byte[] head = new byte[1];
            while (!_closed)
            {
                ReadExact(head, 1);
                Interlocked.Exchange(ref _lastReceived, Environment.TickCount64);
                switch (head[0])
                {
                    case MsgKeys:
                        {
                            byte[] b = new byte[14];
                            ReadExact(b, 14);
                            int frame = BitConverter.ToInt32(b, 0);
                            byte[] keys = new byte[10];
                            Array.Copy(b, 4, keys, 0, 10);
                            lock (_lock)
                            {
                                if (_waitReady)
                                    break;
                                _remoteKeys[frame] = keys;
                                Monitor.PulseAll(_lock);
                            }
                            break;
                        }
                    case MsgHash:
                        {
                            byte[] b = new byte[12];
                            ReadExact(b, 12);
                            lock (_lock)
                            {
                                if (_waitReady)
                                    break;
                                _remoteHash[BitConverter.ToInt32(b, 0)] = BitConverter.ToUInt64(b, 4);
                                CompareHashes();
                            }
                            break;
                        }
                    case MsgEvent:
                        {
                            byte[] b = new byte[8];
                            ReadExact(b, 8);
                            int frame = BitConverter.ToInt32(b, 0), size = BitConverter.ToInt32(b, 4);
                            if (size < 0 || size > 64 * 1024 * 1024)
                                throw new InvalidDataException();
                            byte[] e = new byte[size];
                            ReadExact(e, size);
                            // only the host changes the machine
                            if (IsHost)
                                break;
                            lock (_lock)
                            {
                                if (!_remoteEvents.TryGetValue(frame, out List<byte[]> list))
                                    _remoteEvents[frame] = list = [];
                                list.Add(e);
                            }
                            break;
                        }
                    case MsgState:
                        {
                            byte[] b = new byte[4];
                            ReadExact(b, 4);
                            int size = BitConverter.ToInt32(b, 0);
                            if (IsHost || size <= 0 || size > 64 * 1024 * 1024)
                                throw new InvalidDataException();
                            byte[] state = new byte[size];
                            ReadExact(state, size);
                            lock (_lock)
                            {
                                // what came before is of the old game
                                _remoteKeys.Clear();
                                _remoteHash.Clear();
                                _remoteEvents.Clear();
                                _localHash.Clear();
                                DesyncFrame = -1;
                                _newState = state;
                                Monitor.PulseAll(_lock);
                            }
                            break;
                        }
                    case MsgReady:
                        lock (_lock)
                            _waitReady = false;
                        break;
                    case MsgSpeed:
                        {
                            byte[] b = new byte[4];
                            ReadExact(b, 4);
                            int percent = BitConverter.ToInt32(b, 0);
                            if (!IsHost)
                                ThreadPool.QueueUserWorkItem(_ => SpeedChanged?.Invoke(percent));
                            break;
                        }
                    case MsgBye:
                        Close(Lang.T("Net.OtherLeft"), false);
                        return;
                    default:
                        throw new InvalidDataException();
                }
            }
        }
        catch (Exception)
        {
            if (!_closed)
                Close(Lang.T("Net.ConnectionLost"), false);
        }
    }

    void ReadExact(byte[] buffer, int count)
    {
        int done = 0;
        while (done < count)
        {
            int n = _stream.Read(buffer, done, count - done);
            if (n <= 0)
                throw new IOException();
            done += n;
        }
    }

    // ------------------------------------------------------------------ end
    /// <summary>This side leaves the game (the other one is told).</summary>
    public void Leave() => Close(Lang.T("Net.YouLeft"), true);

    void Close(string reason, bool tellOther)
    {
        lock (_lock)
        {
            if (_closed)
                return;
            _closed = true;
            _endReason = reason;
            Monitor.PulseAll(_lock);
        }
        if (tellOther)
            try
            {
                Send([MsgBye]);
            }
            catch (Exception)
            {
            }
        try
        {
            _client.Client.Shutdown(SocketShutdown.Both);
        }
        catch (Exception)
        {
        }
        _client.Dispose();
        ThreadPool.QueueUserWorkItem(_ => Ended?.Invoke(reason));
    }

    public void Dispose() => Close(Lang.T("Net.YouLeft"), true);

    /// <summary>The addresses of this computer on the local network (to give to the other player).</summary>
    public static List<string> LocalAddresses()
    {
        List<string> list = [];
        try
        {
            foreach (NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                    continue;
                foreach (UnicastIPAddressInformation a in ni.GetIPProperties().UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork)
                        list.Add(a.Address.ToString());
            }
        }
        catch (Exception)
        {
        }
        return list;
    }
}
