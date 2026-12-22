// CapriceForever.Core - The Symbiface II besides its mouse (&FD10, in the engine): its clock (SymbifaceRtc, &FD14
// data, &FD15 register), there when the mouse is used as a Symbiface II mouse (Entrées > Souris comme souris
// Symbiface). SymbOS needs it to find the board and use its mouse.
namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    internal static bool SymbifacePortsActive;
    readonly SymbifaceRtc _symbifaceRtc = new();

    void UpdateSymbifacePorts() => SymbifacePortsActive = _mouseDevice == CpcMouseDevice.Symbiface;

    /// <summary>Write to a port (hook in z80_OUT_handler): the clock.</summary>
    internal static void OnSymbifaceOut(ushort port, byte value)
    {
        CpcMachine m = _running;
        if (m == null || m._mouseDevice != CpcMouseDevice.Symbiface)
            return;
        if (port == 0xFD15)
            m._symbifaceRtc.Select(value);
        else if (port == 0xFD14)
            m._symbifaceRtc.Write(value);
    }

    /// <summary>Read of a port (hook in z80_IN_handler): the clock.</summary>
    internal static void OnSymbifaceIn(ushort port, byte* value, byte* update)
    {
        CpcMachine m = _running;
        if (port != 0xFD14 || m == null || m._mouseDevice != CpcMouseDevice.Symbiface)
            return;
        *value &= m._symbifaceRtc.Read();
        (*update)++;
    }
}
