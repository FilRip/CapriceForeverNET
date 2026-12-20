using System.Collections.Generic;

namespace CapriceForever.Core.Disk;

// =====================================================================================================
// IPF
// =====================================================================================================
public sealed partial class IpfTrack : FluxTrack
{
    internal uint TrackNumber, SideNumber, StartByte, DataBits, GapBits, BlockCount, DataKey;
    internal uint EncoderType = 1;   // IPF_ENCODERTYPE_CAPS
    internal byte[] ExtraData;
    internal readonly List<IpfDescriptor> Descriptors = [];
    readonly List<(int Start, uint Size)> _fuzzy = [];

    public override uint Cylinder => TrackNumber;
    public override uint Side => SideNumber;
    protected override int StartBytePos => (int)StartByte;
    protected override bool HasFuzzyAreas => _fuzzy.Count > 0;
    protected override bool IsInFuzzyArea(FluxSector s) =>
        s.Data >= 0 && _fuzzy.Exists(f => f.Start >= s.Data && f.Start < s.Data + s.DeclaredSize);

    static uint StreamSize(byte[] b, int p, int width) => width switch
    {
        2 => (uint)(b[p] << 8 | b[p + 1]),
        3 => (uint)(b[p] << 16 | b[p + 1] << 8 | b[p + 2]),
        4 => (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]),
        _ => b[p],
    };

    /// <summary>TIPFTrack::BuildTrack.</summary>
    internal void BuildTrack()
    {
        _track = null;
        uint size = (DataBits + GapBits) / 2;       // MFM pulses per bit
        _trackSize = (int)(((size + 7) & ~7u) / 8);
        if (_trackSize == 0 || Descriptors.Count == 0)
        {
            _trackSize = 0;
            return;
        }
        _track = new byte[_trackSize];
        int ptr = (int)(StartByte % (uint)_trackSize);
        for (int i = 0; i < BlockCount && i < Descriptors.Count; i++)
        {
            IpfDescriptor d = Descriptors[i];
            if (d.DataBits != 0)
                ptr = AddDataDescriptor(d, ptr);
            if (EncoderType == 2 && d.GapBits != 0 && d.Flags != 0)
                ptr = AddSPSGapDescriptor(d, ptr);
        }
    }

    int Wrap(int p) => p >= _trackSize ? 0 : p;

    int AddDataDescriptor(IpfDescriptor d, int ptr)
    {
        int stream = (int)d.DataOffset;
        while (stream < ExtraData.Length && ExtraData[stream] != 0)
        {
            int width = ExtraData[stream] >> 5;
            int type = ExtraData[stream] & 0x1f;
            stream++;
            uint dataSize = StreamSize(ExtraData, stream, width);
            int data = stream + width;
            switch (type)
            {
                case 1: // SYNC
                    {
                        if (d.DataInBit)
                            dataSize = ((dataSize + 7) & ~7u) / 8;
                        uint syncSize = dataSize & ~1u;
                        for (uint k = 0; k < syncSize; k += 2)
                        {
                            _track[ptr] = GetByteFromPulses(ExtraData, data + (int)k);
                            ptr = Wrap(ptr + 1);
                        }
                        break;
                    }
                case 2: // DATA
                case 3: // GAP
                    if (d.DataInBit)
                        dataSize /= 8;
                    for (uint k = 0; k < dataSize; k++)
                    {
                        _track[ptr] = ExtraData[data + (int)k];
                        ptr = Wrap(ptr + 1);
                    }
                    break;
                case 5: // FUZZY
                    if (d.DataInBit)
                        dataSize /= 8;
                    _fuzzy.Add((ptr, dataSize));
                    for (uint k = 0; k < dataSize; k++)
                    {
                        _track[ptr] = 0xFC;
                        ptr = Wrap(ptr + 1);
                    }
                    dataSize = 0;   // no data in the stream for a fuzzy area
                    break;
            }
            stream += width + (int)dataSize;
        }
        return ptr;
    }

    int AddSPSGapDescriptor(IpfDescriptor d, int ptr)
    {
        uint gapLength = d.GapBits / 2 / 8;
        int gapEnd = (int)((ptr + gapLength) % (uint)_trackSize);
        int p = ptr;
        for (uint k = 0; k < gapLength; k++)
        {
            _track[p] = (byte)d.GapDefault;
            p = Wrap(p + 1);
        }

        int stream = (int)d.GapOffset;
        while (stream < ExtraData.Length && ExtraData[stream] != 0)
        {
            int width = ExtraData[stream] >> 5;
            int type = ExtraData[stream] & 0x1f;
            uint gapSize = StreamSize(ExtraData, stream + 1, width);
            if (type == 1)
            {
                gapLength = gapSize / 8;
                stream += 1 + width;
            }
            else
            {
                uint sampleSize = gapSize / 8;
                int sample = stream + 1 + width;
                while (gapLength > 0 && sampleSize > 0)
                {
                    for (uint k = 0; k < sampleSize && gapLength > 0; k++, gapLength--)
                    {
                        _track[ptr] = ExtraData[sample + (int)k];
                        ptr = Wrap(ptr + 1);
                    }
                }
                stream += 1 + width + (int)sampleSize;
            }
        }
        return gapEnd;
    }
}
