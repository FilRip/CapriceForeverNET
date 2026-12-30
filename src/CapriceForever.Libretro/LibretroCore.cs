// The libretro API (libretro.h, RETRO_API_VERSION 1): the retro_* functions exported by the native library that
// NativeAOT makes (UnmanagedCallersOnly), called by RetroArch on its thread. The emulation is CpcMachine of the Core:
// one frame of the CPC by retro_run (its image of 768 x 272, XRGB8888, and the sound of the frame, 62500 Hz stereo).
// RetroArch chooses the files; retro_load_game gets the content and starts it as the emulator does:
// - DSK (or an M3U list of DSK: the Disk Control of RetroArch changes the disk, LibretroCore.Disks.cs): in drive A,
//   RUN"program found on the disk (or CAT) after a reset;
// - SNA: on the machine of the snapshot (464, 664, 6128, 6128 Plus...);
// - CPR: a 6128 Plus with the cartridge;
// - CDT: in the tape deck, |TAPE then RUN" with PLAY pressed.
// Without content, the CPC starts in BASIC. The keyboard, the joysticks: LibretroCore.Input.cs; the save states:
// LibretroCore.States.cs; the options of the core (the machine, the monitor): LibretroCore.Options.cs.
// Nothing must go out of these functions as an exception (no .NET runtime around them to catch it).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using CapriceForever.Core;
using CapriceForever.Core.Host;

namespace CapriceForever.Libretro;

public static unsafe partial class LibretroCore
{
    const uint ApiVersion = 1;
    // RETRO_ENVIRONMENT_*
    const uint EnvSetPixelFormat = 10, EnvSetInputDescriptors = 11, EnvSetDiskControlInterface = 13, EnvSetSupportNoGame = 18;
    const uint EnvSetControllerInfo = 35, EnvGetDiskControlInterfaceVersion = 57, EnvSetDiskControlExtInterface = 58;
    const int PixelFormatXrgb8888 = 1;
    const uint RegionPal = 1;

    static delegate* unmanaged[Cdecl]<uint, void*, byte> _environment;
    static delegate* unmanaged[Cdecl]<void*, uint, uint, nuint, void> _videoRefresh;
    static delegate* unmanaged[Cdecl]<short, short, void> _audioSample;
    static delegate* unmanaged[Cdecl]<short*, nuint, nuint> _audioBatch;
    static delegate* unmanaged[Cdecl]<void> _inputPoll;
    static delegate* unmanaged[Cdecl]<uint, uint, uint, uint, short> _inputState;

    static CpcMachine _machine;
    static readonly List<short> _audio = new(4096);
    static short[] _audioBuffer = new short[4096];

    // strings given to RetroArch: kept for the life of the library
    static readonly byte* LibraryName = Utf8("Caprice Forever");
    // the version of the core: the one of its csproj (<Version>), "2.0"
    static readonly byte* LibraryVersion = Utf8(VersionText());
    static readonly byte* Extensions = Utf8("dsk|m3u|sna|cpr|xpr|cro|cdt");

