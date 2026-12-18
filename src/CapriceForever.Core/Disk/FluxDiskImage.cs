// CapriceForever.Core - IPF (SPS/CAPS) and RAW (KryoFlux "CT Raw") disk images, converted to Extended DSK.
// Port of Windows/IPF/TIPFContainer, TIPFTrack, TRAWContainer and TRAWTrack of Caprice Forever (version 2019,
// own decoder, without CAPSImg.dll). Copyright (C) Frédéric Coste - .NET port, GPL v3.
// The track bytes are kept in a managed array: the pointers of the original become indexes (-1 = NULL).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Disk;

/// <summary>Sector found on a decoded track (tSector of the original, only the fields used by the converters).</summary>
public sealed class FluxSector
{
    public readonly byte[] CHRN = new byte[Native.SECTOR_CHRN_NBELEMENT];
    public readonly byte[] Flags = new byte[2];       // ST1, ST2
    public int Data = -1;                              // index in the track data
    public int Gap2 = -1;
    public int Gap3 = -1;                              // custom GAP3 kept in the image (-1 = standard GAP3)
    public uint Size;
    public uint DeclaredSize;
    public uint WeakCount;
    public uint Gap3Length;
}

/// <summary>Decoded MFM track (bytes after MFM decoding), common part of TIPFTrack and TRAWTrack.</summary>
public abstract class FluxTrack
{
    protected byte[] _track;
    protected int _trackSize;
    public readonly List<FluxSector> Sectors = new();

    public abstract uint Cylinder { get; }
    public abstract uint Side { get; }
    /// <summary>Offset of the track start (IPF startBytePos, 0 for RAW) used by the "incomplete sector" test.</summary>
    protected virtual int StartBytePos => 0;
    protected virtual bool HasFuzzyAreas => false;
    protected virtual bool IsInFuzzyArea(FluxSector sector) => false;

    public int TrackSize => _trackSize;

    static bool IsPowerOf128(uint value)
    {
        for (int i = 0; i <= 8; i++) if (value == (128u << i)) return true;
        return false;
    }

    public int DSKHeaderSize
    {
        get
        {
            int size = Native.DSK_TRACKHEADER_SIZE;
            if (Sectors.Count > Native.DSK_SECTORMAX)
            {
                int extended = Sectors.Count - Native.DSK_SECTORMAX;
                extended = (extended / Native.DSK_NBSECTORPERHEADER + 1) * Native.DSK_NBSECTORPERHEADER;
                size += extended * Native.DSK_SECTORID_SIZE;
            }
            return size;
        }
    }

    public int DSKSize
    {
        get
        {
            long size = 0;
            foreach (var s in Sectors)
            {
                size += s.WeakCount == 1 ? s.Size : s.DeclaredSize * s.WeakCount;
                size += s.Gap3Length;
            }
            return (int)((size + 255) & ~255L);    // ROUND_UPPER_256
        }
    }

    public byte GAP3Length
    {
        get
        {
            byte trackGap3 = 0;
            for (int i = 0; i < Sectors.Count - 1; i++)
            {
                var s = Sectors[i];
                uint g = s.Gap3 < 0 ? s.Gap3Length : 0;   // only standard gaps
                if (g > 255) g = 255;
                if (trackGap3 == 0) trackGap3 = (byte)g;
                else if (g != 0 && (byte)g < trackGap3) trackGap3 = (byte)g;
            }
            return trackGap3;
        }
    }

    int Next(int i) => i + 1 == _trackSize ? 0 : i + 1;

    /// <summary>Copies bytes of the track (wrapping at its end).</summary>
    public void CopyData(byte[] dest, int destIndex, int source, uint length)
    {
        while (length-- > 0)
        {
            dest[destIndex++] = _track[source];
            source = Next(source);
        }
    }

