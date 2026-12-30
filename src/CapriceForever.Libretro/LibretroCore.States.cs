// The save states of RetroArch (its states, its rewind, its run-ahead): a block of fixed size made of
//   a header (32 bytes: "CFLR", version, session, sizes),
//   the exact state of the machine (CpcMachine.SaveState: the blocks of memory of the engine, good only for the
//     machine that made it: same session),
//   a snapshot SNA v3 of the same moment (for a state read in another session: after RetroArch was started again).
// The disks themselves are not in the state (only the heads of the drives).
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CapriceForever.Libretro;

public static unsafe partial class LibretroCore
{
    const int StateHeader = 32, StateVersion = 1, SnapshotMargin = 4096;
    static readonly byte[] StateMagic = "CFLR"u8.ToArray();

    static long _session;                                 // the machine running (random at each machine)
    static int _stateSize;                                // exact state of this machine
    static int _snapshotSize;                             // room for its snapshot
    static byte[] _stateBuffer = [];

    static void NewSession()
    {
        _session = Random.Shared.NextInt64(1, long.MaxValue);
        _stateSize = _machine.StateSize;
        _snapshotSize = _machine.SaveSnapshot(withCartridge: false).Length + SnapshotMargin;
        _stateBuffer = new byte[_stateSize];
    }

    static int TotalStateSize => _machine == null ? 0 : StateHeader + _stateSize + _snapshotSize;

    [UnmanagedCallersOnly(EntryPoint = "retro_serialize_size", CallConvs = [typeof(CallConvCdecl)])]
    public static nuint SerializeSize() => (nuint)TotalStateSize;

    [UnmanagedCallersOnly(EntryPoint = "retro_serialize", CallConvs = [typeof(CallConvCdecl)])]
    public static byte Serialize(void* data, nuint size)
    {
        try
        {
            if (_machine == null || size < (nuint)TotalStateSize)
                return 0;
            byte[] snapshot = _machine.SaveSnapshot(withCartridge: false);
            if (snapshot.Length > _snapshotSize)
                return 0;
            _machine.SaveState(_stateBuffer);
            Span<byte> d = new(data, TotalStateSize);
            d.Clear();
            StateMagic.CopyTo(d);
            BinaryPrimitives.WriteInt32LittleEndian(d[4..], StateVersion);
            BinaryPrimitives.WriteInt64LittleEndian(d[8..], _session);
            BinaryPrimitives.WriteInt32LittleEndian(d[16..], _stateSize);
            BinaryPrimitives.WriteInt32LittleEndian(d[20..], snapshot.Length);
            _stateBuffer.CopyTo(d[StateHeader..]);
            snapshot.CopyTo(d[(StateHeader + _stateSize)..]);
            return 1;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_unserialize", CallConvs = [typeof(CallConvCdecl)])]
    public static byte Unserialize(void* data, nuint size)
    {
        try
        {
            if (_machine == null || size < StateHeader)
                return 0;
            ReadOnlySpan<byte> d = new(data, (int)size);
            if (!d[..4].SequenceEqual(StateMagic) || BinaryPrimitives.ReadInt32LittleEndian(d[4..]) != StateVersion)
                return 0;
            long session = BinaryPrimitives.ReadInt64LittleEndian(d[8..]);
            int stateSize = BinaryPrimitives.ReadInt32LittleEndian(d[16..]);
            int snapshotSize = BinaryPrimitives.ReadInt32LittleEndian(d[20..]);
            if (stateSize < 0 || snapshotSize < 0 || (long)StateHeader + stateSize + snapshotSize > d.Length)
                return 0;
            if (session == _session && stateSize == _stateSize)
            {
                d.Slice(StateHeader, stateSize).CopyTo(_stateBuffer);
                _machine.LoadState(_stateBuffer);         // the same machine: exact
            }
            else if (snapshotSize > 0)
                _machine.LoadSnapshot(d.Slice(StateHeader + stateSize, snapshotSize).ToArray());
            else
                return 0;
            _audio.Clear();
            return 1;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
