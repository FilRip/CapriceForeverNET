using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;

namespace CapriceForever.Core.Host;

public sealed partial class W5100S
{
    const int DhcpLeaseSeconds = 86400;
    const int PingTimeoutMs = 2000;

    /// <summary>
    /// A DHCP request (UDP to port 67): DISCOVER gets an OFFER, REQUEST and INFORM an ACK, with the settings of the
    /// card of the PC (its address for the CPC, its mask, gateway and DNS server).
    /// </summary>
    void Dhcp(int n, byte[] request)
    {
        if (_card == null || request.Length < 240 || request[0] != 1
            || request[236] != 0x63 || request[237] != 0x82 || request[238] != 0x53 || request[239] != 0x63)
            return;
        int type = 0;
        for (int i = 240; i + 1 < request.Length && request[i] != 255;)
        {
            if (request[i] == 0)
            {
                i++;
                continue;
            }
            if (request[i] == 53 && i + 2 < request.Length)
                type = request[i + 2];
            i += 2 + request[i + 1];
        }
        byte answer = type switch { 1 => 2, 3 => 5, 8 => 5, _ => 0 };      // OFFER, ACK
        if (answer == 0)
            return;
        IPAddress server = _card.Gateway.Equals(IPAddress.Any) ? _card.Ip : _card.Gateway;
        byte[] reply = new byte[300];
        reply[0] = 2;                                      // BOOTREPLY
        reply[1] = 1;                                      // Ethernet
        reply[2] = 6;
        Array.Copy(request, 4, reply, 4, 4);               // xid
        Array.Copy(request, 10, reply, 10, 2);             // flags
        if (type != 8)
            _card.Ip.GetAddressBytes().CopyTo(reply, 16);  // yiaddr
        server.GetAddressBytes().CopyTo(reply, 20);        // siaddr
        Array.Copy(request, 28, reply, 28, 16);            // chaddr
        reply[236] = 0x63;
        reply[237] = 0x82;
        reply[238] = 0x53;
        reply[239] = 0x63;
        int o = 240;
        Option(53, [answer]);
        Option(54, server.GetAddressBytes());
        int lease = DhcpLeaseSeconds;
        Option(51, [(byte)(lease >> 24), (byte)(lease >> 16), (byte)(lease >> 8), (byte)lease]);
        Option(1, _card.Mask.GetAddressBytes());
        if (!_card.Gateway.Equals(IPAddress.Any))
            Option(3, _card.Gateway.GetAddressBytes());
        if (!_card.Dns.Equals(IPAddress.Any))
            Option(6, _card.Dns.GetAddressBytes());
        reply[o] = 255;
        _sockets[n].Queue(UdpPacket(server, 67, reply));

        void Option(byte code, byte[] value)
        {
            reply[o++] = code;
            reply[o++] = (byte)value.Length;
            value.CopyTo(reply, o);
            o += value.Length;
        }
    }

    /// <summary>An ICMP packet of an IPRAW socket: an echo request goes through the ping of the PC.</summary>
    void Icmp(int n, byte[] data, IPAddress destination)
    {
        if (data.Length < 8 || data[0] != 8)
            return;
        byte[] payload = data[8..];
        Ping(destination, ok =>
        {
            if (!ok || Status(n) != SrIpRaw)
                return;
            byte[] answer = (byte[])data.Clone();
            answer[0] = 0;                                 // echo reply
            answer[2] = answer[3] = 0;
            ushort sum = Checksum(answer);
            answer[2] = (byte)(sum >> 8);
            answer[3] = (byte)sum;
            byte[] packet = new byte[6 + answer.Length];
            destination.GetAddressBytes().CopyTo(packet, 0);
            packet[4] = (byte)(answer.Length >> 8);
            packet[5] = (byte)answer.Length;
            answer.CopyTo(packet, 6);
            _sockets[n].Queue(packet);
        }, payload);
    }

    static ushort Checksum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i < data.Length; i += 2)
            sum += (uint)((data[i] << 8) | (i + 1 < data.Length ? data[i + 1] : 0));
        while (sum >> 16 != 0)
            sum = (sum & 0xFFFF) + (sum >> 16);
        return (ushort)~sum;
    }

    /// <summary>The ping of the PC; <paramref name="done"/> is called on the thread of the emulation.</summary>
    void Ping(IPAddress destination, Action<bool> done, byte[] payload = null)
    {
        Task.Run(async () =>
        {
            bool ok;
            try
            {
                using Ping ping = new();
                PingReply reply = payload is { Length: > 0 }
                    ? await ping.SendPingAsync(destination, PingTimeoutMs, payload)
                    : await ping.SendPingAsync(destination, PingTimeoutMs);
                ok = reply.Status == IPStatus.Success;
            }
            catch (Exception)
            {
                ok = false;
            }
            Post(() => done(ok));
        });
    }

    /// <summary>SLCR: ARP (answered at once) and PING (the ping of the PC) of SLPIPR, without a socket.</summary>
    void SocketLessCommand(byte command)
    {
        byte[] ip = [_mem[SLPIPR], _mem[SLPIPR + 1], _mem[SLPIPR + 2], _mem[SLPIPR + 3]];
        if ((command & SlArp) != 0)
        {
            _mem[SLPHAR] = 0x02;                           // a MAC address made from the IP address
            for (int i = 0; i < 4; i++)
                _mem[SLPHAR + 1 + i] = ip[i];
            _mem[SLPHAR + 5] = 0x01;
            _mem[SLIR] |= SlArp;
        }
        if ((command & SlPing) != 0)
            Ping(new IPAddress(ip), ok => _mem[SLIR] |= ok ? SlPing : SlTimeout);
        _mem[SLCR] = 0;
    }
}
