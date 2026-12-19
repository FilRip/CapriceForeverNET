// CapriceForever.Core - Games for two players over the network (Réseau > Créer / Rejoindre une partie).
// The two emulators start from the same state (that of the host, put again in a new machine on both sides) and
// then run the same frames with the same keyboard: the emulation is deterministic (as the SNR sessions show), so
// they stay identical, the "random" of the games (R register, counters, timing of the keys) included.
// At each frame, the keys pressed here (keyboard, joysticks, visual keyboard: _netLocal, no longer the matrix
// itself) go to the other side and the matrix of the CPC is that of the two players together, with the same delay
// on both sides (INetPlay: the link, Core/Net/NetLink.cs).
// The actions of the host on the machine (disks, tape, reset, STOP of the Multiface II, debugger...: the public
// methods recorded in the SNR 2 sessions) are not done at once: they go to the two machines with the keys of a
// frame to come and both apply them at the start of that frame (the guest does none of them). What restarts the
// machine (snapshot, cartridge, settings) sends the whole state again, as at the start (the Desktop does it).
using System;
using System.Collections.Generic;
using System.IO;

namespace CapriceForever.Core.Host;

/// <summary>The link with the other player.</summary>
public interface INetPlay
{
    /// <summary>This side is the host (its actions go to the two machines; those of the guest are refused).</summary>
    bool IsHost { get; }

    /// <summary>
    /// Gives the keys (and the actions, <paramref name="localEvents"/>, may be null) of this side for a frame to
    /// come and returns what the CPC does at this frame (the keys of the two players, the actions of the host);
    /// null: the link is lost. <paramref name="stateHash"/> gives the imprint of the machine now, to check that
    /// both sides are still identical.
    /// </summary>
    NetFrameData Exchange(byte[] localKeys, List<byte[]> localEvents, Func<ulong> stateHash);

    /// <summary>Why the link ended (null while it lives).</summary>
    string EndReason { get; }
}

/// <summary>What the CPC does at a frame of a network game.</summary>
public sealed class NetFrameData
{
    /// <summary>Matrix of the keyboard (10 lines, the keys of the two players).</summary>
    public byte[] Matrix;
    /// <summary>Actions of the host on the machine at this frame (type + data, as in the SNR 2 sessions), or null.</summary>
    public List<byte[]> Events;
    /// <summary>The host sends its whole machine again (it restarted): the machine of this side must start from it.</summary>
    public byte[] NewState;
}

public sealed unsafe partial class CpcMachine
{
    INetPlay _net;
    readonly List<byte[]> _netOut = new();      // actions of the host to send at the next frame
    byte[] _remapFrom = Array.Empty<byte>(), _remapTo = Array.Empty<byte>();   // Réseau > Remapper les touches envoyées
    byte[] _netLocal;           // keys pressed on this side (10 lines of the matrix, a bit at 0 = pressed)

    /// <summary>A network game is going on.</summary>
    public bool InNetGame => _net != null;

    /// <summary>The network game ended by itself (link lost, the other player left): its reason.</summary>
    public event Action<string> NetGameEnded;

    /// <summary>
    /// The host sent its whole machine again (snapshot, cartridge, settings): the game stopped on this machine, which
    /// must be started again from this state (as at the start of the game).
    /// </summary>
    public event Action<byte[]> NetStateReceived;

    /// <summary>Starts the network game from now (both machines at the same state, at the start of a frame).</summary>
    public void StartNetGame(INetPlay link)
    {
        _netLocal = new byte[16];
        for (int i = 0; i < 16; i++) _netLocal[i] = NativeCPC->keyboard_matrix[i];
        _netOut.Clear();
        _net = link;
    }

    /// <summary>Ends the network game: the keyboard is that of this side again.</summary>
    public void StopNetGame()
    {
        if (_net == null) return;
        _net = null;
        _netOut.Clear();
        for (int i = 0; i < 16; i++) NativeCPC->keyboard_matrix[i] = _netLocal[i];
        _netLocal = null;
    }

    void NetFrame()
    {
        if (_net == null) return;
        var keys = RemapKeys(_netLocal);
        List<byte[]> mine = null;
        if (_netOut.Count > 0) { mine = new List<byte[]>(_netOut); _netOut.Clear(); }
        var frame = _net.Exchange(keys, mine, StateHash);
        if (frame == null)
        {
            string reason = _net.EndReason;
            StopNetGame();
            NetGameEnded?.Invoke(reason);
            return;
        }
        if (frame.NewState != null)
        {
            StopNetGame();
            NetStateReceived?.Invoke(frame.NewState);
            return;
        }
        if (frame.Events != null)
        {
            _snrApplying = true;
            try
            {
                foreach (var e in frame.Events)
                {
                    if (e.Length == 0) continue;
                    // a bad action (disk that cannot be read...) fails the same way on both sides
                    try { ApplySnr2Event((Ev)e[0], new BinaryReader(new MemoryStream(e, 1, e.Length - 1))); }
                    catch (Exception) { }
                }
            }
            finally { _snrApplying = false; }
        }
        for (int i = 0; i < 10; i++) NativeCPC->keyboard_matrix[i] = frame.Matrix[i];
    }

