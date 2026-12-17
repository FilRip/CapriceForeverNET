// CapriceForever.Core - What the graphics explorer (Outils > Explorateur graphique, TFormGraphicsExplorer of the
// original) needs from the machine: the memory seen by the Z80 (read or write banks) or the whole RAM, the screen
// mode and the colours of the pens, and the way the tiles are laid out in memory.
using System;

namespace CapriceForever.Core.Host;

/// <summary>
/// Memory explored: banks read by the Z80, banks written by the Z80, or the RAM itself (one block of 64 KB, chosen
/// by its number: 0 = the first 64 KB, 1 = 64-128 KB of a 6128 or of an extension...).
/// </summary>
public enum GraphicsMemory { Z80Read, Z80Write, Ram }

/// <summary>
/// How the tiles are laid out in memory.
/// Linear: the bytes of a tile follow each other (line after line) and the tiles follow each other column after
/// column. Screen: as the CPC screen, the lines of a tile are &amp;800 bytes apart and the tiles of a row are side
/// by side (a row of tiles is <see cref="Cols"/> × <see cref="TileX"/> bytes).
/// </summary>
public readonly record struct GraphicsLayout(bool Screen, int TileX, int TileY, int Cols, int Rows)
{
    public int TileBytes => TileX * TileY;

    /// <summary>Bytes shown by the grid (the "page" of the scroll bar).</summary>
    public int PageSize => Cols * Rows * TileBytes;

    /// <summary>Bytes of one step of the scroll bar: a column of tiles (linear) or a row of tiles (screen).</summary>
    public int SmallChange => Screen ? Cols * TileX : Rows * TileBytes;

    /// <summary>Address of the tile in column <paramref name="col"/>, row <paramref name="row"/> of the grid.</summary>
    public int TileAddress(int topLeft, int col, int row) => Screen
        ? topLeft + col * TileX + row * TileX * Cols
        : topLeft + col * TileBytes * Rows + row * TileBytes;

    /// <summary>Address of the byte <paramref name="x"/> of line <paramref name="y"/> of a tile.</summary>
    public int ByteAddress(int tile, int x, int y) => Screen ? tile + 0x800 * y + x : tile + y * TileX + x;
}

/// <summary>
/// How a map gives the tiles of its cells (Mapper of the explorer): one byte per cell; RL0 (a 0 followed by a count
/// gives that many cells of tile 0); words big endian (2 bytes, high byte first); compressed and linear (a count byte:
/// bit 7 set, the next count &amp; 127 bytes are tiles; otherwise the next byte is repeated count times).
/// </summary>
public enum MapIndexing { LinearBytes, CompressedRL0, WordsBigEndian, CompressedLinear }

/// <summary>A map read from memory: for each cell (row after row) the tile (-1: none) and the address of its data.</summary>
public sealed record GraphicsMap(int[] Tiles, int[] Addresses, short[] Data);

public static class MapDecoder
{
    /// <summary>
    /// Reads a map of <paramref name="mapX"/> × <paramref name="mapY"/> cells from <paramref name="start"/>
    /// (UpdateMapPreview and UpdateMapPreviewData* of TFormGraphicsExplorer). The cells are filled from the left
    /// (from the right with <paramref name="reverseX"/>) and from the top (from the bottom with <paramref name="reverseY"/>).
    /// Tile numbers are taken modulo <paramref name="tiles"/>.
    /// </summary>
    public static (int[] Tiles, int[] Addresses) Decode(Func<int, byte> read, int max, int start, int mapX, int mapY,
        bool reverseX, bool reverseY, int tiles, MapIndexing indexing)
    {
        int n = mapX * mapY;
        var index = new int[n];
        var addresses = new int[n];
        Array.Fill(index, -1);
        Array.Fill(addresses, -1);
        tiles = Math.Max(1, tiles);
        int address = start;
        byte occurrences = 0, increments = 0;

        void Cell(int i)
        {
            switch (indexing)
            {
                case MapIndexing.CompressedRL0:
                    if (occurrences > 0)
                    {
                        index[i] = 0; addresses[i] = address;
                        occurrences--;
                        if (occurrences == 0) address += 2;
                    }
                    else if (address <= max)
                    {
                        byte d = read(address);
                        index[i] = d % tiles; addresses[i] = address;
                        if (d == 0)
                        {
                            if (address + 1 <= max)
                            {
                                occurrences = (byte)(read(address + 1) - 1);
                                if (occurrences == 0) address += 2;
                            }
                        }
                        else address++;
                    }
                    break;
                case MapIndexing.WordsBigEndian:
                {
                    int w = read(address) << 8 | (address + 1 <= max ? read(address + 1) : 0);
                    index[i] = w % tiles; addresses[i] = address;
                    address += 2;
                    break;
                }
                case MapIndexing.CompressedLinear:
                    if (occurrences > 0)
                    {
                        index[i] = read(address) % tiles; addresses[i] = address;
                        occurrences--;
                        if (occurrences == 0) address++;
                    }
                    else if (increments > 0)
                    {
                        index[i] = read(address) % tiles; addresses[i] = address++;
                        increments--;
                    }
                    else if (address <= max)
                    {
                        byte inc = read(address++);
                        if (address <= max)
                        {
                            index[i] = read(address) % tiles; addresses[i] = address;
                            if ((inc & 0x80) != 0) { increments = (byte)((inc & 0x7F) - 1); address++; }
                            else
                            {
                                occurrences = (byte)(inc - 1);
                                if (occurrences == 0) address++;
                            }
                        }
                    }
                    break;
                default:
                    index[i] = read(address) % tiles; addresses[i] = address;
                    address++;
                    break;
            }
        }

        for (int ly = 0; ly < mapY; ly++)
        {
            int y = reverseY ? mapY - 1 - ly : ly;
            for (int lx = 0; lx < mapX; lx++)
            {
                int x = reverseX ? mapX - 1 - lx : lx;
                if (address <= max) Cell(y * mapX + x);
            }
        }
        return (index, addresses);
    }
}

