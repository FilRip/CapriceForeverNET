namespace CapriceForever.Libretro;

/// <summary>struct retro_input_descriptor of libretro.h: the name of a button.</summary>
public unsafe struct RetroInputDescriptor
{
    public uint Port;
    public uint Device;
    public uint Index;
    public uint Id;
    public byte* Description;
}
