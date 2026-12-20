using System.Collections.Generic;

namespace CapriceForever.Core.Disk;

/// <summary>Decoded MFM track (bytes after MFM decoding), common part of TIPFTrack and TRAWTrack.</summary>
public abstract class FluxTrack
{
    protected byte[] _track;
    protected int _trackSize;
    public readonly List<FluxSector> Sectors = [];

    public abstract uint Cylinder { get; }
    public abstract uint Side { get; }
    /// <summary>Offset of the track start (IPF startBytePos, 0 for RAW) used by the "incomplete sector" test.</summary>
    protected virtual int StartBytePos => 0;
    protected virtual bool HasFuzzyAreas => false;
    protected virtual bool IsInFuzzyArea(FluxSector sector) => false;

    public int TrackSize => _trackSize;

    static bool IsPowerOf128(uint value)
    {
        for (int i = 0; i <= 8; i++)
            if (value == (128u << i))
                return true;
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
            foreach (FluxSector s in Sectors)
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
                FluxSector s = Sectors[i];
                uint g = s.Gap3 < 0 ? s.Gap3Length : 0;   // only standard gaps
                if (g > 255)
                    g = 255;
                if (trackGap3 == 0)
                    trackGap3 = (byte)g;
                else if (g != 0 && (byte)g < trackGap3)
                    trackGap3 = (byte)g;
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
            for (uint i = 0; i < half; i++)
                dest[destIndex++] = v;
    }

    static ushort Crc(byte[] bytes)
    {
        ushort c = 0xFFFF;
        foreach (byte b in bytes)
            c = Native.CRC_CCITT_Add_Byte(c, b);
        return c;
    }

    bool DetectSYNC(int data, out uint length)
    {
        length = 0;
        int syncSize = Native.FDC_BYTES_SYNC - 1;    // remove tolerance
        for (int i = 0; i < syncSize; i++)
        {
            if (_track[data] != Native.FDC_BYTE_SYNC)
                return false;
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
        if (data < 0)
            return false;
        uint length = gap3Length;
        length -= Native.FDC_BYTES_CRC;            // pass DATA CRC
        for (int i = 0; i < Native.FDC_BYTES_CRC; i++)
            data = Next(data);
        bool custom = false;
        while (length-- > 0)
        {
            if (_track[data] != Native.FDC_BYTE_GAP3)
            {
                if (DetectSYNC(data, out _))
                    gap3Length -= length + Native.FDC_BYTES_CRC - 1;   // remove SYNC from GAP3
                else
                    custom = true;
                if (!custom)
                    gap3Length -= Native.FDC_BYTES_CRC;
                break;
            }
            data++;
            if (data >= _trackSize)
                break;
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
                        if (b == Native.FDC_BYTE_DATAAM_4_DELETED)
                            newSector.Flags[1] |= Native.ST2_CM;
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
                else
                    markerStart = -1;
            }
            markerCount = b == Native.FDC_BYTE_IDAM_1_3 ? markerCount + 1 : 0;
            if (markerCount == 1)
                markerStart = d;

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
                    if (crc != 0)
                        newSector.Flags[0] |= Native.ST1_DE;
                }
                continue;
            }
            if (signalGap2)
            {
                newSector.Gap2 = d;
                signalGap2 = false;
            }
            if (signalData)
            {
                if (newSector.Data < 0)
                    newSector.Data = d;
                signalData = false;
            }
        }

        if (HasFuzzyAreas)
            foreach (FluxSector s in Sectors)
                if (IsInFuzzyArea(s))
                    s.WeakCount = 2;
    }

    /// <summary>TIPFTrack/TRAWTrack::BuildSectors: sizes, CRC, GAP3 of every sector.</summary>
    public int BuildSectors()
    {
        if (_trackSize == 0 || _track == null)
            return 0;
        DetectSectors();

        for (int si = 0; si < Sectors.Count; si++)
        {
            FluxSector s = Sectors[si];
            if (s.Data < 0)
            {
                // no data field (missing DATAAM): sector without data
                s.Size = 0;
                continue;
            }
            if (s.DeclaredSize > Native.FDC_MAX_BYTES_PER_TRACK)
            {
                s.Flags[0] |= Native.ST1_DE;
                s.Flags[1] |= Native.ST2_DD;
                s.Size = (uint)_trackSize;
                continue;
            }
            uint available = (uint)(_trackSize - s.Data + StartBytePos);
            if (s.DeclaredSize > available)
            {
                s.Flags[0] |= Native.ST1_DE;
                s.Flags[1] |= Native.ST2_DD;
                s.Size = available;
                continue;
            }

            // DATA
            ushort crc = Crc((s.Flags[1] & Native.ST2_CM) != 0
                ? [0xA1, 0xA1, 0xA1, 0xF8] : [0xA1, 0xA1, 0xA1, 0xFB]);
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
            if (crc != 0)
            {
                s.Flags[0] |= Native.ST1_DE;
                s.Flags[1] |= Native.ST2_DD;
            }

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
                    if (si == Sectors.Count - 1)
                        break;   // last sector: stop at the track end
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
            else
                s.Gap3Length = gap;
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
            if ((pulses >> 14) == 1)
                value |= 1;
            pulses = (ushort)(pulses << 2);
        }
        return value;
    }
}