    /// <summary>
    /// Start of the public methods that change the machine (after the recording of the SNR 2 sessions): true when
    /// the action must not be done now. During a network game, an action of the host goes to the two machines (at a
    /// frame to come), one of the guest is ignored (only the host changes the machine); otherwise it is recorded in
    /// the SNR 2 session being recorded.
    /// </summary>
    bool Act(Ev type, Action<BinaryWriter> payload = null)
    {
        if (_snrApplying || _recGuard > 0) return false;
        if (_net != null)
        {
            if (!_net.IsHost) return true;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((byte)type);
            payload?.Invoke(w);
            w.Flush();
            _netOut.Add(ms.ToArray());
            return true;
        }
        if (Rec(type)) payload?.Invoke(_snr2W);
        return false;
    }

    /// <summary>
    /// Starts the program of the disk in drive A (TEmulator::DetectAutoStart + auto-type): RUN"name of its program,
    /// or CAT, after a reset. In a network game, on the two machines (the host types it).
    /// </summary>
    public void RunDisk()
    {
        if (_net != null && !_snrApplying && _recGuard == 0) { Act(Ev.RunDisk); return; }
        RunDiskCore();
    }

    void RunDiskCore()
    {
        string cmd = DetectAutoStart(DiskDrive.A);
        Reset();
        // wait for the BASIC prompt (TEmulator: AUTOTYPERESETTIME_MS = 2 s); the keys typed by the host go to the
        // two machines
        if (_net == null || _net.IsHost) AutoType(AutoTypeStartBasic + (cmd != null ? cmd + "\n" : "cat\n"), 100);
    }

    // ------------------------------------------------------------------ keys sent
    /// <summary>
    /// Réseau > Remapper les touches envoyées: during a network game, a key pressed on this side (code of the matrix,
    /// line * 16 + bit: a key, a direction of the joystick) is sent as another one (the up of the joystick as the A of
    /// the second player...). Empty: the keys are sent as they are.
    /// </summary>
    public void SetNetRemap(IReadOnlyList<(byte From, byte To)> pairs)
    {
        var from = new List<byte>();
        var to = new List<byte>();
        foreach (var (f, t) in pairs ?? Array.Empty<(byte, byte)>())
        {
            if (f >> 4 > 9 || t >> 4 > 9 || (f & 15) > 7 || (t & 15) > 7) continue;
            from.Add(f); to.Add(t);
        }
        _remapFrom = from.ToArray();
        _remapTo = to.ToArray();
    }

    /// <summary>The 10 lines of the matrix sent: the keys pressed here, the remapped ones replaced by their keys.</summary>
    byte[] RemapKeys(byte[] local)
    {
        var keys = new byte[10];
        Array.Copy(local, keys, 10);
        byte[] from = _remapFrom, to = _remapTo;
        if (from.Length == 0) return keys;
        // the remapped keys no longer go as they are (even one remapped to another one: an exchange works)
        foreach (byte f in from) keys[f >> 4] |= (byte)(1 << (f & 7));
        for (int i = 0; i < from.Length; i++)
            if ((local[from[i] >> 4] & (1 << (from[i] & 7))) == 0) keys[to[i] >> 4] &= (byte)~(1 << (to[i] & 7));
        return keys;
    }

    /// <summary>The keys pressed on this side now (10 lines of the matrix, a bit at 0 = pressed): keyboard, joysticks...</summary>
    public byte[] LocalKeys()
    {
        var keys = new byte[10];
        if (_netLocal != null) Array.Copy(_netLocal, keys, 10);
        else for (int i = 0; i < 10; i++) keys[i] = NativeCPC->keyboard_matrix[i];
        return keys;
    }

    /// <summary>Imprint of the state of the machine: all its RAM and the registers of the Z80 (FNV-1a 64 bits).</summary>
    public ulong StateHash()
    {
        tNativeCPC* n = NativeCPC;
        ulong h = 14695981039346656037UL;
        void Add(byte* p, long len)
        {
            for (long i = 0; i < len; i++) { h ^= p[i]; h *= 1099511628211UL; }
        }
        Add(n->pbRAM, (long)n->ram_size * 1024);
        Add((byte*)&n->Z80->Regs, sizeof(tZ80Regs));
        return h;
    }

    // ------------------------------------------------------------------ state sent to the other player
    /// <summary>
    /// All the state of the machine now (machine, ROMs, RAM, chips, disks, tape), in the format of the SNR 2 sessions
    /// (without events): sent by the host to the other player, and put back in a new machine on both sides.
    /// </summary>
    public byte[] SaveNetState()
    {
        StopSnrPlayback();
        StopSnr2Playback();
        var start = SaveSnr2Start();
        var output = new System.IO.MemoryStream();
        output.Write(Snr2Magic);
        output.WriteByte(Snr2Version);
        using (var gz = new System.IO.Compression.GZipStream(output, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            gz.Write(start);
            WriteChunk(gz, "EVNT", new byte[] { 0, (byte)Ev.End });
        }
        return output.ToArray();
    }

    /// <summary>Puts a state of <see cref="SaveNetState"/> in this machine (created with its settings, two frames run).</summary>
    public void LoadNetState(Snr2File f) => LoadSnr2State(f);
}
