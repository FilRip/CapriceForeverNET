// CapriceForever.Core - The Symbiface II besides its mouse (&FD10, in the engine): its clock (SymbifaceRtc, &FD14
// data, &FD15 register), there when the mouse is used as a Symbiface II mouse (Entrées > Souris comme souris
// Symbiface) and with a Cyboard (a Symbiface II with a network). SymbOS needs it to find the board and use its mouse.
namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    internal static bool SymbifacePortsActive;
    readonly SymbifaceRtc _symbifaceRtc = new();

    void UpdateSymbifacePorts() => SymbifacePortsActive = HasSymbifaceClock;

    /// <summary>The clock of the Symbiface II answers: its mouse is used, or a Cyboard or a Symbiface II is plugged.</summary>
    bool HasSymbifaceClock => _mouseDevice == CpcMouseDevice.Symbiface || _settings.Cyboard || HasSymbiface2 || HasRsf3;

    /// <summary>A Cyboard is plugged (option of the machine): its PS/2 mouse is the Symbiface II mouse.</summary>
    public bool HasCyboard => _settings.Cyboard;

    /// <summary>Write to a port (hook in z80_OUT_handler): the clock; with a Symbiface II, its ROMs (&amp;DFxx, &amp;FD11, &amp;FD17).</summary>
    internal static void OnSymbifaceOut(ushort port, byte value)
    {
        CpcMachine m = _running;
        if (m == null || !m.HasSymbifaceClock)
            return;
        if (m._rsf3 != null && port >= 0xFD40 && port <= 0xFD4F)
        {
            m._rsf3.Out(port, value);
            return;
        }
        if (m.HasSymbiface2 || (m._rsf3 != null && m._rsf3.Sf2Enabled))
            m.Symbiface2Out(port, value);
        if (port == 0xFD15)
            m._symbifaceRtc.Select(value);
        else if (port == 0xFD14)
            m._symbifaceRtc.Write(value);
    }

    /// <summary>Read of a port (hook in z80_IN_handler): the clock; with a Cyboard or a Symbiface II, the alternate status
    /// of its disk (&amp;FD06); with a Symbiface II, its ROMs (&amp;FD11, &amp;FD17).</summary>
    internal static void OnSymbifaceIn(ushort port, byte* value, byte* update)
    {
        CpcMachine m = _running;
        if (m != null && m._rsf3 != null && port >= 0xFD40 && port <= 0xFD4F)
        {
            *value = m._rsf3.In(port);
            *update = 1;
            return;
        }
        if (m != null && (m.HasSymbiface2 || (m._rsf3 != null && m._rsf3.Sf2Enabled)))
            m.Symbiface2In(port);
        if (port == 0xFD06 && m != null && (m._settings.Cyboard || m.HasSymbiface2) && m.NativeCPC->UseXMass != 0)
        {
            *value &= m.NativeCPC->IDE->reg_status;
            (*update)++;
            return;
        }
        if (port != 0xFD14 || m == null || !m.HasSymbifaceClock)
            return;
        *value &= m._symbifaceRtc.Read();
        (*update)++;
    }
}
