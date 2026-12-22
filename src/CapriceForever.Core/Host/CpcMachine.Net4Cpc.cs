// CapriceForever.Core - The Net4CPC (option of the machine): an Ethernet board with a WIZnet W5100S, without ROM
// (SymbOS and the KCNet utilities drive the chip), on the ports &FD20-&FD23 (W5100S.cs). Its network is that of a
// network card of the PC.
namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    internal static bool Net4CpcPortsActive;
    W5100S _net4cpc;

    /// <summary>The W5100S of the Net4CPC (null: no Net4CPC).</summary>
    public W5100S Net4Cpc => _net4cpc;

    void SetupNet4Cpc()
    {
        _net4cpc?.Dispose();
        _net4cpc = _settings.Net4Cpc != null ? new W5100S(_settings.Net4Cpc) : null;
        Net4CpcPortsActive = _net4cpc != null;
    }

    /// <summary>Reset of the CPC: the RESET line of the bus resets the W5100S (its sockets are closed).</summary>
    void ResetNet4Cpc() => _net4cpc?.Reset();

    /// <summary>Every frame: what came from the network.</summary>
    void TickNet4Cpc() => _net4cpc?.Poll(true);

    void DisposeNet4Cpc()
    {
        _net4cpc?.Dispose();
        _net4cpc = null;
        Net4CpcPortsActive = false;
    }

    /// <summary>Write to a port (hook in z80_OUT_handler).</summary>
    internal static void OnNet4CpcOut(ushort port, byte value)
    {
        if ((port & 0xFFFC) == 0xFD20)
            _running?._net4cpc?.Out(port, value);
    }

    /// <summary>Read of a port (hook in z80_IN_handler).</summary>
    internal static void OnNet4CpcIn(ushort port, byte* value, byte* update)
    {
        if ((port & 0xFFFC) != 0xFD20 || _running?._net4cpc is not W5100S chip || !chip.In(port, out byte b))
            return;
        *value &= b;
        (*update)++;
    }
}