    /// <summary>Weak sector: two copies with different contents (USE_HALF_WEAK of the original).</summary>
    public static void CopyFuzzyData(byte[] dest, int destIndex, FluxSector sector)
    {
        uint half = sector.DeclaredSize / 2;
        foreach (byte v in new byte[] { 0xE5, 0x0F, 0xE5, 0xF0 })
            for (uint i = 0; i < half; i++) dest[destIndex++] = v;
    }

    static ushort Crc(byte[] bytes) { ushort c = 0xFFFF; foreach (byte b in bytes) c = Native.CRC_CCITT_Add_Byte(c, b); return c; }

    bool DetectSYNC(int data, out uint length)
    {
        length = 0;
        int syncSize = Native.FDC_BYTES_SYNC - 1;    // remove tolerance
        for (int i = 0; i < syncSize; i++)
        {
            if (_track[data] != Native.FDC_BYTE_SYNC) return false;
            data = Next(data);
        }
        length = (uint)syncSize;
        for (int guard = 0; guard < _trackSize && _track[data] == Native.FDC_BYTE_SYNC; guard++)
        {
            length++;
            data = Next(data);
        }
        return true;
    }

    bool DetectCustomGAP3(int data, ref uint gap3Length)
    {
        if (data < 0) return false;
        uint length = gap3Length;
        length -= Native.FDC_BYTES_CRC;            // pass DATA CRC
        for (int i = 0; i < Native.FDC_BYTES_CRC; i++) data = Next(data);
        bool custom = false;
        while (length-- > 0)
        {
            if (_track[data] != Native.FDC_BYTE_GAP3)
            {
                if (DetectSYNC(data, out _)) gap3Length -= length + Native.FDC_BYTES_CRC - 1;   // remove SYNC from GAP3
                else custom = true;
                if (!custom) gap3Length -= Native.FDC_BYTES_CRC;
                break;
            }
            data++;
            if (data >= _trackSize) break;
        }
        return custom;
    }

    void DetectSectors()
    {
        Sectors.Clear();
        FluxSector newSector = null;
        int markerCount = 0, chrnCount = 0, markerStart = -1;
        bool idamDetected = false, signalGap2 = false, signalData = false;
        ushort crc = 0;

        for (int d = 0; d < _trackSize; d++)
        {
            byte b = _track[d];
            if (markerCount == 3)
            {
                markerCount = 0;
                if (b == Native.FDC_BYTE_DATAAM_4 || b == Native.FDC_BYTE_DATAAM_4_DELETED)
                {
                    if (newSector != null)
                    {
                        signalData = true;
                        newSector.Flags[0] &= unchecked((byte)~Native.ST1_MA);
                        newSector.Flags[1] &= unchecked((byte)~Native.ST2_MD);
                        if (b == Native.FDC_BYTE_DATAAM_4_DELETED) newSector.Flags[1] |= Native.ST2_CM;
                        continue;
                    }
                }
                else if (b == Native.FDC_BYTE_IDAM_4)
                {
                    idamDetected = true;
                    chrnCount = 0;
                    newSector = new FluxSector();
                    Sectors.Add(newSector);
                    crc = 0xFFFF;
                    for (int i = 0, p = markerStart < 0 ? d - 3 : markerStart; i < Native.FDC_BYTES_IDAM; i++, p = Next(p))
                        crc = Native.CRC_CCITT_Add_Byte(crc, _track[p]);
                    markerStart = -1;
                    continue;
                }
                else markerStart = -1;
            }
            markerCount = b == Native.FDC_BYTE_IDAM_1_3 ? markerCount + 1 : 0;
            if (markerCount == 1) markerStart = d;

            if (idamDetected)
            {
                newSector.CHRN[chrnCount++] = b;
                crc = Native.CRC_CCITT_Add_Byte(crc, b);
                if (chrnCount == Native.FDC_BYTES_CHRN + Native.FDC_BYTES_CRC)
                {
                    idamDetected = false;
                    signalGap2 = true;
                    newSector.Flags[0] |= Native.ST1_MA;      // no data until DATAAM detection
                    newSector.Flags[1] |= Native.ST2_MD;
                    newSector.DeclaredSize = 128u << (newSector.CHRN[Native.SECTOR_CHRN_N] & 7);
                    newSector.WeakCount = 1;
                    if (crc != 0) newSector.Flags[0] |= Native.ST1_DE;
                }
                continue;
            }
            if (signalGap2) { newSector.Gap2 = d; signalGap2 = false; }
            if (signalData)
            {
                if (newSector.Data < 0) newSector.Data = d;
                signalData = false;
            }
        }

        if (HasFuzzyAreas)
            foreach (var s in Sectors)
                if (IsInFuzzyArea(s)) s.WeakCount = 2;
    }

