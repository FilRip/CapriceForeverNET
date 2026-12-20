namespace CapriceForever.Core.Host;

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
