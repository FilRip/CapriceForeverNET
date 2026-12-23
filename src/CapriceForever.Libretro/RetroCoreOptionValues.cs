using System.Runtime.CompilerServices;

namespace CapriceForever.Libretro;

/// <summary>The values of an option in retro_core_option_v2_definition (RETRO_NUM_CORE_OPTION_VALUES_MAX, ended by a null value).</summary>
[InlineArray(128)]
public struct RetroCoreOptionValues
{
    RetroCoreOptionValue _element;
}
