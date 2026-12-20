using System;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Disk;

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
        if (Encoding.ASCII.GetString(f, p, 4) != "DATA")
            throw new InvalidDataException(Lang.T("FluxDiskImage.RAWDATABlockExpected"));
        uint recordSize = BE32(f, p + 4);
        if (recordSize != 28)
            throw new InvalidDataException(Lang.T("FluxDiskImage.RAWInvalidDATABlock"));
        if (FluxDiskImage.RecordCrc(f, p, (int)recordSize) != BE32(f, p + 8))
            throw new InvalidDataException(Lang.T("FluxDiskImage.RAWWrongCRCDATABlock"));
        p += 12;
        uint dataSize = BE32(f, p);
        Id = BE32(f, p + 12);
        uint densitySize = BE32(f, p + 16);
        if (dataSize + recordSize > streamSize)
            throw new InvalidDataException(Lang.T("FluxDiskImage.RAWDATABlockTruncated"));
        p += 24 + (int)densitySize;
        if (Encoding.ASCII.GetString(f, p, 4) != "PACK")
            throw new InvalidDataException(Lang.T("FluxDiskImage.RAWPACKBlockExpected"));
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
        if (nbRev == 0)
            return;
        Array.Copy(f, p, _mfm, 0, _revSize[0]);     // first revolution as is
        p += _revSize[0];
        for (int i = 1; i < nbRev; i++)
            p = Decompress(f, p, _revStart[i], _revSize[i]);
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
                    while (n-- > 0 && dest < max)
                        _mfm[dest++] = _mfm[buf++];
            }
            else
            {
                n = n << 8 | src[s++];
                while (n-- > 0 && dest < max)
                    _mfm[dest++] = src[s++];
            }
        }
        return s;
    }

    void DecodeRevolution(int index)
    {
        int size = _revSize[index];
        _trackSize = size / 2 + (size & 1);
        _track = new byte[_trackSize];
        byte[] rev = new byte[size];
        Array.Copy(_mfm, _revStart[index], rev, 0, size);
        int d = 0, src = 0;
        while (size-- > 0)
        {
            if (size > 0)
            {
                _track[d++] = GetByteFromPulses(rev, src);
                src += 2;
                size--;
            }
            else
            {
                _track[d++] = GetHalfByteFromPulses(rev, src);
                src++;
            }
        }
    }

    /// <summary>TRAWTrack::DetectTrack: finds the revolution and the bit/pulse alignment that shows an IDAM.</summary>
    internal unsafe bool DetectTrack()
    {
        if (_revSize == null)
            return false;
        for (int r = 0; r < _revSize.Length; r++)
        {
            DecodeRevolution(r);
            if (_trackSize == 0)
                continue;
            byte[] shifted = new byte[_trackSize];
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