public sealed unsafe partial class CpcMachine
{
    /// <summary>
    /// A map (Mapper of the explorer): the tiles of its cells, the address of the data of each cell, and the bytes
    /// of the tiles drawn (as <see cref="ReadGraphicsTiles"/>, with layout.Cols × layout.Rows = the size of the map).
    /// Tile n is at <paramref name="firstTile"/> + n × TileBytes.
    /// </summary>
    public GraphicsMap ReadGraphicsMap(GraphicsMemory memory, GraphicsLayout layout, int firstTile, int tiles, int start,
        bool reverseX, bool reverseY, MapIndexing indexing, int block = 0)
    {
        int max = GraphicsMemoryMax(memory, block);
        var (index, addresses) = MapDecoder.Decode(a => ReadGraphics(memory, a, block), max, Math.Clamp(start, 0, Math.Max(0, max)),
            layout.Cols, layout.Rows, reverseX, reverseY, tiles, indexing);
        var data = new short[layout.PageSize];
        int i = 0;
        for (int cell = 0; cell < index.Length; cell++)
        {
            int tile = index[cell] < 0 ? -1 : firstTile + index[cell] * layout.TileBytes;
            for (int y = 0; y < layout.TileY; y++)
                for (int x = 0; x < layout.TileX; x++)
                {
                    int a = tile < 0 ? -1 : layout.ByteAddress(tile, x, y);
                    data[i++] = a >= 0 && a <= max ? ReadGraphics(memory, a, block) : (short)-1;
                }
        }
        return new GraphicsMap(index, addresses, data);
    }

    /// <summary>Number of blocks of 64 KB of the RAM (1 for a 464, 2 for a 6128, more with an extension).</summary>
    public int RamBlocks => Math.Max(1, ((int)NativeCPC->ram_size + 63) / 64);

    /// <summary>
    /// Highest address of a memory: &amp;FFFF, or less for the last block of the RAM when its size is not a
    /// multiple of 64 KB (-1 for a block beyond the RAM).
    /// </summary>
    public int GraphicsMemoryMax(GraphicsMemory memory, int block = 0)
    {
        if (memory != GraphicsMemory.Ram) return 0xFFFF;
        int left = (int)NativeCPC->ram_size * 1024 - block * 0x10000;
        return Math.Min(0xFFFF, left - 1);
    }

    public byte ReadGraphics(GraphicsMemory memory, int address, int block = 0) => memory switch
    {
        GraphicsMemory.Z80Read => Native.Engine_ReadBankedRead(NativeCPC, (uint)address & 0xFFFF),
        GraphicsMemory.Z80Write => Native.Engine_ReadBankedWrite(NativeCPC, (uint)address & 0xFFFF),
        _ => address >= 0 && address <= GraphicsMemoryMax(memory, block)
            ? Native.Engine_ReadRAM(NativeCPC, (uint)(block * 0x10000 + address)) : (byte)0xFF,
    };

    public void WriteGraphics(GraphicsMemory memory, int address, byte value, int block = 0)
    {
        switch (memory)
        {
            case GraphicsMemory.Z80Read: Native.Engine_WriteBankedRead(NativeCPC, (uint)address & 0xFFFF, value); break;
            case GraphicsMemory.Z80Write: Native.Engine_WriteBankedWrite(NativeCPC, (uint)address & 0xFFFF, value); break;
            default:
                if (address >= 0 && address <= GraphicsMemoryMax(memory, block))
                    Native.Engine_WriteRAM(NativeCPC, (uint)(block * 0x10000 + address), value);
                break;
        }
    }

