namespace CapriceForever.Libretro;

/// <summary>struct retro_variable of libretro.h: an option and its value (GET_VARIABLE, SET_VARIABLES).</summary>
public unsafe struct RetroVariable
{
    public byte* Key;
    public byte* Value;
}
