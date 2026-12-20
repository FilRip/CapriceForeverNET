using System;

namespace CapriceForever.Core.Host;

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
        int[] index = new int[n];
        int[] addresses = new int[n];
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
                        index[i] = 0;
                        addresses[i] = address;
                        occurrences--;
                        if (occurrences == 0)
                            address += 2;
                    }
                    else if (address <= max)
                    {
                        byte d = read(address);
                        index[i] = d % tiles;
                        addresses[i] = address;
                        if (d == 0)
                        {
                            if (address + 1 <= max)
                            {
                                occurrences = (byte)(read(address + 1) - 1);
                                if (occurrences == 0)
                                    address += 2;
                            }
                        }
                        else
                            address++;
                    }
                    break;
                case MapIndexing.WordsBigEndian:
                    {
                        int w = read(address) << 8 | (address + 1 <= max ? read(address + 1) : 0);
                        index[i] = w % tiles;
                        addresses[i] = address;
                        address += 2;
                        break;
                    }
                case MapIndexing.CompressedLinear:
                    if (occurrences > 0)
                    {
                        index[i] = read(address) % tiles;
                        addresses[i] = address;
                        occurrences--;
                        if (occurrences == 0)
                            address++;
                    }
                    else if (increments > 0)
                    {
                        index[i] = read(address) % tiles;
                        addresses[i] = address++;
                        increments--;
                    }
                    else if (address <= max)
                    {
                        byte inc = read(address++);
                        if (address <= max)
                        {
                            index[i] = read(address) % tiles;
                            addresses[i] = address;
                            if ((inc & 0x80) != 0)
                            {
                                increments = (byte)((inc & 0x7F) - 1);
                                address++;
                            }
                            else
                            {
                                occurrences = (byte)(inc - 1);
                                if (occurrences == 0)
                                    address++;
                            }
                        }
                    }
                    break;
                default:
                    index[i] = read(address) % tiles;
                    addresses[i] = address;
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
                if (address <= max)
                    Cell(y * mapX + x);
            }
        }
        return (index, addresses);
    }
}
