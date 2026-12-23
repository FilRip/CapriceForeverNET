// The Disk Control of RetroArch (retro_disk_control_ext_callback): the disks of the content (one DSK, or the DSK of
// an M3U list, for the games on several disks or faces) in drive A of the CPC. RetroArch ejects the disk, chooses
// another one in the list, puts it in, and can add disks to the list (Disk Control > Load New Disk). What the CPC
// writes on a disk is kept with it while RetroArch runs (when it is taken out), not written to its file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CapriceForever.Core.Host;

namespace CapriceForever.Libretro;

public static unsafe partial class LibretroCore
{
    static List<DiskImage> _disks = [];
    static int _diskIndex;
    static bool _ejected;
    static int _initialIndex = -1;                        // set_initial_image: the disk of the last session
    static string _initialPath;

    static RetroDiskControlExtCallback* _diskControl;

    /// <summary>The Disk Control given to RetroArch (the extended one, or the first one when it is all it has).</summary>
    static void RegisterDiskControl()
    {
        if (_environment == null)
            return;
        if (_diskControl == null)
        {
            _diskControl = (RetroDiskControlExtCallback*)NativeMemory.AllocZeroed((nuint)sizeof(RetroDiskControlExtCallback));
            _diskControl->SetEjectState = &SetEjectState;
            _diskControl->GetEjectState = &GetEjectState;
            _diskControl->GetImageIndex = &GetImageIndex;
            _diskControl->SetImageIndex = &SetImageIndex;
            _diskControl->GetNumImages = &GetNumImages;
            _diskControl->ReplaceImageIndex = &ReplaceImageIndex;
            _diskControl->AddImageIndex = &AddImageIndex;
            _diskControl->SetInitialImage = &SetInitialImage;
            _diskControl->GetImagePath = &GetImagePath;
            _diskControl->GetImageLabel = &GetImageLabel;
        }
        uint version = 0;
        if (_environment(EnvGetDiskControlInterfaceVersion, &version) != 0 && version >= 1)
            _environment(EnvSetDiskControlExtInterface, _diskControl);
        else
            _environment(EnvSetDiskControlInterface, _diskControl);    // the first 7 functions, in the same order
    }

    static void SetDisks(List<DiskImage> disks)
    {
        _disks = disks;
        _diskIndex = 0;
        _ejected = false;
        if (_initialIndex >= 0 && _initialIndex < disks.Count
            && (_initialPath == null || string.Equals(disks[_initialIndex].Path, _initialPath, StringComparison.OrdinalIgnoreCase)))
            _diskIndex = _initialIndex;
        _initialIndex = -1;
        _initialPath = null;
    }

    /// <summary>An M3U list: one file a line (paths from the folder of the list, "file|label"), # for a comment.</summary>
    static List<DiskImage> ReadDiskList(string path, byte[] content)
    {
        string folder = Path.GetDirectoryName(path) ?? "";
        List<DiskImage> disks = [];
        foreach (string raw in System.Text.Encoding.UTF8.GetString(content).Split('\n'))
        {
            string line = raw.Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            string label = null;
            int bar = line.IndexOf('|');
            if (bar >= 0)
            {
                label = line[(bar + 1)..].Trim();
                line = line[..bar].Trim();
            }
            string file = Path.IsPathRooted(line) ? line : Path.Combine(folder, line);
            disks.Add(new DiskImage(file, string.IsNullOrEmpty(label) ? Path.GetFileNameWithoutExtension(file) : label, null));
        }
        return disks.Count == 0 ? null : disks;
    }

    /// <summary>The disk of the index in drive A (read from its file the first time).</summary>
    static bool InsertCurrentDisk()
    {
        if (_machine == null || _diskIndex < 0 || _diskIndex >= _disks.Count)
            return false;
        DiskImage d = _disks[_diskIndex];
        d.Data ??= d.Path != null ? ReadContent(d.Path) : null;
        if (d.Data == null)
            return false;
        _machine.InsertDisk(DiskDrive.A, d.Data, Path.GetFileName(d.Path ?? d.Label + ".dsk"));
        return true;
    }

    /// <summary>The disk of drive A taken out: what the CPC wrote on it stays with it.</summary>
    static void TakeOutCurrentDisk()
    {
        if (_machine == null)
            return;
        try
        {
            if (_diskIndex >= 0 && _diskIndex < _disks.Count && _machine.IsDiskInserted(DiskDrive.A))
                _disks[_diskIndex].Data = _machine.GetDiskImage(DiskDrive.A);
        }
        catch (Exception)
        {
        }
        _machine.EjectDisk(DiskDrive.A);
    }

    // ------------------------------------------------------------------ retro_disk_control_ext_callback
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte SetEjectState(byte ejected)
    {
        try
        {
            if ((ejected != 0) == _ejected)
                return 1;
            if (ejected != 0)
                TakeOutCurrentDisk();
            else if (_diskIndex < _disks.Count)
                InsertCurrentDisk();
            _ejected = ejected != 0;
            return 1;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte GetEjectState() => (byte)(_ejected ? 1 : 0);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static uint GetImageIndex() => (uint)_diskIndex;

    /// <summary>The disk chosen while the drive is open (index = count: no disk).</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte SetImageIndex(uint index)
    {
        if (index > _disks.Count)
            return 0;
        if (_machine == null)
        {
            _initialIndex = (int)index;                    // before the content: kept for it
            return 1;
        }
        if (!_ejected)
            return 0;
        _diskIndex = (int)index;
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static uint GetNumImages() => (uint)_disks.Count;

    /// <summary>A disk of the list replaced by a file (info null: taken out of the list).</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte ReplaceImageIndex(uint index, RetroGameInfo* info)
    {
        try
        {
            if (index >= _disks.Count)
                return 0;
            if (info == null)
            {
                _disks.RemoveAt((int)index);
                if (_diskIndex > index || (_diskIndex == index && _diskIndex == _disks.Count && _diskIndex > 0))
                    _diskIndex--;
                return 1;
            }
            string path = FromUtf8(info->Path);
            byte[] data = null;
            if (info->Data != null && info->Size > 0)
            {
                data = new byte[(int)info->Size];
                new ReadOnlySpan<byte>(info->Data, data.Length).CopyTo(data);
            }
            else if (path != null)
                data = ReadContent(path);
            if (data == null)
                return 0;
            string name = Path.GetFileName(path ?? $"disk{index + 1}.dsk");
            _disks[(int)index] = new DiskImage(path, Path.GetFileNameWithoutExtension(name), data);
            return 1;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte AddImageIndex()
    {
        _disks.Add(new DiskImage(null, $"Disk {_disks.Count + 1}", null));
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte SetInitialImage(uint index, byte* path)
    {
        _initialIndex = (int)index;
        _initialPath = FromUtf8(path);
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte GetImagePath(uint index, byte* path, nuint length) =>
        (byte)(index < _disks.Count && CopyUtf8(_disks[(int)index].Path, path, length) ? 1 : 0);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte GetImageLabel(uint index, byte* label, nuint length) =>
        (byte)(index < _disks.Count && CopyUtf8(_disks[(int)index].Label, label, length) ? 1 : 0);
}
