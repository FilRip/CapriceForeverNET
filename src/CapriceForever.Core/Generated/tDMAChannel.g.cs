using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 18)]
public unsafe partial struct tDMAChannel
{
    [FieldOffset(0)] public ushort pause_ticks;
    [FieldOffset(2)] public ushort loops;
    [FieldOffset(4)] public ushort source_address;
    [FieldOffset(6)] public ushort current_address;
    [FieldOffset(8)] public ushort loop_address;
    [FieldOffset(10)] public ushort instruction;
    [FieldOffset(12)] public byte prescaler;
    [FieldOffset(13)] public byte enabled;
    [FieldOffset(14)] public byte irq;
    [FieldOffset(15)] public byte irq_req;
    [FieldOffset(16)] public byte tick_cycles;
}
