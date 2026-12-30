// CapriceForever.Core - Hooks called by the generated engine (put there by tools/patches.py): debugging tools, drive noises,
// speech synthesizers, YM recording, M4 Board.
using CapriceForever.Core.Host;

namespace CapriceForever.Core;

public static unsafe partial class Native
{
    /// <summary>
    /// Write of a DMA channel into a PSG register (hook put in the generated engine by tools/patches.py):
    /// the voice is noted as played by this channel, its volume is 0 when the channel is muted.
    /// </summary>
    public static void AsicDmaWriteAY(tNativeCPC* NativeCPC, int channel, uint register, byte value)
    {
        int voice = register switch
        {
            0 or 1 or 8 => 0,
            2 or 3 or 9 => 1,
            4 or 5 or 10 => 2,
            _ => -1
        };
        if (voice >= 0)
            AsicTools.VoiceOwner[channel, voice] = AsicTools.Frame + 1;
        if (AsicTools.DmaMuted[channel] && register is >= 8 and <= 10)
            value = 0;
        audio_set_AY_Register(NativeCPC->PSG, register, value);
    }
}

public static unsafe partial class Native
{
    /// <summary>Step of the FDC head by one track (hook put at the start of fdc_head_step by tools/patches.py).</summary>
    public static void FdcHeadStepSound(tFDC* FDC) => CpcMachine.OnFdcHeadStep();
}

public static unsafe partial class Native
{
    /// <summary>Read of a port (hook put in z80_IN_handler by tools/patches.py): speech synthesizers (SP0256).</summary>
    public static void SpeechIn(tNativeCPC* NativeCPC, ushort port, byte* value, byte* update) =>
        CpcMachine.OnSpeechIn(port, value, update);

    /// <summary>Write to a port (hook put in z80_OUT_handler by tools/patches.py): speech synthesizers (SP0256).</summary>
    public static void SpeechOut(tNativeCPC* NativeCPC, ushort port, byte value) => CpcMachine.OnSpeechOut(port, value);

    /// <summary>A speech synthesizer is plugged: the hooks are called.</summary>
    public static bool SpeechPortsActive => CpcMachine.SpeechPortsActive;
}

public static unsafe partial class Native
{
    /// <summary>A YM recording runs (Son > Enregistrer le son dans un fichier YM): the hook is called.</summary>
    public static bool YmHookActive => CpcMachine.YmHookActive;

    /// <summary>Write of a register of a PSG (hook put in audio_set_AY_Register by tools/patches.py): YM recording.</summary>
    public static void YmRegisterWrite(tPSG* PSG, uint register) => CpcMachine.OnAyRegisterWrite(PSG, register);
}

public static unsafe partial class Native
{
    /// <summary>An M4 Board is plugged (its ROM is there): the hook is called.</summary>
    public static bool M4PortsActive => CpcMachine.M4PortsActive;

    /// <summary>Write to a port (hook put in z80_OUT_handler by tools/patches.py): the commands of the M4 Board.</summary>
    public static void M4Out(tNativeCPC* NativeCPC, ushort port, byte value) => CpcMachine.OnM4Out(port, value);
}

public static unsafe partial class Native
{
    /// <summary>A USIfAC II is plugged: the hooks of its ports are called.</summary>
    public static bool UsifacPortsActive => CpcMachine.UsifacPortsActive;

    /// <summary>
    /// Its ROM in the memory of the engine (null: no USIfAC II): when the upper ROM seen by the CPU is this one, the reads
    /// go to the PIC of the board (hook in read_mem and read_mem_plus).
    /// </summary>
    public static byte* UsifacRomData;

    /// <summary>Write to a port (hook at the start of z80_OUT_handler): the value as the CPC gets it.</summary>
    public static uint UsifacOut(tNativeCPC* NativeCPC, ushort port, uint value) => CpcMachine.OnUsifacOut(port, value);

    /// <summary>Read of a port (hook in z80_IN_handler).</summary>
    public static void UsifacIn(tNativeCPC* NativeCPC, ushort port, byte* value, byte* update) =>
        CpcMachine.OnUsifacIn(port, value, update);

    /// <summary>Read of the CPU in the ROM of the USIfAC II.</summary>
    public static byte UsifacRead(tNativeCPC* NativeCPC, uint address) => CpcMachine.OnUsifacRead(address);
}

public static unsafe partial class Native
{
    /// <summary>A Symbiface II is there (its mouse is used): the hooks of its clock are called.</summary>
    public static bool SymbifacePortsActive => CpcMachine.SymbifacePortsActive;

    /// <summary>Write to a port (hook in z80_OUT_handler): the clock of the Symbiface II.</summary>
    public static void SymbifaceOut(tNativeCPC* NativeCPC, ushort port, byte value) => CpcMachine.OnSymbifaceOut(port, value);

    /// <summary>Read of a port (hook in z80_IN_handler): the clock of the Symbiface II.</summary>
    public static void SymbifaceIn(tNativeCPC* NativeCPC, ushort port, byte* value, byte* update) =>
        CpcMachine.OnSymbifaceIn(port, value, update);

