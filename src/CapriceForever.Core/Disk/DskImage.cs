// CapriceForever.Core - Sectors of a DSK image in memory (standard "MV - CPCEMU" or "EXTENDED"), both sides, for
// the file system without a drive (Cassette > Convertir en disquette: the files written on a new disk; the DSK
// images of the SD card of the M4 Board).
using System;
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Core.Disk;

public sealed class DskImage : ISectorDisk
{
    readonly byte[] _image;
    // (track, side, id) -> offset and size of the data of the sector in the image
    readonly Dictionary<(int, int, byte), (int Offset, int Size)> _sectors = [];

    public int Tracks { get; }
    public int Sides { get; }
    public bool WriteProtected => false;
    /// <summary>The image (changed in place by Write).</summary>
    public byte[] Image => _image;

    public DskImage(byte[] image)
    {
        _image = image ?? throw new ArgumentNullException(nameof(image));
        string sig = Encoding.ASCII.GetString(image, 0, Math.Min(8, image.Length));
        bool extended = sig.StartsWith("EXTENDED", StringComparison.Ordinal);
        if (!extended && !sig.StartsWith("MV - CPC", StringComparison.Ordinal))
            throw new ArgumentException(Lang.T("DskImage.ThisNotDSKImage"));
        int tracks = image[0x30], sides = Math.Max(1, (int)image[0x31]);
        int trackSize = image[0x32] | image[0x33] << 8;
        int p = 0x100;
        for (int t = 0; t < tracks; t++)
            for (int s = 0; s < sides; s++)
            {
                int size = extended ? image[0x34 + t * sides + s] << 8 : trackSize;
                if (size == 0)
                    continue;
                if (p + 0x100 > image.Length)
                    break;
                if (Encoding.ASCII.GetString(image, p, 10) == "Track-Info")
                {
                    int count = image[p + 0x15], data = p + 0x100;
                    for (int i = 0; i < count; i++)
                    {
                        int info = p + 0x18 + i * 8;
                        int len = extended ? image[info + 6] | image[info + 7] << 8 : 128 << Math.Min(6, (int)image[info + 3]);
                        if (data + len <= image.Length)
                            _sectors.TryAdd((t, s, image[info + 2]), (data, len));
                        data += len;
                    }
                }
                p += size;
            }
        Tracks = tracks;
        Sides = sides;
    }

    public byte[] Read(int track, byte id) => Read(track, 0, id);

    public bool Write(int track, byte id, byte[] data) => Write(track, 0, id, data);

    public byte[] Read(int track, int side, byte id) =>
        _sectors.TryGetValue((track, side, id), out (int Offset, int Size) s) ? _image.AsSpan(s.Offset, s.Size).ToArray() : null;

    public bool Write(int track, int side, byte id, byte[] data)
    {
        if (!_sectors.TryGetValue((track, side, id), out (int Offset, int Size) s))
            return false;
        data.AsSpan(0, Math.Min(data.Length, s.Size)).CopyTo(_image.AsSpan(s.Offset));
        return true;
    }
}
