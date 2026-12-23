// CapriceForever.Core - The exact state of the machine between two frames, in one block of fixed size: the blocks of
// memory of the rewind (CpcMachine.Rewind.cs: RAM, Z80, CRTC, Gate Array, PPI, PSG, FDC and the heads of the drives,
// tape, ASIC). For the save states of the libretro core (RetroArch: states, its rewind, run-ahead). The blocks hold
// pointers of the engine: a state is only good for the machine that made it (the same session); a snapshot (SNA)
// is what goes from one session to another.
using System;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Size of the state (bytes).</summary>
    public int StateSize
    {
        get
        {
            if (_rwRegions == null)
                BuildRewindRegions();
            return _rwSize;
        }
    }

    /// <summary>The state of the machine in <paramref name="state"/> (<see cref="StateSize"/> bytes).</summary>
    public void SaveState(byte[] state)
    {
        if (_rwRegions == null)
            BuildRewindRegions();
        if (state.Length < _rwSize)
            throw new ArgumentException("state too small");
        ReadState(state);
    }

    /// <summary>The machine put back in a state made by <see cref="SaveState"/> on this machine.</summary>
    public void LoadState(byte[] state)
    {
        if (_rwRegions == null)
            BuildRewindRegions();
        if (state.Length < _rwSize)
            throw new ArgumentException("state too small");
        WriteState(state);
    }
}
