namespace CapriceForever.Libretro;

/// <summary>struct retro_core_option_v2_definition of libretro.h: an option, its values and its default value.</summary>
public unsafe struct RetroCoreOptionV2Definition
{
    public byte* Key;
    public byte* Desc;
    public byte* DescCategorized;
    public byte* Info;
    public byte* InfoCategorized;
    public byte* CategoryKey;
    public RetroCoreOptionValues Values;
    public byte* DefaultValue;
}