    static byte* Utf8(string s)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(s + "\0");
        byte* p = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
        bytes.AsSpan().CopyTo(new Span<byte>(p, bytes.Length));
        return p;
    }

    /// <summary>"2.0": major and minor of the version of the assembly (AssemblyVersion of the csproj).</summary>
    static string VersionText()
    {
        Version v = typeof(LibretroCore).Assembly.GetName().Version ?? new Version(0, 0);
        return $"{v.Major}.{v.Minor}";
    }

    static string FromUtf8(byte* s) => s == null ? null : Marshal.PtrToStringUTF8((IntPtr)s);

    /// <summary>A string written into a buffer of the frontend (cut to its size, ended by 0).</summary>
    static bool CopyUtf8(string s, byte* buffer, nuint size)
    {
        if (buffer == null || size == 0 || s == null)
            return false;
        byte[] bytes = Encoding.UTF8.GetBytes(s);
        int n = (int)Math.Min((nuint)bytes.Length, size - 1);
        bytes.AsSpan(0, n).CopyTo(new Span<byte>(buffer, n));
        buffer[n] = 0;
        return true;
    }

    // ------------------------------------------------------------------ callbacks of the frontend
    [UnmanagedCallersOnly(EntryPoint = "retro_set_environment", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetEnvironment(delegate* unmanaged[Cdecl]<uint, void*, byte> cb)
    {
        _environment = cb;
        byte yes = 1;
        cb(EnvSetSupportNoGame, &yes);                     // without content: the CPC in BASIC
        cb(EnvSetControllerInfo, ControllerInfo);          // the types of controller of the ports
        RegisterOptions();
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_set_video_refresh", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetVideoRefresh(delegate* unmanaged[Cdecl]<void*, uint, uint, nuint, void> cb) => _videoRefresh = cb;

    [UnmanagedCallersOnly(EntryPoint = "retro_set_audio_sample", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetAudioSample(delegate* unmanaged[Cdecl]<short, short, void> cb) => _audioSample = cb;

    [UnmanagedCallersOnly(EntryPoint = "retro_set_audio_sample_batch", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetAudioSampleBatch(delegate* unmanaged[Cdecl]<short*, nuint, nuint> cb) => _audioBatch = cb;

    [UnmanagedCallersOnly(EntryPoint = "retro_set_input_poll", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetInputPoll(delegate* unmanaged[Cdecl]<void> cb) => _inputPoll = cb;

    [UnmanagedCallersOnly(EntryPoint = "retro_set_input_state", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetInputState(delegate* unmanaged[Cdecl]<uint, uint, uint, uint, short> cb) => _inputState = cb;

    // ------------------------------------------------------------------ the core
    [UnmanagedCallersOnly(EntryPoint = "retro_api_version", CallConvs = [typeof(CallConvCdecl)])]
    public static uint GetApiVersion() => ApiVersion;

    [UnmanagedCallersOnly(EntryPoint = "retro_init", CallConvs = [typeof(CallConvCdecl)])]
    public static void Init()
    {
        try
        {
            RegisterDiskControl();
        }
        catch (Exception)
        {
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_deinit", CallConvs = [typeof(CallConvCdecl)])]
    public static void Deinit() => CloseMachine();

    [UnmanagedCallersOnly(EntryPoint = "retro_get_system_info", CallConvs = [typeof(CallConvCdecl)])]
    public static void GetSystemInfo(RetroSystemInfo* info)
    {
        *info = default;
        info->LibraryName = LibraryName;
        info->LibraryVersion = LibraryVersion;
        info->ValidExtensions = Extensions;
        info->NeedFullpath = 0;                            // the content is given in memory (and its path)
        info->BlockExtract = 0;                            // RetroArch may take it out of a ZIP
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_get_system_av_info", CallConvs = [typeof(CallConvCdecl)])]
    public static void GetSystemAvInfo(RetroSystemAvInfo* info)
    {
        *info = default;
        info->Geometry.BaseWidth = (uint)CpcMachine.VisibleWidth;
        info->Geometry.BaseHeight = (uint)CpcMachine.VisibleHeight;
        info->Geometry.MaxWidth = (uint)CpcMachine.ScreenWidth;
        info->Geometry.MaxHeight = (uint)CpcMachine.ScreenHeight;
        // a line of the CPC is 2 pixels high on the screen (as in the emulator: 768 x 544)
        info->Geometry.AspectRatio = CpcMachine.VisibleWidth / (2f * CpcMachine.VisibleHeight);
        info->Timing.Fps = 1000000.0 / (64 * 312);         // 50.08 Hz: 312 lines of 64 µs
        info->Timing.SampleRate = CpcMachine.AudioFrequency;
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_reset", CallConvs = [typeof(CallConvCdecl)])]
    public static void Reset()
    {
        try
        {
            if (_machine == null)
                return;
            if (MachineOptionsKey() != _machineKey)
                StartContent(true);                        // options of the machine changed: made again
            else
                _machine.Reset();
        }
        catch (Exception)
        {
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_run", CallConvs = [typeof(CallConvCdecl)])]
    public static void Run()
    {
        try
        {
            if (_machine == null)
                return;
            CheckOptions();
            Input();
            _machine.RunFrame();
            if (_videoRefresh != null)
                _videoRefresh(_machine.ScreenBits, (uint)CpcMachine.VisibleWidth, (uint)CpcMachine.VisibleHeight, (nuint)_machine.ScreenBytesRow);
            FlushAudio();
        }
        catch (Exception)
        {
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_load_game", CallConvs = [typeof(CallConvCdecl)])]
    public static byte LoadGame(RetroGameInfo* game)
    {
        try
        {
            int format = PixelFormatXrgb8888;
            if (_environment == null || _environment(EnvSetPixelFormat, &format) == 0)
                return 0;
            _environment(EnvSetInputDescriptors, InputDescriptors);
            string path = game != null ? FromUtf8(game->Path) : null;
            byte[] content = null;
            if (game != null && game->Data != null && game->Size > 0)
            {
                content = new byte[(int)game->Size];
                new ReadOnlySpan<byte>(game->Data, content.Length).CopyTo(content);
            }
            else if (path != null)
                content = ReadContent(path);
            _content = content;
            _contentName = Path.GetFileName(path ?? "content.dsk");
            _contentKind = null;
            if (content != null)
            {
                _contentKind = Path.GetExtension(_contentName).ToLowerInvariant();
                switch (_contentKind)
                {
                    case ".sna":
                    case ".cpr":
                    case ".xpr":
                    case ".cro":
                    case ".cdt":
                        break;
                    case ".m3u":
                        List<DiskImage> disks = ReadDiskList(path, content);
                        if (disks == null)
                            return 0;
                        SetDisks(disks);
                        break;
                    default:
                        _contentKind = ".dsk";
                        SetDisks([new DiskImage(path, _contentName, content)]);
                        break;
                }
            }
            return (byte)(StartContent(false) ? 1 : 0);
        }
        catch (Exception)
        {
            CloseMachine();
            return 0;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_load_game_special", CallConvs = [typeof(CallConvCdecl)])]
    public static byte LoadGameSpecial(uint type, RetroGameInfo* info, nuint count) => 0;

    [UnmanagedCallersOnly(EntryPoint = "retro_unload_game", CallConvs = [typeof(CallConvCdecl)])]
    public static void UnloadGame()
    {
        CloseMachine();
        SetDisks([]);
        _content = null;
        _contentKind = null;
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_get_region", CallConvs = [typeof(CallConvCdecl)])]
    public static uint GetRegion() => RegionPal;

    [UnmanagedCallersOnly(EntryPoint = "retro_cheat_reset", CallConvs = [typeof(CallConvCdecl)])]
    public static void CheatReset()
    {
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_cheat_set", CallConvs = [typeof(CallConvCdecl)])]
    public static void CheatSet(uint index, byte enabled, byte* code)
    {
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_get_memory_data", CallConvs = [typeof(CallConvCdecl)])]
    public static void* GetMemoryData(uint id) => null;

    [UnmanagedCallersOnly(EntryPoint = "retro_get_memory_size", CallConvs = [typeof(CallConvCdecl)])]
    public static nuint GetMemorySize(uint id) => 0;

    // ------------------------------------------------------------------ content
    static byte[] _content;                               // the content loaded (null: none)
    static string _contentName;
    static string _contentKind;                           // .dsk (or a disk alone), .m3u, .sna, .cpr, .cdt, null

    /// <summary>
    /// The machine of the options with the content, started as the emulator does: at its loading, or again at
    /// the restart when the options of the machine changed (<paramref name="restart"/>: the disks keep what the
    /// CPC wrote on them, the disk of the drive stays there or out).
    /// </summary>
    static bool StartContent(bool restart)
    {
        switch (_contentKind)
        {
            case ".sna":
                LoadSnapshot(_content);
                return true;
            case ".cpr":
            case ".xpr":
            case ".cro":
                LoadCartridge(_content);
                return true;
            case ".cdt":
                CreateMachine(ResolveProfile(MachineProfile.BuiltIn[3]));
                _machine.InsertTape(_content, _contentName);
                _machine.PlayTape();
                // RUN" then a key for "Press PLAY then any key" (|TAPE first when the CPC has a disc drive)
                if (Autostart)
                    _machine.AutoType(_machine.AutoTypeStartBasic + (_profile.FloppyDrive ? "|tape\n" : "") + "run\"\n\n", 100);
                return true;
            case ".dsk":
            case ".m3u":
                bool ejected = _ejected;
                if (restart && !ejected)
                    TakeOutCurrentDisk();
                CreateMachine(ResolveProfile(MachineProfile.BuiltIn[3]));
                _ejected = restart && ejected;
                if (!_ejected && !InsertCurrentDisk())
                    return restart;
                if (Autostart)
                    _machine.RunDisk();                    // RUN"program of the disk (or CAT), after a reset
                return true;
            default:
                CreateMachine(ResolveProfile(MachineProfile.BuiltIn[3]));   // no content: the CPC in BASIC
                return true;
        }
    }

    /// <summary>A file given by its path: in a ZIP or a RAR (archive.zip#file.dsk) or alone (an archive: its first media file).</summary>
    static byte[] ReadContent(string path)
    {
        int hash = path.IndexOf('#');
        if (hash > 0 && !File.Exists(path) && MediaArchive.IsRar(path[..hash]))
            return MediaArchive.Read(MediaArchive.Combine(path[..hash], path[(hash + 1)..]));
        if (hash > 0 && !File.Exists(path))
        {
            using System.IO.Compression.ZipArchive zip = System.IO.Compression.ZipFile.OpenRead(path[..hash]);
            string inner = path[(hash + 1)..].Replace('\\', '/');
            foreach (System.IO.Compression.ZipArchiveEntry e in zip.Entries)
            {
                if (!string.Equals(e.FullName, inner, StringComparison.OrdinalIgnoreCase))
                    continue;
                using MemoryStream m = new();
                using (Stream s = e.Open())
                    s.CopyTo(m);
                return m.ToArray();
            }
            return null;
        }
        return MediaArchive.Read(path);
    }

    /// <summary>A snapshot, on the machine it was taken on (English ROMs), or on the model of the options.</summary>
    static void LoadSnapshot(byte[] content)
    {
        SnapshotInfo info = SnapshotInfo.Read(content);
        MachineProfile profile = info.CpcModel switch
        {
            0 => MachineProfile.BuiltIn[1],                // 464 (with the DDI-1)
            1 => MachineProfile.BuiltIn[2],                // 664
            4 => MachineProfile.BuiltIn[6],                // 6128 Plus
            5 => MachineProfile.BuiltIn[5],                // 464 Plus
            _ => MachineProfile.BuiltIn[3],                // 6128
        };
        profile = ResolveProfile(profile);
        if (info.Version >= 3 && !profile.IsPlus && Option(OptCrtc) == Auto)
            profile.CRTCType = info.CrtcType;
        profile.Memory64k = profile.Memory64k || info.RamSizeKB > 64;
        // a CPC+ snapshot with its cartridge (SnapshotCartridge.cs)
        string name = null;
        CartridgeImage cartridge = info.CpcModel >= 4 ? SnapshotCartridge.Read(content, out name, out _, out _) : null;
        CreateMachine(profile, cartridge == null ? null : s => SnapshotCartridge.Apply(s, cartridge, name ?? "snapshot"));
        _machine.RunFrame();
        _machine.RunFrame();
        _machine.LoadSnapshot(content);
    }

    /// <summary>A cartridge: a 6128 Plus (or the Plus of the options) with it (its system ROMs are in it).</summary>
    static void LoadCartridge(byte[] content)
    {
        string file = Path.Combine(Path.GetTempPath(), "capriceforever_libretro_" + Environment.ProcessId + ".cpr");
        File.WriteAllBytes(file, content);
        MachineProfile profile = ResolveProfile(MachineProfile.BuiltIn[6], plusOnly: true);
        profile.CartridgeFilename = file;
        try
        {
            CreateMachine(profile);
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception)
            {
            }
        }
    }

    // ------------------------------------------------------------------ machine
    /// <summary>The machine of a profile, with the ROMs built into the Core: RetroArch needs no BIOS file.</summary>
    static MachineProfile _profile;                       // that of the machine running
    static string _machineKey;                            // the options that made it

    static void CreateMachine(MachineProfile model, Action<CpcSettings> adjust = null)
    {
        CloseMachine();
        MachineProfile profile = model.Clone();
        profile.RewindSeconds = 0;                         // the rewind is that of RetroArch
        CpcSettings settings = profile.CreateSettings("", []);
        adjust?.Invoke(settings);
        CpcMachine m = new(settings);
        uint err = m.Start();
        if (err != 0)
        {
            m.Dispose();
            throw new InvalidOperationException($"engine error 0x{err:X}");
        }
        m.AudioOutput = samples =>
        {
            foreach (short s in samples)
                _audio.Add(s);
        };
        m.AudioEnabled = true;
        _machine = m;
        _profile = profile;
        _machineKey = MachineOptionsKey();
        ApplyDisplayOptions();
        NewSession();
        ReleaseKeys();
    }

    static void CloseMachine()
    {
        try
        {
            _machine?.Dispose();
        }
        catch (Exception)
        {
        }
        _machine = null;
        _audio.Clear();
    }

    /// <summary>The sound of the frame to RetroArch (stereo frames, as much as it takes each call).</summary>
    static void FlushAudio()
    {
        int count = _audio.Count & ~1;
        if (count == 0 || _audioBatch == null)
        {
            _audio.Clear();
            return;
        }
        if (_audioBuffer.Length < count)
            _audioBuffer = new short[count];
        _audio.CopyTo(0, _audioBuffer, 0, count);
        _audio.Clear();
        fixed (short* p = _audioBuffer)
        {
            nuint frames = (nuint)(count / 2), done = 0;
            for (int guard = 0; done < frames && guard < 64; guard++)
            {
                nuint taken = _audioBatch(p + done * 2, frames - done);
                if (taken == 0)
                    break;
                done += taken;
            }
        }
    }
}
