// CapriceForever.Core - The tiles and the maps of the graphics explorer read from any memory: that of the CPC
// (CpcMachine.Graphics.cs) or a buffer (a file of a disk, of the PC, a whole disk), given by a function that reads a
// byte and the highest address.
using System;

namespace CapriceForever.Core.Host;

public static class GraphicsReader
{
    /// <summary>
    /// Bytes of all the tiles of the grid, tile after tile (row after row of the grid, then line after line in the
    /// tile): index ((row × Cols + col) × TileY + y) × TileX + x. -1 for an address beyond <paramref name="max"/>.
    /// </summary>
    public static short[] ReadTiles(Func<int, byte> read, int max, GraphicsLayout layout, int topLeft)
    {
        short[] data = new short[layout.PageSize];
        int i = 0;
        for (int row = 0; row < layout.Rows; row++)
            for (int col = 0; col < layout.Cols; col++)
            {
                int tile = layout.TileAddress(topLeft, col, row);
                for (int y = 0; y < layout.TileY; y++)
                    for (int x = 0; x < layout.TileX; x++)
                    {
                        int a = layout.ByteAddress(tile, x, y);
                        data[i++] = tile <= max && a <= max ? read(a) : (short)-1;
                    }
            }
        return data;
    }

    /// <summary>
    /// A map (Mapper of the explorer): the tiles of its cells, the address of the data of each cell, and the bytes of
    /// the tiles drawn (as <see cref="ReadTiles"/>, with layout.Cols × layout.Rows = the size of the map). Tile n is at
    /// <paramref name="firstTile"/> + n × TileBytes.
    /// </summary>
    public static GraphicsMap ReadMap(Func<int, byte> read, int max, GraphicsLayout layout, int firstTile, int tiles, int start,
        bool reverseX, bool reverseY, MapIndexing indexing)
    {
        (int[] index, int[] addresses) = MapDecoder.Decode(read, max, Math.Clamp(start, 0, Math.Max(0, max)),
            layout.Cols, layout.Rows, reverseX, reverseY, tiles, indexing);
        short[] data = new short[layout.PageSize];
        int i = 0;
        for (int cell = 0; cell < index.Length; cell++)
        {
            int tile = index[cell] < 0 ? -1 : firstTile + index[cell] * layout.TileBytes;
            for (int y = 0; y < layout.TileY; y++)
                for (int x = 0; x < layout.TileX; x++)
                {
                    int a = tile < 0 ? -1 : layout.ByteAddress(tile, x, y);
                    data[i++] = a >= 0 && a <= max ? read(a) : (short)-1;
                }
        }
        return new GraphicsMap(index, addresses, data);
    }

    /// <summary>Blocks of 64 KB of a buffer (at least 1).</summary>
    public static int Blocks(byte[] buffer) => Math.Max(1, (buffer.Length + 0xFFFF) / 0x10000);

    /// <summary>Highest address of the block <paramref name="block"/> of a buffer (-1: beyond the buffer).</summary>
    public static int Max(byte[] buffer, int block) => Math.Min(0xFFFF, buffer.Length - block * 0x10000 - 1);

    /// <summary>Byte of the block <paramref name="block"/> of a buffer (&amp;FF beyond it).</summary>
    public static byte Read(byte[] buffer, int block, int address)
    {
        int i = block * 0x10000 + address;
        return address >= 0 && i < buffer.Length ? buffer[i] : (byte)0xFF;
    }
}
