using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace CapriceForever.Core.Host;

public sealed partial class W5100S
{
    /// <summary>
    /// A socket of the W5100S as a socket of the PC: TCP (connection, or waiting for one), UDP. Used on the thread of
    /// the emulation only; the connections are made on other threads, their end is posted (W5100S.Post).
    /// </summary>
    sealed class HostSocket(W5100S chip, int n)
    {
        const int MaxPending = 64;                    // UDP datagrams and ICMP answers waiting for room in RX
        const int ConnectTimeoutMs = 8000;

        Socket _tcp, _listener, _udp;
        CancellationTokenSource _cancel;
        int _generation;                              // a connection ended after a close is dropped
        readonly Queue<byte[]> _pending = new();      // packets (with the header of the W5100S) for RX
        readonly List<byte> _toSend = [];             // TCP bytes the PC could not take yet

        public void Close()
        {
            _generation++;
            _cancel?.Cancel();
            _cancel = null;
            Dispose(ref _tcp);
            Dispose(ref _listener);
            Dispose(ref _udp);
            _pending.Clear();
            _toSend.Clear();

            static void Dispose(ref Socket s)
            {
                try
                {
                    s?.Close();
                }
                catch (Exception)
                {
                }
                s = null;
            }
        }

        EndPoint Local(int port) => new IPEndPoint(chip.BindAddress ?? IPAddress.Any, port);

        public bool OpenUdp()
        {
            try
            {
                _udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true, Blocking = false };
                try
                {
                    _udp.Bind(Local(chip.SourcePort(n)));
                }
                catch (SocketException)
                {
                    _udp.Bind(Local(0));                  // port taken on the PC (68 of DHCP...): another one
                }
                return true;
            }
            catch (Exception)
            {
                Close();
                return false;
            }
        }

        public bool Listen()
        {
            try
            {
                _listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { Blocking = false };
                _listener.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _listener.Bind(Local(chip.SourcePort(n)));
                _listener.Listen(1);
                return true;
            }
            catch (Exception)
            {
                Close();
                return false;
            }
        }

        public void Connect(IPAddress address, ushort port)
        {
            int generation = _generation;
            CancellationTokenSource cancel = new(ConnectTimeoutMs);
            _cancel = cancel;
            ushort sourcePort = chip.SourcePort(n);
            Task.Run(async () =>
            {
                Socket s = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    try
                    {
                        s.Bind(Local(sourcePort));
                    }
                    catch (SocketException)
                    {
                        s.Bind(Local(0));
                    }
                    await s.ConnectAsync(new IPEndPoint(address, port), cancel.Token);
                    chip.Post(() =>
                    {
                        if (generation != _generation)
                        {
                            s.Close();
                            return;
                        }
                        s.Blocking = false;
                        s.NoDelay = true;
                        _tcp = s;
                        chip.SetStatus(n, SrEstablished);
                        chip.Interrupt(n, IrCon);
                    });
                }
                catch (Exception)
                {
                    s.Close();
                    chip.Post(() =>
                    {
                        if (generation != _generation)
                            return;
                        chip.SetStatus(n, SrClosed);
                        chip.Interrupt(n, IrTimeout);
                    });
                }
            });
        }

        public void SendTcp(byte[] data)
        {
            _toSend.AddRange(data);
            Flush();
        }

        void Flush()
        {
            if (_tcp == null || _toSend.Count == 0)
                return;
            try
            {
                int sent = _tcp.Send(_toSend.ToArray(), SocketFlags.None, out SocketError error);
                if (sent > 0)
                    _toSend.RemoveRange(0, sent);
                else if (error != SocketError.WouldBlock)
                    Lost();
            }
            catch (Exception)
            {
                Lost();
            }
        }

        public void SendUdp(byte[] data, IPAddress address, ushort port)
        {
            try
            {
                _udp?.SendTo(data, new IPEndPoint(address, port));
            }
            catch (Exception)
            {
            }
        }

        /// <summary>A packet for the CPC (UDP, IPRAW: with the header of the W5100S), put in RX when there is room.</summary>
        public void Queue(byte[] packet)
        {
            if (_pending.Count < MaxPending)
                _pending.Enqueue(packet);
            FlushPending();
        }

        void FlushPending()
        {
            while (_pending.Count > 0 && chip.PutRx(n, _pending.Peek()))
                _pending.Dequeue();
        }

        /// <summary>The connection is gone (the other side closed or it broke): CLOSE_WAIT, DISCON.</summary>
        void Lost()
        {
            if (chip.Status(n) != SrEstablished)
                return;
            chip.SetStatus(n, SrCloseWait);
            chip.Interrupt(n, IrDiscon);
        }

        public void Poll()
        {
            try
            {
                switch (chip.Status(n))
                {
                    case SrListen:
                        if (_listener != null && _listener.Poll(0, SelectMode.SelectRead))
                        {
                            Socket s = _listener.Accept();
                            s.Blocking = false;
                            s.NoDelay = true;
                            _listener.Close();
                            _listener = null;
                            _tcp = s;
                            chip.SetDestination(n, (IPEndPoint)s.RemoteEndPoint);
                            chip.SetStatus(n, SrEstablished);
                            chip.Interrupt(n, IrCon);
                        }
                        break;
                    case SrEstablished:
                    case SrCloseWait:
                        PollTcp();
                        break;
                    case SrUdp:
                        PollUdp();
                        break;
                }
                FlushPending();
            }
            catch (Exception)
            {
            }
        }

        void PollTcp()
        {
            if (_tcp == null)
                return;
            Flush();
            int room = chip.FreeRx(n);
            int available = _tcp.Available;
            if (available > 0 && room > 0)
            {
                byte[] buffer = new byte[Math.Min(available, room)];
                int read = _tcp.Receive(buffer, SocketFlags.None, out SocketError error);
                if (read > 0)
                    chip.PutRx(n, buffer.AsSpan(0, read));
                else if (error != SocketError.WouldBlock)
                    Lost();
            }
            else if (available == 0 && _tcp.Poll(0, SelectMode.SelectRead))
                Lost();                                       // readable with nothing to read: closed
        }

        void PollUdp()
        {
            if (_udp == null)
                return;
            byte[] buffer = new byte[65536];
            while (_pending.Count < MaxPending && _udp.Available > 0)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int read = _udp.ReceiveFrom(buffer, ref from);
                IPEndPoint peer = (IPEndPoint)from;
                Queue(UdpPacket(peer.Address, (ushort)peer.Port, buffer.AsSpan(0, read)));
            }
        }
    }

    /// <summary>A UDP datagram as the W5100S gives it: the address and port of the sender, the size, the data.</summary>
    static byte[] UdpPacket(IPAddress from, ushort port, ReadOnlySpan<byte> data)
    {
        byte[] packet = new byte[8 + data.Length];
        from.MapToIPv4().GetAddressBytes().CopyTo(packet, 0);
        packet[4] = (byte)(port >> 8);
        packet[5] = (byte)port;
        packet[6] = (byte)(data.Length >> 8);
        packet[7] = (byte)data.Length;
        data.CopyTo(packet.AsSpan(8));
        return packet;
    }
}
