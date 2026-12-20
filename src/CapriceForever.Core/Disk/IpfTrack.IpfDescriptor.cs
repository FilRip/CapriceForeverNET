namespace CapriceForever.Core.Disk;

public partial class IpfTrack
{
    internal sealed class IpfDescriptor
    {
        public uint DataBits, GapBits, DataBytes, GapBytes, EncoderType, Flags, GapDefault, DataOffset;
        public uint GapOffset => DataBytes;            // SPS: union with CAPS dataBytes
        public bool DataInBit => (Flags & 4) != 0;
    }
}