    /// <summary>TIPFTrack/TRAWTrack::BuildSectors: sizes, CRC, GAP3 of every sector.</summary>
    public int BuildSectors()
    {
        if (_trackSize == 0 || _track == null) return 0;
        DetectSectors();

        for (int si = 0; si < Sectors.Count; si++)
        {
            var s = Sectors[si];
            if (s.Data < 0)
            {
                // no data field (missing DATAAM): sector without data
                s.Size = 0;
                continue;
            }
            if (s.DeclaredSize > Native.FDC_MAX_BYTES_PER_TRACK)
            {
                s.Flags[0] |= Native.ST1_DE; s.Flags[1] |= Native.ST2_DD;
                s.Size = (uint)_trackSize;
                continue;
            }
            uint available = (uint)(_trackSize - s.Data + StartBytePos);
            if (s.DeclaredSize > available)
            {
                s.Flags[0] |= Native.ST1_DE; s.Flags[1] |= Native.ST2_DD;
                s.Size = available;
                continue;
            }

            // DATA
            ushort crc = Crc((s.Flags[1] & Native.ST2_CM) != 0
                ? new byte[] { 0xA1, 0xA1, 0xA1, 0xF8 } : new byte[] { 0xA1, 0xA1, 0xA1, 0xFB });
            uint dataLength = s.DeclaredSize;
            int data = s.Data;
            uint realSize = 0;
            while (dataLength-- > 0)
            {
                crc = Native.CRC_CCITT_Add_Byte(crc, _track[data]);
                data = Next(data);
                realSize++;
                if (crc == 0 && IsPowerOf128(realSize - Native.FDC_BYTES_CRC))
                {
                    realSize -= Native.FDC_BYTES_CRC;
                    break;
                }
            }
            s.Size = realSize;
            s.Gap3 = data;
            if (s.Size == s.DeclaredSize)
            {
                for (int i = 0; i < Native.FDC_BYTES_CRC; i++)
                {
                    crc = Native.CRC_CCITT_Add_Byte(crc, _track[data]);
                    data = Next(data);
                }
            }
            if (crc != 0) { s.Flags[0] |= Native.ST1_DE; s.Flags[1] |= Native.ST2_DD; }

            // GAP3: up to the next IDAM
            int remaining = _trackSize - data - 1;
            s.Gap3Length = Native.FDC_BYTES_CRC;
            s.Size += Native.FDC_BYTES_CRC;
            int markerCount = 0;
            while (remaining-- > 0)
            {
                if (markerCount == 3)
                {
                    markerCount = 0;
                    if (_track[data] == Native.FDC_BYTE_IDAM_4)
                    {
                        s.Size -= Native.FDC_BYTES_IDAM - 1;
                        s.Gap3Length -= Native.FDC_BYTES_IDAM - 1;
                        break;
                    }
                }
                markerCount = _track[data] == Native.FDC_BYTE_IDAM_1_3 ? markerCount + 1 : 0;
                s.Size++;
                s.Gap3Length++;
                data++;
                if (data == _trackSize)
                {
                    if (si == Sectors.Count - 1) break;   // last sector: stop at the track end
                    data = 0;
                }
            }

            uint previousGap = s.Gap3Length;
            uint gap = s.Gap3Length;
            if (!DetectCustomGAP3(s.Gap3, ref gap))
            {
                s.Gap3Length = gap;
                s.Gap3 = -1;
                s.Size -= previousGap;
            }
            else s.Gap3Length = gap;
        }
        return Sectors.Count;
    }