    /// <summary>The blocks of 512 KB of the extended RAM (port &amp;78xx-&amp;7Fxx): 7 for 4 MB, 3 for the 2 MB of the RSF3.</summary>
    public static int Ram4mBlockMask = 7;

    /// <summary>The window of the ROMs of the Symbiface II at &amp;4000 is open: the hook of ga_memory_manager is called.</summary>
    public static bool Symbiface2RomWindowActive => CpcMachine.Symbiface2RomWindowActive;

    /// <summary>End of ga_memory_manager: the ROM of the Symbiface II selected by &amp;DFxx at &amp;4000-&amp;7FFF.</summary>
    public static void Symbiface2RomWindow(tNativeCPC* NativeCPC) => CpcMachine.OnSymbiface2RomWindow(NativeCPC);

    /// <summary>A cartridge that switches its content is plugged (XPR, CRO, extended CPR): the hook of read_mem_plus is called.</summary>
    public static bool CartridgeBusActive => CpcMachine.CartridgeBusActive;

    /// <summary>A read of the CPU on a Plus (hook in read_mem_plus): the switches of the cartridge.</summary>
    public static byte CartridgeRead(tNativeCPC* NativeCPC, uint address) => CpcMachine.OnCartridgeRead(NativeCPC, address);
}

public static unsafe partial class Native
{
    /// <summary>The lines of the image around the aim of a lightgun or the lightpen (-1: none): the hook is called there.</summary>
    public static int LightgunProbeTop = -1, LightgunProbeBottom = -1;

    /// <summary>A character drawn on those lines (hook in the video engines): CpcMachine.LightgunProbe.cs.</summary>
    public static void LightgunProbe(tNativeCPC* NativeCPC) => CpcMachine.OnLightgunProbe(NativeCPC);
}

public static unsafe partial class Native
{
    /// <summary>A Dobbertin HD20 is plugged: the hooks of its ports are called.</summary>
    public static bool Hd20PortsActive => CpcMachine.Hd20PortsActive;

    /// <summary>Write to a port (hook in z80_OUT_handler): the SASI controller of the HD20.</summary>
    public static void Hd20Out(tNativeCPC* NativeCPC, ushort port, byte value) => CpcMachine.OnHd20Out(port, value);

    /// <summary>Read of a port (hook in z80_IN_handler): the SASI controller of the HD20.</summary>
    public static void Hd20In(tNativeCPC* NativeCPC, ushort port, byte* value, byte* update) =>
        CpcMachine.OnHd20In(port, value, update);
}

public static unsafe partial class Native
{
    /// <summary>A Net4CPC is plugged: the hooks of its ports are called.</summary>
    public static bool Net4CpcPortsActive => CpcMachine.Net4CpcPortsActive;

    /// <summary>Write to a port (hook in z80_OUT_handler): the W5100S of the Net4CPC.</summary>
    public static void Net4CpcOut(tNativeCPC* NativeCPC, ushort port, byte value) => CpcMachine.OnNet4CpcOut(port, value);

    /// <summary>Read of a port (hook in z80_IN_handler): the W5100S of the Net4CPC.</summary>
    public static void Net4CpcIn(tNativeCPC* NativeCPC, ushort port, byte* value, byte* update) =>
        CpcMachine.OnNet4CpcIn(port, value, update);
}

public static unsafe partial class Native
{
    /// <summary>
    /// A breakpoint on a port exists (CpcMachine.Conditions.cs), or a window notes the palettes of the lines
    /// (CpcMachine.PaletteLines.cs): the hooks of the ports are called.
    /// </summary>
    public static bool PortBreakpointsActive => CpcMachine.PortBreakpointsActive || CpcMachine.PaletteLinesActive;

    /// <summary>A port of a breakpoint was reached: IsBreakpointDetected stops the engine before the next instruction.</summary>
    public static bool PortBreakpointHit => CpcMachine.PortBreakpointHit;

    /// <summary>Write to a port (hook in z80_OUT_handler): a breakpoint on it.</summary>
    public static void PortBreakpointOut(tNativeCPC* NativeCPC, ushort port, byte value) => CpcMachine.OnPortBreakpoint(port, value, true);

    /// <summary>Read of a port (hook in z80_IN_handler): a breakpoint on it.</summary>
    public static void PortBreakpointIn(tNativeCPC* NativeCPC, ushort port) => CpcMachine.OnPortBreakpoint(port, 0, false);

    /// <summary>The execution history of the debugger is kept (CpcMachine.History.cs).</summary>
    public static bool ExecutionHistoryActive => CpcMachine.ExecutionHistoryActive;

    /// <summary>Before an instruction (hook in Native_CPCExecute): it goes to the execution history.</summary>
    public static void RecordExecution(tNativeCPC* NativeCPC) => CpcMachine.RecordExecution(NativeCPC);
}
