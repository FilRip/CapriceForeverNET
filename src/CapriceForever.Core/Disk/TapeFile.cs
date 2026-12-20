namespace CapriceForever.Core.Disk;

/// <summary>A file of the tape (Data: null when it could not be read whole).</summary>
public sealed class TapeFile
{
    public string TapeName { get; init; }
    public byte Type { get; init; }
    public int Load { get; init; }
    public int Entry { get; init; }
    public int Blocks { get; set; }
    public byte[] Data { get; set; }
    /// <summary>Why it is not written (null: fine).</summary>
    public string Problem { get; set; }
    /// <summary>Name and extension on the disk (set by Convert).</summary>
    public string DiskName { get; set; }
    public string DiskExt { get; set; }
    /// <summary>To be copied on the disk (the files not chosen are left out).</summary>
    public bool Selected { get; set; } = true;
    /// <summary>Written on the disk.</summary>
    public bool Written { get; set; }

    public int Length => Data?.Length ?? 0;
    public bool IsAscii => (Type & 0x0E) == 6;
    public string DiskFullName => string.IsNullOrEmpty(DiskExt) ? DiskName : $"{DiskName}.{DiskExt}";
    public string TypeName => ((Type & 0x0E) switch
    {
        0 => "BASIC",
        2 => Lang.T("CdtViewer.Binary"),
        4 => Lang.T("AmsdosFileSystem.Screen"),
        6 => "ASCII",
        _ => Lang.F("CdtViewer.Type2", Type),
    }) + ((Type & 1) != 0 ? Lang.T("AmsdosFileSystem.Protected") : "");
}
