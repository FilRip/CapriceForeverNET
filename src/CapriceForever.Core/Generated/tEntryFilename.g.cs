using System.Runtime.InteropServices;

namespace CapriceForever.Core;

[StructLayout(LayoutKind.Explicit, Size = 13)]
public unsafe partial struct tEntryFilename
{
    [FieldOffset(0)] public byte FilenameLength;
    [FieldOffset(1)] public byte ExtensionLength;
    [FieldOffset(2)] public fixed byte Filename[8];
    [FieldOffset(10)] public fixed byte Extension[3];
}