    // ------------------------------------------------------------------ MFM helpers
    protected static byte GetByteFromPulses(byte[] buf, int i) =>
        BitsFromPulses((ushort)((buf[i] << 8) | (i + 1 < buf.Length ? buf[i + 1] : 0)));
    protected static byte GetHalfByteFromPulses(byte[] buf, int i) => BitsFromPulses((ushort)(buf[i] << 8));

    static byte BitsFromPulses(ushort pulses)
    {
        byte value = 0;
        for (int k = 0; k < 8; k++)
        {
            value = (byte)(value << 1);
            if ((pulses >> 14) == 1) value |= 1;
            pulses = (ushort)(pulses << 2);
        }
        return value;
    }
}

// =====================================================================================================
// IPF
// =====================================================================================================
public sealed class IpfTrack : FluxTrack
{
    internal uint TrackNumber, SideNumber, StartByte, DataBits, GapBits, BlockCount, DataKey;
    internal uint EncoderType = 1;   // IPF_ENCODERTYPE_CAPS
    internal byte[] ExtraData;
    internal readonly List<IpfDescriptor> Descriptors = new();
    readonly List<(int Start, uint Size)> _fuzzy = new();

    public override uint Cylinder => TrackNumber;
    public override uint Side => SideNumber;
    protected override int StartBytePos => (int)StartByte;
    protected override bool HasFuzzyAreas => _fuzzy.Count > 0;
    protected override bool IsInFuzzyArea(FluxSector s) =>
        s.Data >= 0 && _fuzzy.Exists(f => f.Start >= s.Data && f.Start < s.Data + s.DeclaredSize);

