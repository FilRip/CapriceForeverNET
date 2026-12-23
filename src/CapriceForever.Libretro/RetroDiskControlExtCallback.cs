namespace CapriceForever.Libretro;

/// <summary>struct retro_disk_control_ext_callback of libretro.h (the Disk Control of RetroArch).</summary>
public unsafe struct RetroDiskControlExtCallback
{
    public delegate* unmanaged[Cdecl]<byte, byte> SetEjectState;
    public delegate* unmanaged[Cdecl]<byte> GetEjectState;
    public delegate* unmanaged[Cdecl]<uint> GetImageIndex;
    public delegate* unmanaged[Cdecl]<uint, byte> SetImageIndex;
    public delegate* unmanaged[Cdecl]<uint> GetNumImages;
    public delegate* unmanaged[Cdecl]<uint, RetroGameInfo*, byte> ReplaceImageIndex;
    public delegate* unmanaged[Cdecl]<byte> AddImageIndex;
    public delegate* unmanaged[Cdecl]<uint, byte*, byte> SetInitialImage;
    public delegate* unmanaged[Cdecl]<uint, byte*, nuint, byte> GetImagePath;
    public delegate* unmanaged[Cdecl]<uint, byte*, nuint, byte> GetImageLabel;
}
