namespace CapriceForever.Libretro;

/// <summary>struct retro_game_info of libretro.h.</summary>
public unsafe struct RetroGameInfo
{
    public byte* Path;
    public void* Data;
    public nuint Size;
    public byte* Meta;
}
