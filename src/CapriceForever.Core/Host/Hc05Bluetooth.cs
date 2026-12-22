// CapriceForever.Core - HC-05 Bluetooth module on the serial port of the USIfAC II: a serial link without wire, the bytes
// written to &FBD0 go to the device paired, those it sends come back into the receive buffer. The device paired is:
// - a serial port of the PC ("COM3", "/dev/ttyUSB0"...): a real port, a virtual one (com0com: the Windows program of
//   the board on the other end) or the port of a PC paired with a real HC-05; opened at the speed of the serial port
//   of the board;
// - a TCP connection: "host:port" (the module connects, and connects again when the link is lost), or ":port" (the
//   module waits for a connection on that port: another emulator, a bridge TCP - COM...).
// Without link (not opened, not connected), the module answers its AT commands (AT, AT+UART, AT+ROLE, AT+NAME...), as
// a real HC-05 in AT mode.
using System;
using System.Collections.Concurrent;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CapriceForever.Core.Host;

public sealed class Hc05Bluetooth : IUsifacSerialModule
{
    readonly Action<byte> _send;
    readonly string _portName;                        // serial port of the PC, or null
    readonly string _host;                            // TCP: host to connect to (null: wait for a connection)
    readonly int _tcpPort;
    readonly ConcurrentQueue<byte[]> _received = new();
    readonly StringBuilder _line = new();
    readonly CancellationTokenSource _cancel = new();
    byte[] _pending;
    int _pendingAt;
    SerialPort _serial;
    int _serialBaud;
    volatile Socket _socket;
    Socket _listener;
    string _name = "HC-05";
    int _connectAt;                                   // frames before the next try to connect

    /// <summary>The device paired is a serial port of the PC.</summary>
    public bool IsSerialPort => _portName != null;

    /// <summary>
    /// Module whose link is <paramref name="target"/>: a serial port of the PC ("COM3"), "host:port" (TCP, the module
    /// connects) or ":port" (TCP, the module waits for a connection).
    /// </summary>
    public Hc05Bluetooth(string target, Action<byte> send)
    {
        _send = send;
        target = (target ?? "").Trim();
        int colon = target.LastIndexOf(':');
        if (colon >= 0 && int.TryParse(target[(colon + 1)..], out int port) && port is > 0 and < 65536)
        {
            _host = colon == 0 ? null : target[..colon].Trim('[', ']');
            _tcpPort = port;
            if (_host == null)
                Listen();
        }
        else
            _portName = target;
    }

    /// <summary>The serial ports of the PC.</summary>
    public static string[] SerialPorts()
    {
        try
        {
            return SerialPort.GetPortNames();
        }
        catch (Exception)
        {
            return [];
        }
    }

    public void Dispose()
    {
        _cancel.Cancel();
        CloseSerial();
        CloseSocket();
        _listener?.Dispose();
    }

    public void Reset()
    {
        _line.Clear();
        _pending = null;
        while (_received.TryDequeue(out _))
        {
        }
    }

    bool Linked => _serial is { IsOpen: true } || _socket is { Connected: true };

    // ------------------------------------------------------------------ bytes of the CPC
    public void Write(byte b)
    {
        try
        {
            if (_serial is { IsOpen: true })
            {
                _serial.BaseStream.WriteByte(b);
                return;
            }
            if (_socket is { Connected: true } s)
            {
                s.Send([b]);
                return;
            }
        }
        catch (Exception)
        {
            CloseSocket();
        }
        // no link: AT mode
        if (b == '\n')
        {
            string line = _line.ToString().Trim('\r', '\n', ' ', '\0');
            _line.Clear();
            if (line.Length > 0)
                Command(line);
        }
        else if (_line.Length < 128)
            _line.Append((char)b);
    }

    void Reply(string s)
    {
        foreach (char c in s)
            _send((byte)c);
    }

    void Command(string line)
    {
        // what came before the command (bytes for the USB key at another speed...) is left out
        int at = line.IndexOf("AT", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            Reply("ERROR:(0)\r\n");
            return;
        }
        line = line[at..];
        string upper = line.ToUpperInvariant();
        int eq = upper.IndexOf('=');
        string name = (eq < 0 ? upper : upper[..eq]).TrimEnd('?');
        bool query = eq < 0 && upper.EndsWith('?');
        string value = eq < 0 ? "" : line[(eq + 1)..];
        switch (name)
        {
            case "AT":
            case "AT+RESET":
            case "AT+ORGL":
            case "AT+INIT":
            case "AT+INQ":
            case "AT+CMODE":
            case "AT+PSWD":
            case "AT+PIN":
            case "AT+BIND":
            case "AT+LINK":
            case "AT+PAIR":
            case "AT+RMAAD":
                Reply(query ? $"+{name[3..]}:0\r\nOK\r\n" : "OK\r\n");
                break;
            case "AT+VERSION":
                Reply("+VERSION:3.0-20170601\r\nOK\r\n");
                break;
            case "AT+ADDR":
                Reply("+ADDR:98d3:31:fd5e2a\r\nOK\r\n");
                break;
            case "AT+NAME":
                if (query)
                    Reply($"+NAME:{_name}\r\nOK\r\n");
                else
                {
                    _name = value;
                    Reply("OK\r\n");
                }
                break;
            case "AT+ROLE":
                Reply(query ? "+ROLE:0\r\nOK\r\n" : "OK\r\n");
                break;
            case "AT+UART":
                Reply(query ? $"+UART:{(_serialBaud > 0 ? _serialBaud : 38400)},0,0\r\nOK\r\n" : "OK\r\n");
                break;
            case "AT+STATE":
                Reply($"+STATE:{(Linked ? "CONNECTED" : "INITIALIZED")}\r\nOK\r\n");
                break;
            default:
                Reply("ERROR:(0)\r\n");
                break;
        }
    }