    /// <summary>Screen mode of the Gate Array (0, 1, 2; the undocumented mode 3 is returned as 3).</summary>
    public int ScreenMode => (int)(NativeCPC->GateArray->scr_mode & 3);

    /// <summary>
    /// RGB (0xRRGGBB) of the 16 pens as they are shown: the Gate Array colours, or those of the ASIC on a CPC+,
    /// through the monitor chosen (colour, green, night).
    /// </summary>
    public int[] GetPenColours()
    {
        var pens = new int[16];
        tGateArray* ga = NativeCPC->GateArray;
        for (int i = 0; i < 16; i++) pens[i] = (int)(ga->palette[i] & 0xFFFFFF);
        return pens;
    }

    /// <summary>Hardware colour (0-31) of the 16 pens of the Gate Array.</summary>
    public int[] GetPenHardwareColours()
    {
        var hw = new int[16];
        tGateArray* ga = NativeCPC->GateArray;
        for (int i = 0; i < 16; i++) hw[i] = (int)(ga->ink_values[i] & 31);
        return hw;
    }

    /// <summary>
    /// Bytes of all the tiles of the grid, tile after tile (row after row of the grid, then line after line in the
    /// tile): index ((row × Cols + col) × TileY + y) × TileX + x. -1 for an address beyond the memory.
    /// </summary>
    public short[] ReadGraphicsTiles(GraphicsMemory memory, GraphicsLayout layout, int topLeft, int block = 0)
    {
        int max = GraphicsMemoryMax(memory, block);
        var data = new short[layout.PageSize];
        int i = 0;
        for (int row = 0; row < layout.Rows; row++)
            for (int col = 0; col < layout.Cols; col++)
            {
                int tile = layout.TileAddress(topLeft, col, row);
                for (int y = 0; y < layout.TileY; y++)
                    for (int x = 0; x < layout.TileX; x++)
                    {
                        int a = layout.ByteAddress(tile, x, y);
                        data[i++] = tile <= max && a <= max ? ReadGraphics(memory, a, block) : (short)-1;
                    }
            }
        return data;
    }

    /// <summary>Pens of the pixels of a byte of the screen memory in a mode (2, 4 or 8 pixels, the left one first).</summary>
    public static int[] DecodePixels(byte d, int mode)
    {
        switch (mode)
        {
            case 1:
                return new[]
                {
                    ((d & 8) >> 2) | ((d & 0x80) >> 7), ((d & 4) >> 1) | ((d & 0x40) >> 6),
                    (d & 2) | ((d & 0x20) >> 5), ((d & 1) << 1) | ((d & 0x10) >> 4),
                };
            case 2:
            {
                var p = new int[8];
                for (int b = 0; b < 8; b++) p[b] = (d >> (7 - b)) & 1;
                return p;
            }
            default:              // 0 (and 3)
                return new[]
                {
                    ((d & 2) << 2) | ((d & 0x20) >> 3) | ((d & 8) >> 2) | ((d & 0x80) >> 7),
                    ((d & 1) << 3) | ((d & 0x10) >> 2) | ((d & 4) >> 1) | ((d & 0x40) >> 6),
                };
        }
    }

    /// <summary>Pixels in a byte of the screen memory: 2 (mode 0 and 3), 4 (mode 1) or 8 (mode 2).</summary>
    public static int PixelsPerByte(int mode) => mode == 2 ? 8 : mode == 1 ? 4 : 2;

    /// <summary>
    /// The byte <paramref name="d"/> with the pixel <paramref name="pixel"/> (0 = left) in pen <paramref name="pen"/>
    /// (WritePixelMode0/1/2 of TFormGraphicsEditor).
    /// </summary>
    public static byte EncodePixel(byte d, int mode, int pixel, int pen)
    {
        int v = d;
        switch (mode)
        {
            case 1:
            {
                int shift = 3 - (pixel & 3);          // pixel 0: bits 7 and 3
                v &= ~(0x88 >> (pixel & 3));
                v |= ((pen & 1) << (4 + shift)) | (((pen >> 1) & 1) << shift);
                break;
            }
            case 2:
            {
                int bit = 7 - (pixel & 7);
                v = (v & ~(1 << bit)) | ((pen & 1) << bit);
                break;
            }
            default:
                if ((pixel & 1) == 0)
                {
                    v &= ~0xAA;
                    v |= ((pen & 1) << 7) | ((pen & 2) << 2) | ((pen & 4) << 3) | ((pen & 8) >> 2);
                }
                else
                {
                    v &= ~0x55;
                    v |= ((pen & 1) << 6) | ((pen & 2) << 1) | ((pen & 4) << 2) | ((pen & 8) >> 3);
                }
                break;
        }
        return (byte)v;
    }
}