    internal sealed class IpfDescriptor
    {
        public uint DataBits, GapBits, DataBytes, GapBytes, EncoderType, Flags, GapDefault, DataOffset;
        public uint GapOffset => DataBytes;            // SPS: union with CAPS dataBytes
        public bool DataInBit => (Flags & 4) != 0;
    }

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
        if (_trackSize == 0 || Descriptors.Count == 0) { _trackSize = 0; return; }
        _track = new byte[_trackSize];
        int ptr = (int)(StartByte % (uint)_trackSize);
        for (int i = 0; i < BlockCount && i < Descriptors.Count; i++)
        {
            var d = Descriptors[i];
            if (d.DataBits != 0) ptr = AddDataDescriptor(d, ptr);
            if (EncoderType == 2 && d.GapBits != 0 && d.Flags != 0) ptr = AddSPSGapDescriptor(d, ptr);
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
                    if (d.DataInBit) dataSize = ((dataSize + 7) & ~7u) / 8;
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
                    if (d.DataInBit) dataSize /= 8;
                    for (uint k = 0; k < dataSize; k++)
                    {
                        _track[ptr] = ExtraData[data + (int)k];
                        ptr = Wrap(ptr + 1);
                    }
                    break;
                case 5: // FUZZY
                    if (d.DataInBit) dataSize /= 8;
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
        for (uint k = 0; k < gapLength; k++) { _track[p] = (byte)d.GapDefault; p = Wrap(p + 1); }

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

// =====================================================================================================
// RAW (KryoFlux "CT Raw" from the SPS)
// =====================================================================================================
public sealed class RawTrack : FluxTrack
{
    internal uint Id;
    internal uint TrackNumber = uint.MaxValue, HeadNumber = uint.MaxValue;
    byte[] _mfm;
    int[] _revStart, _revSize;

    public override uint Cylinder => TrackNumber;
    public override uint Side => HeadNumber;

    static uint BE32(byte[] b, int p) => (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]);

    /// <summary>TRAWTrack::DecodeFromStream (DATA record + PACK track).</summary>
    internal void DecodeFromStream(byte[] f, int p, int streamSize)
    {
        if (Encoding.ASCII.GetString(f, p, 4) != "DATA") throw new InvalidDataException(Lang.T("FluxDiskImage.RAWDATABlockExpected"));
        uint recordSize = BE32(f, p + 4);
        if (recordSize != 28) throw new InvalidDataException(Lang.T("FluxDiskImage.RAWInvalidDATABlock"));
        if (FluxDiskImage.RecordCrc(f, p, (int)recordSize) != BE32(f, p + 8)) throw new InvalidDataException(Lang.T("FluxDiskImage.RAWWrongCRCDATABlock"));
        p += 12;
        uint dataSize = BE32(f, p);
        Id = BE32(f, p + 12);
        uint densitySize = BE32(f, p + 16);
        if (dataSize + recordSize > streamSize) throw new InvalidDataException(Lang.T("FluxDiskImage.RAWDATABlockTruncated"));
        p += 24 + (int)densitySize;
        if (Encoding.ASCII.GetString(f, p, 4) != "PACK") throw new InvalidDataException(Lang.T("FluxDiskImage.RAWPACKBlockExpected"));
        p += 12;
        int nbRev = f[p + 12];                      // compressed_size, compressed_crc, crc, nb_revolutions
        int sizes = p + 13;
        _revStart = new int[nbRev];
        _revSize = new int[nbRev];
        int total = 0;
        for (int i = 0; i < nbRev; i++)
        {
            _revSize[i] = f[sizes + 2 * i] << 8 | f[sizes + 2 * i + 1];
            _revStart[i] = total;
            total += _revSize[i];
        }
        _mfm = new byte[total];
        p = sizes + 2 * nbRev;
        if (nbRev == 0) return;
        Array.Copy(f, p, _mfm, 0, _revSize[0]);     // first revolution as is
        p += _revSize[0];
        for (int i = 1; i < nbRev; i++) p = Decompress(f, p, _revStart[i], _revSize[i]);
    }

    int Decompress(byte[] src, int s, int dest, int size)
    {
        int max = dest + size;
        while (dest < max)
        {
            uint n = src[s++];
            if ((n & 0x80) != 0)
            {
                int shift = (int)(n >> 4) & 7;
                n = (n & 0xf) << 8 | src[s++];
                int ofs = src[s] << 8 | src[s + 1];
                s += 2;
                int buf = ofs;                           // in the first revolution
                if (shift != 0)
                {
                    uint v = _mfm[buf++];
                    while (n-- > 0 && dest < max)
                    {
                        v = v << 8 | _mfm[buf++];
                        _mfm[dest++] = (byte)(v >> shift);
                    }
                }
                else
                {
                    while (n-- > 0 && dest < max) _mfm[dest++] = _mfm[buf++];
                }
            }
            else
            {
                n = n << 8 | src[s++];
                while (n-- > 0 && dest < max) _mfm[dest++] = src[s++];
            }
        }
        return s;
    }

    void DecodeRevolution(int index)
    {
        int size = _revSize[index];
        _trackSize = size / 2 + (size & 1);
        _track = new byte[_trackSize];
        var rev = new byte[size];
        Array.Copy(_mfm, _revStart[index], rev, 0, size);
        int d = 0, src = 0;
        while (size-- > 0)
        {
            if (size > 0) { _track[d++] = GetByteFromPulses(rev, src); src += 2; size--; }
            else { _track[d++] = GetHalfByteFromPulses(rev, src); src++; }
        }
    }

    /// <summary>TRAWTrack::DetectTrack: finds the revolution and the bit/pulse alignment that shows an IDAM.</summary>
    internal unsafe bool DetectTrack()
    {
        if (_revSize == null) return false;
        for (int r = 0; r < _revSize.Length; r++)
        {
            DecodeRevolution(r);
            if (_trackSize == 0) continue;
            var shifted = new byte[_trackSize];
            fixed (byte* dst = shifted)
            fixed (byte* src = _track)
            {
                for (byte bit = 0; bit < 8; bit++)
                {
                    for (byte pulse = 0; pulse < 2; pulse++)
                    {
                        Native.MFMShiftWithCopy(dst, src, (uint)_trackSize, bit, pulse);
                        if (Native.DetectIDAM(dst, (uint)_trackSize, 0) != null)
                        {
                            _track = shifted;
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }
}

// =====================================================================================================
// Containers
// =====================================================================================================
public static class FluxDiskImage
{
    static uint BE32(byte[] b, int p) => (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]);
    static string Id(byte[] b, int p) => p + 4 <= b.Length ? Encoding.ASCII.GetString(b, p, 4) : "";

    /// <summary>CRC32 of a record, its CRC field counted as 0.</summary>
    internal static unsafe uint RecordCrc(byte[] f, int p, int size)
    {
        var copy = new byte[size];
        Array.Copy(f, p, copy, 0, size);
        copy[8] = copy[9] = copy[10] = copy[11] = 0;
        fixed (byte* c = copy) return Native.CRC32(c, (uint)size);
    }

    static unsafe uint Crc32(byte[] f, int p, int size)
    {
        if (size == 0) { fixed (byte* c = new byte[1]) return Native.CRC32(c, 0); }
        fixed (byte* c = &f[p]) return Native.CRC32(c, (uint)size);
    }

    public static bool IsIpf(byte[] f) => f.Length >= 12 && Id(f, 0) == "CAPS" && Id(f, 12) == "INFO";
    public static bool IsRaw(byte[] f) => f.Length >= 12 && Id(f, 0) == "CAPS" && !IsIpf(f);

    /// <summary>True if the IPF says it is an Amstrad CPC disk.</summary>
    public static bool IpfIsAmstrad(byte[] f)
    {
        if (!IsIpf(f) || f.Length < 12 + 96) return false;
        for (int i = 0; i < 4; i++) if (BE32(f, 12 + 12 + 48 + i * 4) == 4) return true;
        return false;
    }

    /// <summary>TIPFContainer::Load + BuildDSKStructure (own decoder, without CAPSImg.dll).</summary>
    public static byte[] IpfToDsk(byte[] f, bool checkPlatform = true)
    {
        if (Id(f, 0) != "CAPS" || BE32(f, 4) != 12) throw new InvalidDataException(Lang.T("FluxDiskImage.ThisNotIPFImage"));
        if (RecordCrc(f, 0, 12) != BE32(f, 8)) throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidCAPSHeader"));
        int p = 12;
        if (Id(f, p) != "INFO" || BE32(f, p + 4) != 96 || RecordCrc(f, p, 96) != BE32(f, p + 8))
            throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidINFOBlock"));
        int info = p + 12;
        uint encoderType = BE32(f, info + 4);
        uint minTrack = BE32(f, info + 24), maxTrack = BE32(f, info + 28);
        uint minSide = BE32(f, info + 32), maxSide = BE32(f, info + 36);
        if (checkPlatform && !IpfIsAmstrad(f)) throw new InvalidDataException(Lang.T("FluxDiskImage.ThisIPFImageNotAmstradCPCDisk"));
        p += 96;

        var tracks = new List<IpfTrack>();
        while (p + 12 <= f.Length)
        {
            string id = Id(f, p);
            uint recordSize = BE32(f, p + 4);
            if (id == "IMGE")
            {
                if (recordSize != 80 || RecordCrc(f, p, 80) != BE32(f, p + 8)) throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidIMGEBlock"));
                int b = p + 12;
                tracks.Add(new IpfTrack
                {
                    TrackNumber = BE32(f, b), SideNumber = BE32(f, b + 4),
                    StartByte = BE32(f, b + 20), DataBits = BE32(f, b + 28), GapBits = BE32(f, b + 32),
                    BlockCount = BE32(f, b + 40), DataKey = BE32(f, b + 52), EncoderType = encoderType,
                });
                p += 80;
            }
            else if (id == "DATA")
            {
                if (recordSize != 28 || RecordCrc(f, p, 28) != BE32(f, p + 8)) throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidDATABlock"));
                int b = p + 12;
                uint length = BE32(f, b), dataKey = BE32(f, b + 12);
                if (p + 28 + length > f.Length) throw new InvalidDataException(Lang.T("FluxDiskImage.IPFDATABlockTruncated"));
                if (BE32(f, b + 8) != Crc32(f, p + 28, (int)length)) throw new InvalidDataException(Lang.T("FluxDiskImage.IPFWrongDataCRC"));
                var track = tracks.Find(t => t.DataKey == dataKey) ?? throw new InvalidDataException(Lang.T("FluxDiskImage.IPFTrackNotFoundDATABlock"));
                int dsc = p + 28;
                for (uint i = 0; i < track.BlockCount; i++, dsc += 32)
                {
                    track.Descriptors.Add(new IpfTrack.IpfDescriptor
                    {
                        DataBits = BE32(f, dsc), GapBits = BE32(f, dsc + 4), DataBytes = BE32(f, dsc + 8), GapBytes = BE32(f, dsc + 12),
                        EncoderType = BE32(f, dsc + 16), Flags = BE32(f, dsc + 20), GapDefault = BE32(f, dsc + 24), DataOffset = BE32(f, dsc + 28),
                    });
                }
                track.ExtraData = new byte[length];
                Array.Copy(f, p + 28, track.ExtraData, 0, length);
                p += 28 + (int)length;
            }
            else
            {
                if (recordSize == 0) break;
                p += (int)recordSize;
            }
        }
        foreach (var t in tracks)
        {
            if (t.ExtraData == null) continue;
            t.BuildTrack();
            t.BuildSectors();
        }
        int nbTracks = (int)(maxTrack - minTrack + 1);
        int nbSides = (int)(maxSide - minSide + 1);
        return BuildDsk(tracks.ConvertAll(t => (FluxTrack)t), nbTracks, nbSides, weakData: true);
    }

    /// <summary>TRAWContainer::Load + BuildDSKStructure.</summary>
    public static byte[] RawToDsk(byte[] f)
    {
        if (Id(f, 0) != "CAPS" || BE32(f, 4) != 12 || RecordCrc(f, 0, 12) != BE32(f, 8))
            throw new InvalidDataException(Lang.T("FluxDiskImage.ThisNotRAWImageCTRaw"));
        int p = 12;
        var tracks = new List<RawTrack>();
        RawTrack Get(uint id)
        {
            var t = tracks.Find(x => x.Id == id);
            if (t == null) { t = new RawTrack { Id = id }; tracks.Add(t); }
            return t;
        }
        while (p + 12 <= f.Length)
        {
            string id = Id(f, p);
            uint recordSize = BE32(f, p + 4);
            if (id == "DATA")
            {
                if (recordSize != 28) throw new InvalidDataException(Lang.T("FluxDiskImage.RAWInvalidDATABlock"));
                uint dataSize = BE32(f, p + 12);
                Get(BE32(f, p + 24)).DecodeFromStream(f, p, (int)Math.Min((long)dataSize + recordSize, f.Length - p));
                p += (int)(dataSize + recordSize);
            }
            else if (id == "TRCK")
            {
                if (recordSize != 28) throw new InvalidDataException(Lang.T("FluxDiskImage.RAWInvalidTRCKBlock"));
                var t = Get(BE32(f, p + 24));
                t.HeadNumber = BE32(f, p + 12);
                t.TrackNumber = BE32(f, p + 16);
                p += 28;
            }
            else
            {
                // unknown record: skip it (the original looped forever)
                if (recordSize == 0) break;
                p += (int)recordSize;
            }
        }
        foreach (var t in tracks)
            if (t.DetectTrack()) t.BuildSectors();
        tracks.RemoveAll(t => t.TrackNumber == uint.MaxValue);
        int nbTracks = 0, nbSides = 0;
        foreach (var t in tracks)
        {
            nbTracks = Math.Max(nbTracks, (int)t.TrackNumber + 1);
            nbSides = Math.Max(nbSides, (int)t.HeadNumber + 1);
        }
        return BuildDsk(tracks.ConvertAll(t => (FluxTrack)t), nbTracks, nbSides, weakData: false);
    }

    /// <summary>BuildDSKStructure of the original: Extended DSK with the decoded sectors.</summary>
    static byte[] BuildDsk(List<FluxTrack> tracks, int nbTracks, int nbSides, bool weakData)
    {
        FluxTrack Find(int c, int s) => tracks.Find(t => t.Cylinder == c && t.Side == s);
        int sides = 0;
        for (int s = 0; s < nbSides; s++)
            if (tracks.Exists(t => t.Side == s && t.TrackSize > 0)) sides++;
        if (sides == 0) throw new InvalidDataException(Lang.T("FluxDiskImage.NoReadableTrackImage"));
        nbTracks = Math.Min(nbTracks, 204 / sides);

        long total = Native.DSK_HEADER_SIZE;
        foreach (var t in tracks) if (t.DSKSize > 0) total += t.DSKHeaderSize + t.DSKSize;
        var dsk = new byte[total];
        Encoding.ASCII.GetBytes("EXTENDED CPC DSK File\r\nDisk-Info\r\n").CopyTo(dsk, 0);
        Encoding.ASCII.GetBytes("CaPriCe 4Ever").CopyTo(dsk, 0x22);
        dsk[0x30] = (byte)nbTracks;
        dsk[0x31] = (byte)sides;
        int n = 0;
        for (int c = 0; c < nbTracks; c++)
            for (int s = 0; s < sides; s++, n++)
            {
                var t = Find(c, s);
                if (t != null && t.DSKSize > 0) dsk[0x34 + n] = (byte)((t.DSKHeaderSize + t.DSKSize) >> 8);
            }

        int cur = Native.DSK_HEADER_SIZE;
        for (int c = 0; c < nbTracks; c++)
            for (int s = 0; s < sides; s++)
            {
                var t = Find(c, s);
                if (t == null || t.DSKSize == 0) continue;
                Encoding.ASCII.GetBytes("Track-Info\r\n").CopyTo(dsk, cur);
                dsk[cur + 0x10] = (byte)c;
                dsk[cur + 0x11] = (byte)s;
                dsk[cur + 0x14] = 2;
                dsk[cur + 0x15] = (byte)t.Sectors.Count;
                dsk[cur + 0x16] = t.GAP3Length;
                dsk[cur + 0x17] = 0xE5;
                int sectorData = cur + t.DSKHeaderSize;
                for (int i = 0; i < t.Sectors.Count; i++)
                {
                    var sec = t.Sectors[i];
                    int info = cur + 0x18 + i * 8;
                    Array.Copy(sec.CHRN, 0, dsk, info, 4);
                    dsk[info + 4] = sec.Flags[0];
                    dsk[info + 5] = sec.Flags[1];
                    uint size;
                    if (sec.WeakCount == 1)
                    {
                        size = sec.Size + (sec.Gap3 >= 0 ? sec.Gap3Length : 0);
                        if (sec.Data >= 0) t.CopyData(dsk, sectorData, sec.Data, sec.Size);
                        sectorData += (int)sec.Size;
                    }
                    else
                    {
                        size = sec.DeclaredSize * sec.WeakCount + (sec.Gap3 >= 0 ? sec.Gap3Length : 0);
                        if (weakData) FluxTrack.CopyFuzzyData(dsk, sectorData, sec);
                        sectorData += (int)(sec.DeclaredSize * sec.WeakCount);
                    }
                    dsk[info + 6] = (byte)size;
                    dsk[info + 7] = (byte)(size >> 8);
                    if (sec.Gap3 >= 0)
                    {
                        t.CopyData(dsk, sectorData, sec.Gap3, sec.Gap3Length);
                        sectorData += (int)sec.Gap3Length;
                    }
                }
                cur += t.DSKHeaderSize + t.DSKSize;
            }
        return dsk;
    }
}
