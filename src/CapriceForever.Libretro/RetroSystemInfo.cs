namespace CapriceForever.Libretro;

/// <summary>struct retro_system_info of libretro.h.</summary>
public unsafe struct RetroSystemInfo
{
    public byte* LibraryName;
    public byte* LibraryVersion;
    public byte* ValidExtensions;
    public byte NeedFullpath;
    public byte BlockExtract;
}
