using System.Net;

namespace CapriceForever.Core.Host;

/// <summary>The settings of a network card of the PC: its IPv4 address, mask, gateway, DNS server and MAC address.</summary>
public sealed record HostNetworkCard(IPAddress Ip, IPAddress Mask, IPAddress Gateway, IPAddress Dns, byte[] Mac);