    // ------------------------------------------------------------------ link
    public void Tick(int budget, int baud)
    {
        if (_portName != null)
            KeepSerial(baud);
        else if (_host != null && _socket is not { Connected: true } && --_connectAt <= 0)
        {
            _connectAt = 100;                               // a try every 2 s
            Connect();
        }
        while (budget > 0)
        {
            if (_pending == null)
            {
                if (!_received.TryDequeue(out _pending))
                    break;
                _pendingAt = 0;
            }
            int n = Math.Min(budget, _pending.Length - _pendingAt);
            for (int i = 0; i < n; i++)
                _send(_pending[_pendingAt + i]);
            _pendingAt += n;
            budget -= n;
            if (_pendingAt >= _pending.Length)
                _pending = null;
        }
    }

    /// <summary>The serial port open, at the speed of the serial port of the board.</summary>
    void KeepSerial(int baud)
    {
        if (_serial is { IsOpen: true } && _serialBaud == baud)
            return;
        if (_serial is { IsOpen: true })
        {
            try
            {
                _serial.BaudRate = baud;
                _serialBaud = baud;
                return;
            }
            catch (Exception)
            {
                CloseSerial();
            }
        }
        if (--_connectAt > 0 || string.IsNullOrEmpty(_portName))
            return;
        _connectAt = 100;
        try
        {
            SerialPort port = new(_portName, baud, Parity.None, 8, StopBits.One) { Handshake = Handshake.None, ReadTimeout = 500 };
            port.Open();
            _serial = port;
            _serialBaud = baud;
            CancellationToken token = _cancel.Token;
            _ = Task.Run(() =>
            {
                byte[] buffer = new byte[1024];
                while (!token.IsCancellationRequested && port.IsOpen)
                {
                    try
                    {
                        int n = port.BaseStream.Read(buffer, 0, buffer.Length);
                        if (n > 0)
                            _received.Enqueue(buffer[..n]);
                    }
                    catch (TimeoutException)
                    {
                    }
                    catch (Exception)
                    {
                        break;
                    }
                }
            }, token);
        }
        catch (Exception)
        {
            CloseSerial();
        }
    }

    void CloseSerial()
    {
        try
        {
            _serial?.Close();
        }
        catch (Exception)
        {
        }
        _serial?.Dispose();
        _serial = null;
    }

    void CloseSocket()
    {
        Socket s = _socket;
        _socket = null;
        try
        {
            s?.Shutdown(SocketShutdown.Both);
        }
        catch (Exception)
        {
        }
        s?.Dispose();
    }

    /// <summary>"host:port": connection in the background.</summary>
    void Connect()
    {
        string host = _host;
        int port = _tcpPort;
        CancellationToken token = _cancel.Token;
        _ = Task.Run(async () =>
        {
            Socket s = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                IPAddress[] addresses = IPAddress.TryParse(host, out IPAddress ip) ? [ip] : await Dns.GetHostAddressesAsync(host, token);
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(1500);
                await s.ConnectAsync(Array.Find(addresses, a => a.AddressFamily == AddressFamily.InterNetwork), port, timeout.Token);
                _socket = s;
                await ReceiveLoop(s, token);
            }
            catch (Exception)
            {
                s.Dispose();
            }
        }, token);
    }

    /// <summary>":port": the connections that come (one at a time).</summary>
    void Listen()
    {
        try
        {
            Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            listener.Bind(new IPEndPoint(IPAddress.Any, _tcpPort));
            listener.Listen(1);
            _listener = listener;
            CancellationToken token = _cancel.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        Socket s = await listener.AcceptAsync(token);
                        s.NoDelay = true;
                        CloseSocket();
                        _socket = s;
                        _ = ReceiveLoop(s, token);
                    }
                }
                catch (Exception)
                {
                }
            }, token);
        }
        catch (Exception)
        {
        }
    }

    async Task ReceiveLoop(Socket s, CancellationToken token)
    {
        byte[] buffer = new byte[4096];
        try
        {
            while (!token.IsCancellationRequested)
            {
                int n = await s.ReceiveAsync(buffer, SocketFlags.None, token);
                if (n <= 0)
                    break;
                _received.Enqueue(buffer[..n]);
            }
        }
        catch (Exception)
        {
        }
        if (_socket == s)
            CloseSocket();
    }
}
