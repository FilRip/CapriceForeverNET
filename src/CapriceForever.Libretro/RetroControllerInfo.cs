namespace CapriceForever.Libretro;

/// <summary>struct retro_controller_info of libretro.h: the types of controller of a port.</summary>
public unsafe struct RetroControllerInfo
{
    public RetroControllerDescription* Types;
    public uint NumTypes;
}
