// CapriceForever.Core - The WIZnet W5100S of the Net4CPC (Ethernet board, no ROM: SymbOS and the KCNet utilities
// drive the chip), in indirect parallel bus mode on 4 ports:
//   &FD20 MR (mode register), &FD21 IDM_ARH / &FD22 IDM_ARL (address in the chip), &FD23 IDM_DR (data; the address
//   goes up after each access when MR.AI is set, and goes round in the TX or RX buffer of a socket).
// The chip: common registers (0x0000-0x00FF), the registers of the 4 sockets (0x0400 + 0x100 × n), 8 KB of TX memory
// (0x4000) and 8 KB of RX memory (0x6000) shared by the sockets (2 KB each by default).
// The network is that of the PC (as the M4 Board and the USIfAC II): each TCP or UDP socket of the CPC is a socket of
// the PC, on the network card chosen (W5100S.HostSocket.cs). What a real W5100S does on the wire is done here:
// - DHCP: the requests (UDP to port 67) get an answer from the emulator, with the settings of the card of the PC
//   (its address is the address of the CPC: the connections go out from it);
// - ICMP: the echo requests of an IPRAW socket and the PING of the SOCKET-less commands go through the ping of the
//   PC; the ARP of the SOCKET-less commands answers at once.
// MACRAW (Ethernet frames) is accepted but sends nothing.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

namespace CapriceForever.Core.Host;

public sealed partial class W5100S : IDisposable
{
    // common registers
    const int MR = 0x00, IR = 0x15, IMR = 0x16, RTR = 0x17, RCR = 0x19, RMSR = 0x1A, TMSR = 0x1B, PHYSR = 0x3C;
    const int SLCR = 0x4C, SLPIPR = 0x50, SLPHAR = 0x54, SLIR = 0x5F, VERR = 0x80;
    // socket registers (offsets)
    const int SnMR = 0x00, SnCR = 0x01, SnIR = 0x02, SnSR = 0x03, SnPORT = 0x04, SnDHAR = 0x06, SnDIPR = 0x0C, SnDPORT = 0x10;
    const int SnMSSR = 0x12, SnPROTO = 0x14, SnTTL = 0x16, SnRXBUF = 0x1E, SnTXBUF = 0x1F, SnTXFSR = 0x20, SnTXRD = 0x22;
    const int SnTXWR = 0x24, SnRXRSR = 0x26, SnRXRD = 0x28, SnRXWR = 0x2A;
    const int TxBase = 0x4000, RxBase = 0x6000, MemSize = 0x2000;
    // MR bits
    const byte MrRst = 0x80, MrAi = 0x02, MrInd = 0x01;
    // Sn_CR
    const byte CmdOpen = 0x01, CmdListen = 0x02, CmdConnect = 0x04, CmdDiscon = 0x08, CmdClose = 0x10, CmdSend = 0x20;
    const byte CmdSendMac = 0x21, CmdSendKeep = 0x22, CmdRecv = 0x40;
    // Sn_IR
    internal const byte IrSendOk = 0x10, IrTimeout = 0x08, IrRecv = 0x04, IrDiscon = 0x02, IrCon = 0x01;
    // Sn_SR
    internal const byte SrClosed = 0x00, SrInit = 0x13, SrListen = 0x14, SrSynSent = 0x15, SrEstablished = 0x17;
    internal const byte SrCloseWait = 0x1C, SrUdp = 0x22, SrIpRaw = 0x32, SrMacRaw = 0x42;
    // Sn_MR protocols
    const int ProtoTcp = 1, ProtoUdp = 2, ProtoIpRaw = 3, ProtoMacRaw = 4;
    // SLCR / SLIR
    const byte SlPing = 0x01, SlArp = 0x02, SlTimeout = 0x04;

