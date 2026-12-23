namespace CapriceForever.Libretro;

/// <summary>struct retro_core_option_value of libretro.h: a value of an option and its label.</summary>
public unsafe struct RetroCoreOptionValue
{
    public byte* Value;
    public byte* Label;
}
