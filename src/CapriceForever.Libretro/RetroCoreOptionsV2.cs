namespace CapriceForever.Libretro;

/// <summary>struct retro_core_options_v2 of libretro.h: the groups and the options (both ended by a null key).</summary>
public unsafe struct RetroCoreOptionsV2
{
    public RetroCoreOptionV2Category* Categories;
    public RetroCoreOptionV2Definition* Definitions;
}