    readonly byte[] _mem = new byte[0x8000];
    readonly HostSocket[] _sockets = new HostSocket[4];
    readonly ushort[] _rsrLatch = new ushort[4], _fsrLatch = new ushort[4];
    readonly string _interfaceId;
    readonly IPAddress _bind;                          // local address of the sockets of the PC (null: the system)
    readonly HostNetworkCard _card;                    // settings given by DHCP (null: no card)
    // what the threads of the network finished (connections, pings): done on the thread of the emulation
    readonly ConcurrentQueue<Action> _done = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    long _lastPoll;
    int _address;                                      // IDM_AR

    /// <summary>The chip, on the network card <paramref name="interfaceId"/> of the PC (empty: that of the default route).</summary>
    public W5100S(string interfaceId)
    {
        _interfaceId = string.IsNullOrWhiteSpace(interfaceId) ? null : interfaceId;
        _bind = M4Network.BindAddress(_interfaceId);
        _card = M4Network.CardSettings(_interfaceId);
        for (int i = 0; i < 4; i++)
            _sockets[i] = new HostSocket(this, i);
        Reset();
    }

    /// <summary>The address of the CPC on the network: that of the card of the PC.</summary>
    public IPAddress Address => _card?.Ip;

    // ------------------------------------------------------------------ ports &FD20-&FD23
    /// <summary>Write to a port of the board (false: not one of its ports).</summary>
    public bool Out(ushort port, byte value)
    {
        switch (port)
        {
            case 0xFD20:
                Write(MR, value);
                return true;
            case 0xFD21:
                _address = (value << 8) | (_address & 0xFF);
                return true;
            case 0xFD22:
                _address = (_address & 0xFF00) | value;
                return true;
            case 0xFD23:
                Write(_address, value);
                Increment();
                return true;
        }
        return false;
    }

    /// <summary>Read of a port of the board (false: not one of its ports).</summary>
    public bool In(ushort port, out byte value)
    {
        switch (port)
        {
            case 0xFD20:
                value = _mem[MR];
                return true;
            case 0xFD21:
                value = (byte)(_address >> 8);
                return true;
            case 0xFD22:
                value = (byte)_address;
                return true;
            case 0xFD23:
                value = Read(_address);
                Increment();
                return true;
        }
        value = 0xFF;
        return false;
    }

    /// <summary>MR.AI: the address goes up, and round at the end of the TX or RX buffer of a socket.</summary>
    void Increment()
    {
        if ((_mem[MR] & MrAi) == 0)
            return;
        int next = (_address + 1) & 0xFFFF;
        if (_address >= TxBase && _address < RxBase + MemSize)
        {
            bool tx = _address < RxBase;
            for (int n = 0; n < 4; n++)
            {
                (int start, int size) = tx ? TxBuffer(n) : RxBuffer(n);
                if (size > 0 && _address == start + size - 1)
                {
                    next = start;
                    break;
                }
            }
        }
        _address = next;
    }

    // ------------------------------------------------------------------ registers
    static int Socket(int address) => (address - 0x400) >> 8;

    ushort Word(int address) => (ushort)((_mem[address] << 8) | _mem[address + 1]);

    void SetWord(int address, int value)
    {
        _mem[address] = (byte)(value >> 8);
        _mem[address + 1] = (byte)value;
    }

    internal int Reg(int n) => 0x400 + 0x100 * n;

    internal byte SocketRegister(int n, int offset) => _mem[Reg(n) + offset];

    internal void SetSocketRegister(int n, int offset, byte value) => _mem[Reg(n) + offset] = value;

    internal ushort SocketWord(int n, int offset) => Word(Reg(n) + offset);

    internal void SetSocketWord(int n, int offset, int value) => SetWord(Reg(n) + offset, value);

