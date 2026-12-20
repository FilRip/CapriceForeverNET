// Minimal PNG writer (screenshots), no external dependency.
using System;
using System.IO;
using System.IO.Compression;

namespace CapriceForever.Core.Imaging;

public static unsafe class PngWriter
{
    /// <summary>Saves a 32 bits (0x00RRGGBB) bitmap as PNG RGB 24 bits.</summary>
    public static void Save(string path, uint* pixels, int width, int height, int strideBytes)
    {
        using FileStream fs = File.Create(path);
        fs.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        byte[] ihdr = new byte[13];
        WriteBE(ihdr, 0, (uint)width);
        WriteBE(ihdr, 4, (uint)height);
        ihdr[8] = 8;
        ihdr[9] = 2; // 8 bits, RGB
        Chunk(fs, "IHDR", ihdr);
        MemoryStream raw = new();
        using (ZLibStream z = new(raw, CompressionLevel.Fastest, true))
        {
            byte[] line = new byte[1 + width * 3];
            for (int y = 0; y < height; y++)
            {
                uint* row = (uint*)((byte*)pixels + y * strideBytes);
                line[0] = 0;
                for (int x = 0; x < width; x++)
                {
                    uint p = row[x];
                    line[1 + x * 3] = (byte)(p >> 16);
                    line[2 + x * 3] = (byte)(p >> 8);
                    line[3 + x * 3] = (byte)p;
                }
                z.Write(line);
            }
        }
        Chunk(fs, "IDAT", raw.ToArray());
        Chunk(fs, "IEND", Array.Empty<byte>());
    }

    static void WriteBE(byte[] b, int o, uint v)
    {
        b[o] = (byte)(v >> 24);
        b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8);
        b[o + 3] = (byte)v;
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        byte[] len = new byte[4];
        WriteBE(len, 0, (uint)data.Length);
        s.Write(len);
        byte[] td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++)
            td[i] = (byte)type[i];
        Buffer.BlockCopy(data, 0, td, 4, data.Length);
        s.Write(td);
        byte[] crc = new byte[4];
        WriteBE(crc, 0, Crc(td));
        s.Write(crc);
    }

    static uint[] _table;
    static uint Crc(byte[] d)
    {
        if (_table == null)
        {
            _table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                _table[n] = c;
            }
        }
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in d)
            crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }
}
