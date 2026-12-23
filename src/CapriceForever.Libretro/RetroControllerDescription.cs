namespace CapriceForever.Libretro;

/// <summary>struct retro_controller_description of libretro.h: a type of controller of a port.</summary>
public unsafe struct RetroControllerDescription
{
    public byte* Desc;
    public uint Id;
}