    byte Read(int address)
    {
        address &= 0xFFFF;
        if (address >= 0x8000)
            return 0;
        if (address == IR)
        {
            Poll(false);
            byte ir = (byte)(_mem[IR] & 0xF0);
            for (int n = 0; n < 4; n++)
                if (SocketRegister(n, SnIR) != 0)
                    ir |= (byte)(1 << n);
            return ir;
        }
        if (address >= 0x400 && address < 0x800)
        {
            int n = Socket(address), offset = address & 0xFF;
            switch (offset)
            {
                case SnCR:
                    return 0;                                       // the commands are done at once
                case SnIR:
                case SnSR:
                    Poll(false);
                    break;
                case SnTXFSR:
                    _fsrLatch[n] = FreeTx(n);
                    return (byte)(_fsrLatch[n] >> 8);
                case SnTXFSR + 1:
                    return (byte)_fsrLatch[n];
                case SnRXRSR:
                    Poll(false);
                    _rsrLatch[n] = ReceivedSize(n);
                    return (byte)(_rsrLatch[n] >> 8);
                case SnRXRSR + 1:
                    return (byte)_rsrLatch[n];
            }
        }
        return _mem[address];
    }

    void Write(int address, byte value)
    {
        address &= 0xFFFF;
        if (address >= 0x8000)
            return;
        if (address >= 0x400 && address < 0x800)
        {
            int n = Socket(address), offset = address & 0xFF;
            switch (offset)
            {
                case SnCR:
                    Command(n, value);
                    return;
                case SnIR:
                    _mem[address] &= (byte)~value;                  // 1 clears
                    return;
                case SnSR:
                case SnTXFSR:
                case SnTXFSR + 1:
                case SnTXRD:
                case SnTXRD + 1:
                case SnRXRSR:
                case SnRXRSR + 1:
                case SnRXWR:
                case SnRXWR + 1:
                    return;                                         // read only
                case SnRXBUF:
                case SnTXBUF:
                    _mem[address] = value is 0 or 1 or 2 or 4 or 8 ? value : (byte)2;
                    SyncMemorySizeRegisters();
                    return;
            }
            _mem[address] = value;
            return;
        }
        switch (address)
        {
            case MR:
                if ((value & MrRst) != 0)
                {
                    Reset();
                    return;
                }
                _mem[MR] = (byte)(value | MrInd);
                return;
            case IR:
                _mem[IR] &= (byte)~(value & 0xF0);
                return;
            case RMSR:
            case TMSR:
                _mem[address] = value;
                for (int n = 0; n < 4; n++)
                    _mem[Reg(n) + (address == RMSR ? SnRXBUF : SnTXBUF)] = (byte)(1 << ((value >> (2 * n)) & 3));
                return;
            case SLCR:
                SocketLessCommand(value);
                return;
            case SLIR:
                _mem[SLIR] &= (byte)~value;
                return;
            case VERR:
            case PHYSR:
                return;                                             // read only
        }
        if (address < 0x4000 && address >= 0x100)
            return;                                                 // nothing there
        _mem[address] = value;
    }

    /// <summary>The memory sizes of the sockets in RMSR / TMSR, from Sn_RXBUF_SIZE / Sn_TXBUF_SIZE.</summary>
    void SyncMemorySizeRegisters()
    {
        int rx = 0, tx = 0;
        for (int n = 0; n < 4; n++)
        {
            rx |= Code(SocketRegister(n, SnRXBUF)) << (2 * n);
            tx |= Code(SocketRegister(n, SnTXBUF)) << (2 * n);
        }
        _mem[RMSR] = (byte)rx;
        _mem[TMSR] = (byte)tx;

        static int Code(byte kb) => kb switch { 8 => 3, 4 => 2, 2 => 1, _ => 0 };
    }

    /// <summary>The TX buffer of a socket: its address in the chip and its size (the sizes before it, in order).</summary>
    internal (int Start, int Size) TxBuffer(int n) => Buffer(n, SnTXBUF, TxBase);

    internal (int Start, int Size) RxBuffer(int n) => Buffer(n, SnRXBUF, RxBase);

