using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 19)]
public unsafe partial struct tTapeBlockType19
{
    [FieldOffset(0)] public uint BlockLength;
    [FieldOffset(4)] public ushort PauseLength;
    [FieldOffset(6)] public uint PilotSyncNumberSymbols;
    [FieldOffset(10)] public byte PilotSyncMaxPulsesPerSymbol;
    [FieldOffset(11)] public byte PilotSyncNumberSymbolsInTable;
    [FieldOffset(12)] public uint DataNumberSymbols;
    [FieldOffset(16)] public byte DataMaxPulsesPerSymbol;
    [FieldOffset(17)] public byte DataNumberSymbolsInTable;
    [FieldOffset(18)] public byte FirstData;
}