    (int Start, int Size) Buffer(int n, int sizeRegister, int b)
    {
        int start = b;
        for (int i = 0; i < n; i++)
            start += SocketRegister(i, sizeRegister) * 1024;
        int size = SocketRegister(n, sizeRegister) * 1024;
        if (start + size > b + MemSize)
            size = Math.Max(0, b + MemSize - start);
        return (start, size);
    }

    ushort FreeTx(int n)
    {
        int size = TxBuffer(n).Size;
        int used = (ushort)(SocketWord(n, SnTXWR) - SocketWord(n, SnTXRD));
        return (ushort)Math.Max(0, size - used);
    }

    ushort ReceivedSize(int n) => (ushort)(SocketWord(n, SnRXWR) - SocketWord(n, SnRXRD));

    internal int FreeRx(int n) => RxBuffer(n).Size - ReceivedSize(n);

    /// <summary>The bytes written by the CPC from Sn_TX_RD to Sn_TX_WR (taken: Sn_TX_RD goes to Sn_TX_WR).</summary>
    byte[] TakeTx(int n)
    {
        (int start, int size) = TxBuffer(n);
        ushort rd = SocketWord(n, SnTXRD), wr = SocketWord(n, SnTXWR);
        int length = Math.Min((ushort)(wr - rd), size);
        byte[] data = new byte[length];
        for (int i = 0; i < length; i++)
            data[i] = _mem[start + ((rd + i) & (size - 1))];
        SetSocketWord(n, SnTXRD, wr);
        return data;
    }

    /// <summary>Bytes received for the CPC, put at Sn_RX_WR (false: no room).</summary>
    internal bool PutRx(int n, ReadOnlySpan<byte> data)
    {
        if (data.Length == 0 || data.Length > FreeRx(n))
            return false;
        (int start, int size) = RxBuffer(n);
        ushort wr = SocketWord(n, SnRXWR);
        for (int i = 0; i < data.Length; i++)
            _mem[start + ((wr + i) & (size - 1))] = data[i];
        SetSocketWord(n, SnRXWR, wr + data.Length);
        Interrupt(n, IrRecv);
        return true;
    }

    internal void Interrupt(int n, byte flags) => _mem[Reg(n) + SnIR] |= flags;

    internal void SetStatus(int n, byte status) => _mem[Reg(n) + SnSR] = status;

    internal byte Status(int n) => _mem[Reg(n) + SnSR];

    internal void Post(Action action) => _done.Enqueue(action);

    internal IPAddress BindAddress => _bind;

    internal IPAddress DestinationAddress(int n) =>
        new([SocketRegister(n, SnDIPR), SocketRegister(n, SnDIPR + 1), SocketRegister(n, SnDIPR + 2), SocketRegister(n, SnDIPR + 3)]);

    internal ushort DestinationPort(int n) => SocketWord(n, SnDPORT);

    internal ushort SourcePort(int n) => SocketWord(n, SnPORT);

    internal void SetDestination(int n, IPEndPoint peer)
    {
        byte[] ip = peer.Address.MapToIPv4().GetAddressBytes();
        for (int i = 0; i < 4; i++)
            SetSocketRegister(n, SnDIPR + i, ip[i]);
        SetSocketWord(n, SnDPORT, peer.Port);
        for (int i = 0; i < 6; i++)
            SetSocketRegister(n, SnDHAR + i, i == 0 ? (byte)0x02 : ip[Math.Min(i - 1, 3)]);
    }

    // ------------------------------------------------------------------ reset, commands
    /// <summary>Reset (power on, MR.RST): default registers, sockets closed.</summary>
    public void Reset()
    {
        foreach (HostSocket s in _sockets)
            s?.Close();
        Array.Clear(_mem);
        _mem[MR] = MrInd;
        SetWord(RTR, 0x07D0);
        _mem[RCR] = 0x08;
        _mem[RMSR] = 0x55;
        _mem[TMSR] = 0x55;
        _mem[PHYSR] = 0x39;                                // link up, 100 Mb/s, full duplex, auto-negotiation
        _mem[VERR] = 0x51;
        SetWord(0x4D, 0x07D0);                             // SLRTR
        _mem[0x4F] = 0x08;                                 // SLRCR
        for (int n = 0; n < 4; n++)
        {
            int r = Reg(n);
            for (int i = 0; i < 6; i++)
                _mem[r + SnDHAR + i] = 0xFF;
            _mem[r + SnTTL] = 0x80;
            _mem[r + 0x15] = 0x00;                         // TOS
            _mem[r + SnRXBUF] = 2;
            _mem[r + SnTXBUF] = 2;
            SetWord(r + SnMSSR, 0x05B4);
        }
        _address = 0;
    }

    void Command(int n, byte command)
    {
        HostSocket s = _sockets[n];
        int proto = SocketRegister(n, SnMR) & 0x0F;
        switch (command)
        {
            case CmdOpen:
                s.Close();
                SetSocketWord(n, SnTXRD, 0);
                SetSocketWord(n, SnTXWR, 0);
                SetSocketWord(n, SnRXRD, 0);
                SetSocketWord(n, SnRXWR, 0);
                SetSocketRegister(n, SnIR, 0);
                switch (proto)
                {
                    case ProtoTcp:
                        SetStatus(n, SrInit);
                        break;
                    case ProtoUdp:
                        SetStatus(n, s.OpenUdp() ? SrUdp : SrClosed);
                        break;
                    case ProtoIpRaw:
                        SetStatus(n, SrIpRaw);
                        break;
                    case ProtoMacRaw when n == 0:
                        SetStatus(n, SrMacRaw);
                        break;
                    default:
                        SetStatus(n, SrClosed);
                        break;
                }
                break;
            case CmdListen:
                if (Status(n) == SrInit)
                    SetStatus(n, s.Listen() ? SrListen : SrClosed);
                break;
            case CmdConnect:
                if (Status(n) == SrInit)
                {
                    SetStatus(n, SrSynSent);
                    s.Connect(DestinationAddress(n), DestinationPort(n));
                }
                break;
            case CmdDiscon:
                if (proto == ProtoTcp)
                {
                    s.Close();
                    SetStatus(n, SrClosed);
                    Interrupt(n, IrDiscon);
                }
                break;
            case CmdClose:
                s.Close();
                SetStatus(n, SrClosed);
                break;
            case CmdSend:
            case CmdSendMac:
                Send(n, TakeTx(n));
                break;
            case CmdSendKeep:
                Interrupt(n, IrSendOk);
                break;
            case CmdRecv:
                Poll(true);                                // room made: more can come in
                break;
        }
    }

    void Send(int n, byte[] data)
    {
        HostSocket s = _sockets[n];
        switch (Status(n))
        {
            case SrEstablished:
            case SrCloseWait:
                s.SendTcp(data);
                break;
            case SrUdp:
                if (DestinationPort(n) == 67)
                    Dhcp(n, data);                         // answered by the emulator
                else
                    s.SendUdp(data, DestinationAddress(n), DestinationPort(n));
                break;
            case SrIpRaw:
                if (SocketRegister(n, SnPROTO) == 1)
                    Icmp(n, data, DestinationAddress(n));
                break;
        }
        Interrupt(n, IrSendOk);
    }

    // ------------------------------------------------------------------ network
    /// <summary>
    /// What came from the network (data, connections, pings): put in the chip. Called every frame, and when the CPC
    /// reads a status (at most every millisecond, unless <paramref name="now"/>).
    /// </summary>
    public void Poll(bool now)
    {
        long t = _clock.ElapsedTicks;
        if (!now && t - _lastPoll < Stopwatch.Frequency / 1000)
            return;
        _lastPoll = t;
        while (_done.TryDequeue(out Action a))
            a();
        foreach (HostSocket s in _sockets)
            s.Poll();
    }

    public void Dispose()
    {
        foreach (HostSocket s in _sockets)
            s.Close();
    }
}
