// CapriceForever.Core - Machine profiles, compatible with the .ini files of Caprice Forever
// (sections [Emulator] and [Roms] of TSettings).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed class MachineProfile
{
    public const string EmptyRom = "Empty";
    public const string DefaultOS = "Default OS";
    public const string DefaultBASIC = "Default BASIC";
    public const string DefaultAMSDOS = "Default AMSDOS";
    public const string DefaultSiliconDisc = "Default Silicon Disc 1.3";
    public const string DefaultMultiface2 = "Default Multiface Two";
    /// <summary>ROM of the dk'tronics speech synthesizer built into the emulator (RSX |SAY, |SPEAK...).</summary>
    public const string DefaultDkSpeech = "Default DK'Tronics Speech";
    public const string DefaultM4 = "Default M4 Board";
    public const string DefaultParaDOS = "Default ParaDOS 1.2";
    public const string DefaultUsifac = "Default USIfAC II";
    /// <summary>An upper ROM to write in (16 KB): a background ROM "EMPTY" that does nothing, the rest zeros (BlankRom).</summary>
    public const string DefaultBlankRom = "Default Blank ROM";

    /// <summary>Upper ROMs built into the emulator, with their label (Réglages de la machine, "Intégrée").</summary>
    public static (string Name, string Label)[] BuiltInUpperRoms => new (string Name, string Label)[] {
        (DefaultBASIC, Lang.T("MachineProfile.BASICMachine")),
        (DefaultAMSDOS, "AMSDOS"),
        (DefaultSiliconDisc, "Silicon Disc 1.3"),
        (DefaultDkSpeech, "Speech dk'tronics"),
        (DefaultM4, "M4 Board 2.0.6"),
        (DefaultParaDOS, "ParaDOS 1.2"),
        (DefaultUsifac, "USIfAC II (7g)"),
        (DefaultBlankRom, Lang.T("MachineProfile.BlankRom")),
    };

    /// <summary>
    /// The blank upper ROM (to write a ROM in it, in the debugger): a background ROM (type 1, version 1.00) whose table
    /// of commands has one name, EMPTY, the entry of its initialisation (SCF, RET: nothing to do, the memory limits kept,
    /// as the firmware asks); the rest zeros.
    /// </summary>
    public static byte[] BlankRom()
    {
        byte[] rom = new byte[Native.ROM_SIZE];
        byte[] header =
        [
            0x01, 0x01, 0x00, 0x00,                 // background ROM, version 1.00
            0x09, 0xC0,                             // table of the names at &C009
            0xC3, 0x10, 0xC0,                       // jump table: initialisation at &C010
            (byte)'E', (byte)'M', (byte)'P', (byte)'T', (byte)('Y' | 0x80), 0x00,
            0x00,
            0x37, 0xC9,                             // &C010: SCF, RET
        ];
        header.CopyTo(rom, 0);
        return rom;
    }

    public static readonly string[] DeviceNames =
    [
        "CPC_464_UK", "CPC_664_UK", "CPC_6128_UK", "CPC_464_FR", "CPC_664_FR", "CPC_6128_FR", "CPC_464_SP", "CPC_6128_SP",
        "PLUS_464_UK", "PLUS_464_FR", "PLUS_464_SP", "PLUS_6128_UK", "PLUS_6128_FR", "PLUS_6128_SP",
    ];

    public static string[] DeviceLabels => new string[] {
        Lang.T("MachineProfile.CPC464English"), Lang.T("MachineProfile.CPC664English"), Lang.T("MachineProfile.CPC6128English"), Lang.T("MachineProfile.CPC464French"), Lang.T("MachineProfile.CPC664French"),
        Lang.T("MachineProfile.CPC6128French"), Lang.T("MachineProfile.CPC464Spanish"), Lang.T("MachineProfile.CPC6128Spanish"),
        Lang.T("MachineProfile.464PlusEnglish"), Lang.T("MachineProfile.464PlusFrench"), Lang.T("MachineProfile.464PlusSpanish"),
        Lang.T("MachineProfile.6128PlusEnglish"), Lang.T("MachineProfile.6128PlusFrench"), Lang.T("MachineProfile.6128PlusSpanish"),
    };

    public static readonly string[] Brands = ["Amstrad", "Orion", "Schneider", "Awa", "Solavox", "Saisho", "Triumph", "Isp"];

    /// <summary>Name shown in the menus (file name without extension for a .ini profile).</summary>
    public string Name { get; set; } = "CPC 6128 FR";
    /// <summary>Full path of the .ini file (null for a built-in profile).</summary>
    public string FilePath { get; set; }

    public int Device { get; set; } = Native.CPC_MODEL_6128_FR;
    public string Brand { get; set; } = "Amstrad";
    public int CRTCType { get; set; }
    public bool FloppyDrive { get; set; } = true;
    public bool FastFDC { get; set; }
    public bool Memory64k { get; set; } = true;
    public bool Memory256k { get; set; }
    public bool SiliconDisc256k { get; set; }
    public bool Memory4M { get; set; }
    /// <summary>Multiface 2 connected (red STOP button).</summary>
    public bool Multiface2 { get; set; }
    /// <summary>ROM of the Multiface 2: empty or "Default Multiface Two" = ROM built into the emulator.</summary>
    public string Multiface2ROM { get; set; } = "";
    /// <summary>Rewind: seconds kept (0: no rewind; CpcMachine.Rewind.cs).</summary>
    public int RewindSeconds { get; set; } = DefaultRewindSeconds;
    public const int DefaultRewindSeconds = 300, MaxRewindSeconds = 3600;
    /// <summary>Keys of the PC (names of Avalonia.Input.PhysicalKey): go back (held), forward again (held), pause / play.</summary>
    public string RewindKey { get; set; } = DefaultRewindKey;
    public string ForwardKey { get; set; } = DefaultForwardKey;
    public string PauseKey { get; set; } = DefaultPauseKey;
    public const string DefaultRewindKey = "PageUp", DefaultForwardKey = "PageDown", DefaultPauseKey = "Pause";

    /// <summary>Le Hacker / Hackit connected (red button: End key; CpcMachine.Hacker.cs).</summary>
    public bool Hacker { get; set; }
    /// <summary>ROM of Le Hacker (a file of the user: not built into the emulator).</summary>
    public string HackerROM { get; set; } = "";
    /// <summary>M4 Board (Duke): its ROM is put by the user in the upper ROMs (usually 6); its micro SD card is a folder of the PC.</summary>
    public bool M4Board { get; set; }
    /// <summary>Folder used as the micro SD card of the M4 Board: a name (in the folder of the settings) or a full path.</summary>
    public string M4Folder { get; set; } = DefaultM4Folder;
    /// <summary>Network card of the PC used by the network of the M4 Board (its id); empty: the one of the system.</summary>
    public string M4Network { get; set; } = "";
    /// <summary>USIfAC II (ikonsgr): its ROM is in the upper ROMs (usually 5); its USB key is a folder of the PC.</summary>
    public bool Usifac { get; set; }
    /// <summary>Folder used as the USB key of the USIfAC II: a name (in the folder of the settings) or a full path.</summary>
    public string UsifacFolder { get; set; } = DefaultUsifacFolder;
    /// <summary>Module of the serial port of the USIfAC II: none, WiFi (ESP8266), Bluetooth (HC-05).</summary>
    public UsifacModuleKind UsifacModule { get; set; }
    /// <summary>Its WiFi module: the id of a network card of the PC, "" (or "*") the network of the system.</summary>
    public string UsifacWifi { get; set; } = "";
    /// <summary>Its Bluetooth module: linked to a serial port of the PC ("COM3"), "host:port" or ":port" (TCP).</summary>
    public string UsifacBluetooth { get; set; } = "";
    /// <summary>Net4CPC (Ethernet board, W5100S): no ROM, its network is a network card of the PC.</summary>
    public bool Net4Cpc { get; set; }
    /// <summary>Network card of the PC used by the Net4CPC (its id); empty: the one of the system.</summary>
    public string Net4CpcNetwork { get; set; } = "";
    /// <summary>
    /// Cyboard: a Symbiface II without RAM nor ROM, with an Ethernet module: Compact Flash (IDE, &amp;FD06-&amp;FD0F),
    /// PS/2 mouse (&amp;FD10), clock (&amp;FD14-&amp;FD15), W5100S (&amp;FD20-&amp;FD23). Not with the X-Mass nor the Net4CPC (same ports).
    /// </summary>
    public bool Cyboard { get; set; }
    /// <summary>Image of the Compact Flash card of the Cyboard: a name (folder "Cyboard" of the settings) or a full path.</summary>
    public string CyboardCfFile { get; set; } = DefaultCyboardCfFile;
    /// <summary>Network card of the PC used by the Cyboard (its id); empty: the one of the system.</summary>
    public string CyboardNetwork { get; set; } = "";
    /// <summary>
    /// Symbiface II: IDE disk (&amp;FD06-&amp;FD0F, a folder of the PC), 512 Ko of RAM, 32 rewritable ROMs (&amp;DFxx,
    /// &amp;FD11, &amp;FD17), PS/2 mouse (&amp;FD10), clock (&amp;FD14-&amp;FD15). Not with the X-Mass, the Cyboard nor the X-Mem.
    /// </summary>
    public bool Symbiface2 { get; set; }
    /// <summary>Folder of the PC that is the disk of the Symbiface II: a name (in the folder of the settings) or a full path.</summary>
    public string Symbiface2Folder { get; set; } = DefaultSymbiface2Folder;
    /// <summary>Size of the disk of the Symbiface II, in MB.</summary>
    public int Symbiface2DiskMB { get; set; } = 512;
    /// <summary>File of the 32 ROMs of the Symbiface II (512 Ko): a name (folder "Symbiface II" of the settings) or a full path.</summary>
    public string Symbiface2RomFile { get; set; } = DefaultSymbiface2RomFile;
    /// <summary>ROMs of the Symbiface II seen by the CPC (bit n: ROM n), its switches and its jumper J2; -1: those that hold a ROM.</summary>
    public long Symbiface2RomSlots { get; set; } = -1;
    /// <summary>The ROM 7 of the CPC (AMSDOS) kept, even when the 7 of the Symbiface II is seen.</summary>
    public bool Symbiface2KeepAmsdos { get; set; } = true;
    /// <summary>
    /// RSF3 / Symbiface 3 (TMTlogic): its ARM on &amp;FD40-&amp;FD4F, 128 ROMs (&amp;DFxx), 2 MB of RAM, USB stick and SD card
    /// (two folders of the PC), USB mouse, clock, Wi-Fi; compatible with the Symbiface II. Not with the Symbiface II nor the X-Mem.
    /// </summary>
    public bool Rsf3 { get; set; }
    /// <summary>Folder of the PC that is the USB stick of the RSF3: a name (in the folder of the settings) or a full path.</summary>
    public string Rsf3UsbFolder { get; set; } = DefaultRsf3UsbFolder;
    /// <summary>Folder of the PC that is the SD card of the RSF3 (its ROM table CPC/ROMTABLE/BANKnnn).</summary>
    public string Rsf3SdFolder { get; set; } = DefaultRsf3SdFolder;
    /// <summary>Size of the USB stick of the RSF3 seen as a disk (functions 51-55), in MB.</summary>
    public int Rsf3UsbDiskMB { get; set; } = 512;
    /// <summary>The 2 MB of RAM of the RSF3 are on (the extended expansion; it replaces the other RAM options).</summary>
    public bool Rsf3Ram { get; set; } = true;
    /// <summary>The ROM 7 of the CPC (AMSDOS) kept, even when the RSF3 has a ROM 7.</summary>
    public bool Rsf3KeepAmsdos { get; set; } = true;
    /// <summary>The Wi-Fi of the RSF3 uses the network of the PC (off: the board is offline).</summary>
    public bool Rsf3Network { get; set; }
    /// <summary>Network card of the PC used by the Wi-Fi of the RSF3 (its id); empty: the one of the system.</summary>
    public string Rsf3NetworkCard { get; set; } = "";
    /// <summary>Techni-Musique speech synthesizer (TMPI).</summary>
    public bool TechniMusique { get; set; }
    /// <summary>PlayCity (two extra AY chips).</summary>
    public bool PlayCity { get; set; }
    /// <summary>Digiblaster (8 bits DAC on the printer port).</summary>
    public bool Digiblaster { get; set; }
    /// <summary>Speech synthesizer with the SP0256: dk'tronics or Amstrad SSA-1 (only one at a time).</summary>
    public SpeechSynthesizer Speech { get; set; }

    /// <summary>X-Mem: 512 Ko of flash (32 ROMs, all but the 7) + 512 Ko of RAM.</summary>
    public bool XMem { get; set; }
    /// <summary>Start on the X-Mem (lower ROM and ROM 0 taken from the flash).</summary>
    public bool XMemBoot { get; set; }
    /// <summary>Flash chip of the X-Mem: SST (true) or Winbond (false).</summary>
    public bool XMemSST { get; set; }
    /// <summary>File of the X-Mem flash: a name (folder "X-Mem" of the settings) or a full path.</summary>
    public string XMemFile { get; set; } = DefaultXMemFile;
    /// <summary>X-Mass: IDE interface with a disk of 128 or 512 Mo.</summary>
    public bool XMass { get; set; }
    /// <summary>Image of the X-Mass disk: a name (folder "X-Mass" of the settings) or a full path.</summary>
    public string XMassFile { get; set; } = DefaultXMassFile;
    /// <summary>Dobbertin HD20: hard disc of 21 MB (SASI, X-DDOS 2.10), its disc an image file.</summary>
    public bool Hd20 { get; set; }
    /// <summary>Image of the HD20 disc: a name (folder "HD20" of the settings) or a full path.</summary>
    public string Hd20File { get; set; } = DefaultHd20File;
    /// <summary>Albireo: USB interface, the USB key being a folder of the PC.</summary>
    public bool Albireo { get; set; }
    /// <summary>Folder shared with the Albireo: a name (in the folder of the settings) or a full path.</summary>
    public string SharedFolder { get; set; } = DefaultSharedFolder;

    public const string DefaultXMemFile = "New X-Mem.xmem";        // NewXMEMRomName
    public const string DefaultXMassFile = "New X-Mass.xmass";     // NewXMassFilename
    public const string DefaultHd20File = "HD20_01.IMG";
    public const string DefaultCyboardCfFile = "Compact Flash.img";
    public const string DefaultSharedFolder = "Share";             // DEFAULT_SHARED_DIRECTORY
    public const string DefaultM4Folder = "M4 SD";
    public const string DefaultUsifacFolder = "USIfAC USB";
    public const string DefaultSymbiface2Folder = "Symbiface II disk";
    public const string DefaultRsf3UsbFolder = "RSF3 USB";
    public const string DefaultRsf3SdFolder = "RSF3 SD";
    public const string DefaultSymbiface2RomFile = "Symbiface II ROMs.bin";

    /// <summary>Folder of the files of the X-Mem, X-Mass and Albireo given by a name only (the settings folder).</summary>
    public static string DataFolder { get; set; } = AppContext.BaseDirectory;

    /// <summary>Full path of a file of the X-Mem / X-Mass ("X-Mem", "X-Mass" subfolders, as Roms\X-Mem\ of the original).</summary>
    public static string ResolveData(string file, string subFolder)
    {
        if (string.IsNullOrWhiteSpace(file))
            return null;
        file = PathCase.Normalize(file.Trim());
        if (Path.IsPathRooted(file) && !PathCase.IsWindowsRooted(file))
            return file;
        if (PathCase.IsWindowsRooted(file))
            file = Path.GetFileName(file.Replace('\\', '/'));
        return Path.Combine(DataFolder, subFolder, file);
    }

    public string XMemPath => ResolveData(XMemFile, "X-Mem");
    public string XMassPath => ResolveData(XMassFile, "X-Mass");
    public string Hd20Path => ResolveData(Hd20File, "HD20");
    public string CyboardCfPath => ResolveData(CyboardCfFile, "Cyboard");
    public string SharedPath => ResolveData(SharedFolder, "");
    /// <summary>Full path of the micro SD card of the M4 Board.</summary>
    public string M4Path => ResolveData(M4Folder, "");
    /// <summary>Full path of the USB key of the USIfAC II.</summary>
    public string UsifacPath => ResolveData(UsifacFolder, "");
    /// <summary>Full path of the folder that is the disk of the Symbiface II.</summary>
    public string Symbiface2Path => ResolveData(Symbiface2Folder, "");
    /// <summary>Full path of the USB stick of the RSF3.</summary>
    public string Rsf3UsbPath => ResolveData(Rsf3UsbFolder, "");
    /// <summary>Full path of the SD card of the RSF3.</summary>
    public string Rsf3SdPath => ResolveData(Rsf3SdFolder, "");
    /// <summary>Full path of the file of the ROMs of the Symbiface II.</summary>
    public string Symbiface2RomPath => ResolveData(Symbiface2RomFile, "Symbiface II");

    /// <summary>The ROMs of the Symbiface II that hold a ROM (a background, foreground or extension ROM: type 0 to 2,
    /// bit 7 ignored, and not all bytes &amp;FF): bit n for the ROM n.</summary>
    public static uint Symbiface2RomsHeld(byte[] roms)
    {
        uint mask = 0;
        for (int i = 0; i < 32 && (i + 1) * Native.ROM_SIZE <= roms.Length; i++)
        {
            ReadOnlySpan<byte> rom = roms.AsSpan(i * Native.ROM_SIZE, Native.ROM_SIZE);
            if ((rom[0] & 0x7F) <= 2 && rom.ContainsAnyExcept((byte)0xFF) && rom.ContainsAnyExcept((byte)0))
                mask |= 1u << i;
        }
        return mask;
    }

    public string LowerROM { get; set; } = DefaultOS;
    public string[] UpperROMs { get; set; } = DefaultUpperROMs(true);
    public string CartridgeFilename { get; set; } = "None";
    string _deviceName;   // device name read from the .ini (may be a variant unknown here)

    public bool IsPlus => Device >= Native.PLUS_MODEL_464_UK;
    public bool Is464 => Device is Native.CPC_MODEL_464_UK or Native.CPC_MODEL_464_FR or Native.CPC_MODEL_464_SP;

    public static string[] DefaultUpperROMs(bool amsdos)
    {
        string[] r = Enumerable.Repeat(EmptyRom, Native.NB_UPPER_ROMS).ToArray();
        r[0] = DefaultBASIC;
        if (amsdos)
            r[7] = DefaultAMSDOS;
        return r;
    }

    public MachineProfile Clone()
    {
        MachineProfile p = (MachineProfile)MemberwiseClone();
        p.UpperROMs = (string[])UpperROMs.Clone();
        return p;
    }

    public override string ToString() => Name;

    /// <summary>Built-in profiles (the standard machines).</summary>
    public static IReadOnlyList<MachineProfile> BuiltIn { get; } = new[]
    {
        Make("CPC 464 UK", Native.CPC_MODEL_464_UK, false, false),
        Make("CPC 464 UK + DDI-1", Native.CPC_MODEL_464_UK, false, true),
        Make("CPC 664 UK", Native.CPC_MODEL_664_UK, false, true),
        Make("CPC 6128 UK", Native.CPC_MODEL_6128_UK, true, true),
        Make("CPC 6128 FR", Native.CPC_MODEL_6128_FR, true, true),
        MakePlus("464 Plus UK", Native.PLUS_MODEL_464_UK, false),
        MakePlus("6128 Plus UK", Native.PLUS_MODEL_6128_UK, true),
        MakePlus("6128 Plus FR", Native.PLUS_MODEL_6128_FR, true),
    };

    // Same as the "PLUS" profiles of Caprice Forever: CRTC 3 (ASIC), every ROM taken from the cartridge
    static MachineProfile MakePlus(string name, int device, bool disc) => new()
    {
        Name = name,
        Device = device,
        CRTCType = 3,
        Memory64k = disc,
        FloppyDrive = disc,
        LowerROM = EmptyRom,
        UpperROMs = Enumerable.Repeat(EmptyRom, Native.NB_UPPER_ROMS).ToArray(),
        CartridgeFilename = Cartridge.BuiltInFor(device),
    };

    static MachineProfile Make(string name, int device, bool mem64k, bool disc) => new()
    {
        Name = name,
        Device = device,
        Memory64k = mem64k,
        FloppyDrive = disc,
        UpperROMs = DefaultUpperROMs(disc),
    };

    // ------------------------------------------------------------------ .ini files
    public static MachineProfile Load(string path)
    {
        Dictionary<string, string> ini = ReadIni(path);
        MachineProfile p = new() { Name = Path.GetFileNameWithoutExtension(path), FilePath = path };
        string Get(string section, string key, string def) =>
            ini.TryGetValue(section + "/" + key, out string v) ? v : def;
        bool GetBool(string key, bool def) => Get("Emulator", key, def ? "1" : "0") == "1";

        string devName = Get("Emulator", "Device", "CPC_6128_UK");
        int dev = Array.IndexOf(DeviceNames, devName);
        if (dev < 0)
            dev = Array.FindIndex(DeviceNames, n => devName.StartsWith(n + "_", StringComparison.OrdinalIgnoreCase));
        p.Device = dev < 0 ? Native.CPC_MODEL_6128_UK : dev;
        p._deviceName = devName;
        p.Brand = Get("Emulator", "Brand", "Amstrad");
        p.CRTCType = int.TryParse(Get("Emulator", "CRTCType", "0"), out int crtc) ? Math.Clamp(crtc, 0, 4) : 0;
        p.FloppyDrive = GetBool("FloppyDrive", true);
        p.FastFDC = GetBool("FastFDC", false);
        p.Memory64k = GetBool("64kMemoryExtension", false);
        p.Memory256k = GetBool("256kMemoryExtension", false);
        p.SiliconDisc256k = GetBool("256kSiliconDisc", false);
        p.Memory4M = GetBool("4MMemoryExtension", false);
        p.Multiface2 = GetBool("Multiface2", false);
        p.Hacker = GetBool("Hacker", false);
        p.RewindSeconds = int.TryParse(Get("Rewind", "Seconds", DefaultRewindSeconds.ToString()), out int rw) ? Math.Clamp(rw, 0, MaxRewindSeconds) : DefaultRewindSeconds;
        p.RewindKey = Get("Rewind", "BackKey", DefaultRewindKey);
        p.ForwardKey = Get("Rewind", "ForwardKey", DefaultForwardKey);
        p.PauseKey = Get("Rewind", "PauseKey", DefaultPauseKey);
        p.HackerROM = Get("Roms", "HackerROM", "");
        p.M4Board = GetBool("M4Board", false);
        string m4 = Get("Storage", "M4Directory", "").Trim().TrimEnd('\\', '/');
        p.M4Folder = m4.Length == 0 ? DefaultM4Folder : m4;
        p.M4Network = Get("Network", "M4Interface", "");
        p.Usifac = GetBool("UsifacII", false);
        string usifac = Get("Storage", "UsifacDirectory", "").Trim().TrimEnd('\\', '/');
        p.UsifacFolder = usifac.Length == 0 ? DefaultUsifacFolder : usifac;
        p.UsifacWifi = Get("Network", "UsifacWifi", "");
        p.Net4Cpc = GetBool("Net4CPC", false);
        p.Net4CpcNetwork = Get("Network", "Net4CPCInterface", "");
        p.Cyboard = GetBool("Cyboard", false);
        p.CyboardNetwork = Get("Network", "CyboardInterface", "");
        p.Symbiface2 = GetBool("SymbifaceII", false);
        string sf2 = Get("Storage", "SymbifaceIIDirectory", "").Trim().TrimEnd('\\', '/');
        p.Symbiface2Folder = sf2.Length == 0 ? DefaultSymbiface2Folder : sf2;
        p.Symbiface2DiskMB = int.TryParse(Get("Storage", "SymbifaceIIDiskMB", "512"), out int sf2MB) ? Math.Clamp(sf2MB, 128, 32768) : 512;
        string sf2Rom = Get("Roms", "SymbifaceIIROMs", "").Trim();
        p.Symbiface2RomFile = sf2Rom.Length == 0 ? DefaultSymbiface2RomFile : sf2Rom;
        p.Symbiface2RomSlots = long.TryParse(Get("Roms", "SymbifaceIIROMSlots", "-1"), out long slots) ? slots : -1;
        p.Symbiface2KeepAmsdos = GetBool("SymbifaceIIKeepAMSDOS", true);
        p.Rsf3 = GetBool("RSF3", false);
        string rsf3Usb = Get("Storage", "RSF3USBDirectory", "").Trim().TrimEnd('\\', '/');
        p.Rsf3UsbFolder = rsf3Usb.Length == 0 ? DefaultRsf3UsbFolder : rsf3Usb;
        string rsf3Sd = Get("Storage", "RSF3SDDirectory", "").Trim().TrimEnd('\\', '/');
        p.Rsf3SdFolder = rsf3Sd.Length == 0 ? DefaultRsf3SdFolder : rsf3Sd;
        p.Rsf3UsbDiskMB = int.TryParse(Get("Storage", "RSF3USBDiskMB", "512"), out int rsf3MB) ? Math.Clamp(rsf3MB, 128, 32768) : 512;
        p.Rsf3Ram = GetBool("RSF3RAM", true);
        p.Rsf3KeepAmsdos = GetBool("RSF3KeepAMSDOS", true);
        p.Rsf3Network = GetBool("RSF3Network", false);
        p.Rsf3NetworkCard = Get("Network", "RSF3Interface", "");
        p.UsifacBluetooth = Get("Network", "UsifacBluetooth", "");
        string module = Get("Network", "UsifacModule", "");
        p.UsifacModule = Enum.TryParse(module, true, out UsifacModuleKind kind) ? kind
            : p.UsifacWifi.Length > 0 ? UsifacModuleKind.WiFi : UsifacModuleKind.None;   // 1.10: a card chosen = WiFi
        if (p.UsifacWifi == "*")
            p.UsifacWifi = "";
        p.TechniMusique = GetBool("TechniMusique", false);
        p.PlayCity = GetBool("PlayCity", false);
        p.Digiblaster = GetBool("Digiblaster", false);
        p.Speech = GetBool("SSA1", false) ? SpeechSynthesizer.Ssa1
            : GetBool("DKTronicsSpeech", false) ? SpeechSynthesizer.DkTronics : SpeechSynthesizer.None;
        string mf2 = Get("Roms", "Multiface2ROM", "");
        string mf2Dir = Get("Roms", "Multiface2Directory", "");
        p.Multiface2ROM = mf2.Length == 0 || mf2.Equals(DefaultMultiface2, StringComparison.OrdinalIgnoreCase)
            ? mf2 : (mf2Dir.Length == 0 || mf2Dir.EndsWith('\\') || mf2Dir.EndsWith('/') ? mf2Dir : mf2Dir + "\\") + mf2;
        // X-Mem, X-Mass, Albireo (the folders of the original, relative to its own folder, are kept when they are full paths)
        p.XMem = GetBool("XMEM", false);
        p.XMemBoot = GetBool("XMEMBoot", false);
        p.XMemSST = GetBool("XMEM_SST", false);
        p.XMass = GetBool("XMass", false);
        p.Albireo = GetBool("Albireo", false);
        p.Hd20 = GetBool("HD20", false);
        string Join(string dir, string file)
        {
            if (string.IsNullOrWhiteSpace(file))
                return null;
            string d = PathCase.Normalize(dir ?? "");
            return Path.IsPathRooted(d) && !PathCase.IsWindowsRooted(d) ? Path.Combine(d, PathCase.Normalize(file)) : file;
        }
        p.XMemFile = Join(Get("Roms", "XMEMDirectory", ""), Get("Roms", "XMemROM", DefaultXMemFile)) ?? DefaultXMemFile;
        p.XMassFile = Join(Get("Storage", "XMASSDirectory", ""), Get("Storage", "XMassFilename", DefaultXMassFile)) ?? DefaultXMassFile;
        p.Hd20File = Join(Get("Storage", "HD20Directory", ""), Get("Storage", "HD20Filename", DefaultHd20File)) ?? DefaultHd20File;
        p.CyboardCfFile = Join(Get("Storage", "CyboardDirectory", ""), Get("Storage", "CyboardFilename", DefaultCyboardCfFile)) ?? DefaultCyboardCfFile;
        string shared = Get("Storage", "SharedDirectory", "").Trim().TrimEnd('\\', '/');
        p.SharedFolder = shared.Length == 0 || shared.Equals("Share", StringComparison.OrdinalIgnoreCase) ? DefaultSharedFolder : shared;
        p.LowerROM = Get("Roms", "LowerROM", DefaultOS);
        p.CartridgeFilename = Get("Roms", "CartridgeFilename", "None");
        p.UpperROMs = new string[Native.NB_UPPER_ROMS];
        for (int i = 0; i < Native.NB_UPPER_ROMS; i++)
            p.UpperROMs[i] = Get("Roms", "UpperROM" + i, i == 0 ? DefaultBASIC : EmptyRom);
        return p;
    }

    public void Save(string path)
    {
        // keeps the keys of the original file that are not managed here (devices, directories...)
        List<string> lines = File.Exists(path) ? [.. File.ReadAllLines(path, Encoding.Latin1)] : [];
        void Set(string section, string key, string value)
        {
            int s = lines.FindIndex(l => l.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (s < 0)
            {
                if (lines.Count > 0 && lines[^1].Trim().Length > 0)
                    lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(key + "=" + value);
                return;
            }
            int end = lines.FindIndex(s + 1, l => l.TrimStart().StartsWith("["));
            if (end < 0)
                end = lines.Count;
            for (int i = s + 1; i < end; i++)
            {
                int eq = lines[i].IndexOf('=');
                if (eq > 0 && lines[i][..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = key + "=" + value;
                    return;
                }
            }
            int at = end;
            while (at > s + 1 && lines[at - 1].Trim().Length == 0)
                at--;
            lines.Insert(at, key + "=" + value);
        }
        string B(bool b) => b ? "1" : "0";
        if (!(_deviceName ?? "").StartsWith(DeviceNames[Device], StringComparison.OrdinalIgnoreCase))
            Set("Emulator", "Device", DeviceNames[Device]);
        Set("Emulator", "Brand", Brand);
        Set("Emulator", "CRTCType", CRTCType.ToString());
        Set("Emulator", "FloppyDrive", B(FloppyDrive));
        Set("Emulator", "FastFDC", B(FastFDC));
        Set("Emulator", "64kMemoryExtension", B(Memory64k));
        Set("Emulator", "256kMemoryExtension", B(Memory256k));
        Set("Emulator", "256kSiliconDisc", B(SiliconDisc256k));
        Set("Emulator", "4MMemoryExtension", B(Memory4M));
        Set("Emulator", "Multiface2", B(Multiface2));
        Set("Emulator", "Hacker", B(Hacker));
        Set("Rewind", "Seconds", RewindSeconds.ToString());
        Set("Rewind", "BackKey", RewindKey ?? "");
        Set("Rewind", "ForwardKey", ForwardKey ?? "");
        Set("Rewind", "PauseKey", PauseKey ?? "");
        Set("Roms", "HackerROM", HackerROM ?? "");
        Set("Emulator", "M4Board", B(M4Board));
        Set("Storage", "M4Directory", M4Folder ?? DefaultM4Folder);
        Set("Emulator", "UsifacII", B(Usifac));
        Set("Storage", "UsifacDirectory", UsifacFolder ?? DefaultUsifacFolder);
        Set("Network", "UsifacModule", UsifacModule.ToString());
        Set("Network", "UsifacWifi", UsifacWifi ?? "");
        Set("Network", "UsifacBluetooth", UsifacBluetooth ?? "");
        Set("Emulator", "Net4CPC", B(Net4Cpc));
        Set("Network", "Net4CPCInterface", Net4CpcNetwork ?? "");
        Set("Emulator", "Cyboard", B(Cyboard));
        Set("Network", "CyboardInterface", CyboardNetwork ?? "");
        Set("Emulator", "SymbifaceII", B(Symbiface2));
        Set("Storage", "SymbifaceIIDirectory", Symbiface2Folder ?? DefaultSymbiface2Folder);
        Set("Storage", "SymbifaceIIDiskMB", Symbiface2DiskMB.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Set("Roms", "SymbifaceIIROMs", Symbiface2RomFile ?? DefaultSymbiface2RomFile);
        Set("Roms", "SymbifaceIIROMSlots", Symbiface2RomSlots.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Set("Emulator", "SymbifaceIIKeepAMSDOS", B(Symbiface2KeepAmsdos));
        Set("Emulator", "RSF3", B(Rsf3));
        Set("Storage", "RSF3USBDirectory", Rsf3UsbFolder ?? DefaultRsf3UsbFolder);
        Set("Storage", "RSF3SDDirectory", Rsf3SdFolder ?? DefaultRsf3SdFolder);
        Set("Storage", "RSF3USBDiskMB", Rsf3UsbDiskMB.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Set("Emulator", "RSF3RAM", B(Rsf3Ram));
        Set("Emulator", "RSF3KeepAMSDOS", B(Rsf3KeepAmsdos));
        Set("Emulator", "RSF3Network", B(Rsf3Network));
        Set("Network", "RSF3Interface", Rsf3NetworkCard ?? "");
        Set("Network", "M4Interface", M4Network ?? "");
        Set("Emulator", "TechniMusique", B(TechniMusique));
        Set("Emulator", "PlayCity", B(PlayCity));
        Set("Emulator", "Digiblaster", B(Digiblaster));
        Set("Emulator", "DKTronicsSpeech", B(Speech == SpeechSynthesizer.DkTronics));
        Set("Emulator", "SSA1", B(Speech == SpeechSynthesizer.Ssa1));
        Set("Emulator", "XMEM", B(XMem));
        Set("Emulator", "XMEMBoot", B(XMemBoot));
        Set("Emulator", "XMEM_SST", B(XMemSST));
        Set("Emulator", "XMass", B(XMass));
        Set("Emulator", "Albireo", B(Albireo));
        Set("Emulator", "HD20", B(Hd20));
        void SetFile(string section, string dirKey, string fileKey, string value)
        {
            // like the original: folder and file name in two keys (a name alone: the folder of the original is kept)
            if (string.IsNullOrEmpty(value))
                return;
            int cut = value.LastIndexOfAny(['\\', '/']);
            if (cut >= 0)
                Set(section, dirKey, value[..(cut + 1)]);
            Set(section, fileKey, cut >= 0 ? value[(cut + 1)..] : value);
        }
        SetFile("Roms", "XMEMDirectory", "XMemROM", XMemFile);
        SetFile("Storage", "XMASSDirectory", "XMassFilename", XMassFile);
        SetFile("Storage", "HD20Directory", "HD20Filename", Hd20File);
        SetFile("Storage", "CyboardDirectory", "CyboardFilename", CyboardCfFile);
        Set("Storage", "SharedDirectory", SharedFolder.EndsWith('\\') || SharedFolder.EndsWith('/') ? SharedFolder
            : SharedFolder + (Path.IsPathRooted(SharedFolder) ? Path.DirectorySeparatorChar.ToString() : "\\"));
        if (!string.IsNullOrEmpty(Multiface2ROM) && !Multiface2ROM.Equals(DefaultMultiface2, StringComparison.OrdinalIgnoreCase))
        {
            // like the original: folder and file name in two keys
            int cut = Multiface2ROM.LastIndexOfAny(['\\', '/']);
            Set("Roms", "Multiface2Directory", cut >= 0 ? Multiface2ROM[..(cut + 1)] : "");
            Set("Roms", "Multiface2ROM", cut >= 0 ? Multiface2ROM[(cut + 1)..] : Multiface2ROM);
        }
        else
            Set("Roms", "Multiface2ROM", "");
        Set("Roms", "LowerROM", LowerROM);
        Set("Roms", "CartridgeFilename", CartridgeFilename);
        for (int i = 0; i < Native.NB_UPPER_ROMS; i++)
            Set("Roms", "UpperROM" + i, UpperROMs[i]);
        // CRLF like the files written by Caprice Forever under Windows
        File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", Encoding.Latin1);
        FilePath = path;
        Name = Path.GetFileNameWithoutExtension(path);
    }

    static Dictionary<string, string> ReadIni(string path)
    {
        Dictionary<string, string> d = new(StringComparer.OrdinalIgnoreCase);
        string section = "";
        foreach (string raw in File.ReadAllLines(path, Encoding.Latin1))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(";"))
                continue;
            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                section = line[1..^1].Trim();
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            d[section + "/" + line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return d;
    }

    // ------------------------------------------------------------------ ROMs
    /// <summary>Built-in ROM resource (TEmulator: TResourceStream "ROMCPC..."), OS + BASIC = 32 Ko.</summary>
    static string BuiltInSystemRom(int device) => device switch
    {
        Native.CPC_MODEL_464_FR => "ROMCPC464_FR",
        Native.CPC_MODEL_464_SP => "ROMCPC464_SP",
        Native.CPC_MODEL_664_UK or Native.CPC_MODEL_664_FR => "ROMCPC664_UK",
        Native.CPC_MODEL_6128_UK => "ROMCPC6128_UK",
        Native.CPC_MODEL_6128_FR => "ROMCPC6128_FR",
        Native.CPC_MODEL_6128_SP => "ROMCPC6128_SP",
        _ => "ROMCPC464_UK",
    };

    /// <summary>Reads a ROM built into the emulator (e.g. "ROMAMSDOS", "ROMSILICONDISK13").</summary>
    public static byte[] BuiltInRom(string name)
    {
        using Stream st = typeof(MachineProfile).Assembly.GetManifestResourceStream("Roms." + name + ".bin")
            ?? throw new FileNotFoundException(Lang.T("MachineProfile.InternalROMMissing") + name);
        byte[] data = new byte[st.Length];
        st.ReadExactly(data);
        return data;
    }

    /// <summary>Builds the engine settings: reads the ROMs. <paramref name="warnings"/> lists the problems met.</summary>
    public CpcSettings CreateSettings(string romsDirectory, List<string> warnings)
    {
        byte[] sys;            // OS + BASIC (32 Ko)
        byte[] amsdos;
        byte[][] cartridge = null;
        CartridgeImage cartridgeImage = null;
        string cartridgePath = null;
        if (IsPlus)
        {
            // CPC+: the system ROMs are in the cartridge (TEmulator::LoadCartridge)
            if (Cartridge.IsBuiltIn(CartridgeFilename))
            {
                cartridgePath = CartridgeFilename.Trim();
                cartridge = Cartridge.ReadImage(Cartridge.ReadBuiltIn(cartridgePath), out cartridgeImage);
            }
            else
            {
                cartridgePath = Cartridge.Find(CartridgeFilename, romsDirectory);
                if (cartridgePath == null)
                {
                    // CPC_PLUS.CPR of the original if it is there, otherwise the built-in cartridge of the language
                    bool system = string.IsNullOrWhiteSpace(CartridgeFilename) || CartridgeFilename.Equals("None", StringComparison.OrdinalIgnoreCase)
                                  || Path.GetFileName(PathCase.Normalize(CartridgeFilename)).Equals(Cartridge.SystemCartridge, StringComparison.OrdinalIgnoreCase);
                    if (system)
                        cartridgePath = Cartridge.Find(Cartridge.SystemCartridge, romsDirectory);
                    if (cartridgePath == null)
                    {
                        string builtIn = Cartridge.BuiltInFor(Device);
                        if (!system)
                            warnings.Add(Lang.F("MachineProfile.CartridgeNotFoundUsed", CartridgeFilename, Cartridge.BuiltInLabel(builtIn)));
                        cartridgePath = builtIn;
                    }
                }
                cartridge = Cartridge.IsBuiltIn(cartridgePath)
                    ? Cartridge.ReadImage(Cartridge.ReadBuiltIn(cartridgePath), out cartridgeImage)
                    : Cartridge.ReadImage(MediaArchive.Read(cartridgePath), out cartridgeImage);
            }
            byte[] Page(int n) => n < cartridge.Length ? cartridge[n] : new byte[Native.ROM_SIZE];
            sys = new byte[2 * Native.ROM_SIZE];
            Page(0).CopyTo(sys, 0);
            Page(1).CopyTo(sys, Native.ROM_SIZE);
            amsdos = Page(3);
        }
        else
        {
            sys = BuiltInRom(BuiltInSystemRom(Device));
            amsdos = BuiltInRom("ROMAMSDOS");
        }
        CpcSettings s = new()
        {
            CPCDevice = Device,
            CPCBrand = Math.Max(0, Array.FindIndex(Brands, b => b.Equals(Brand, StringComparison.OrdinalIgnoreCase))),
            CRTCType = CRTCType,
            UseFloppyDrive = FloppyDrive,
            UseFastFDC = FastFDC,
            Use64kMemoryExtension = Memory64k,
            Use256kMemoryExtension = Memory256k,
            Use256kSiliconDisc = SiliconDisc256k,
            Use4MMemoryExtension = Memory4M,
            CartridgePages = cartridge,
            CartridgeImage = cartridgeImage,
            CartridgePath = cartridgePath,
            UseTechniMusique = TechniMusique,
            UsePlayCity = PlayCity,
            UseDigiblaster = Digiblaster,
            Speech = Speech,
        };
        if (Multiface2)
        {
            // TEmulator: built-in ROM "ROMMultiface2" unless another file is chosen
            if (string.IsNullOrWhiteSpace(Multiface2ROM) || Multiface2ROM.Equals(DefaultMultiface2, StringComparison.OrdinalIgnoreCase))
                s.Multiface2ROM = BuiltInRom("ROMMULTIFACE2");
            else
            {
                try
                {
                    s.Multiface2ROM = ReadMultiface2Rom(romsDirectory, Multiface2ROM);
                }
                catch (FileNotFoundException)
                {
                    warnings.Add(Lang.F("MachineProfile.Multiface2ROMNotFoundBuiltROMUsed", Multiface2ROM));
                    s.Multiface2ROM = BuiltInRom("ROMMULTIFACE2");
                }
            }
        }
        // Le Hacker: its ROM, given by the user
        if (Hacker)
        {
            if (string.IsNullOrWhiteSpace(HackerROM) || HackerROM.Trim() == EmptyRom)
                warnings.Add(Lang.T("MachineProfile.HackerNoROM"));
            else
            {
                try
                {
                    s.HackerROM = ReadRom(romsDirectory, HackerROM.Trim());
                }
                catch (FileNotFoundException)
                {
                    warnings.Add(Lang.F("MachineProfile.HackerROMNotFound", HackerROM));
                }
            }
        }
        // X-Mem: its flash file (TEmulator: no file = no X-Mem)
        if (XMem)
        {
            string path = XMemPath;
            try
            {
                byte[] data = File.ReadAllBytes(path);
                if (data.Length != Native.XMEM_ROM_SIZE)
                    throw new InvalidDataException(Lang.F("MachineProfile.SizeBytesInstead512KB", data.Length));
                s.XMemRom = data;
                s.XMemPath = path;
                s.XMemSST = XMemSST;
                s.XMemBoot = XMemBoot;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add(Lang.F("MachineProfile.XMemDisabledFile", path, (ex is FileNotFoundException or DirectoryNotFoundException ? Lang.T("MachineProfile.NotFoundCreateButtonMachineSettings") : ex.Message)));
            }
        }
        // X-Mass: its disk image (not with the Cyboard: its Compact Flash is on the same ports)
        if (XMass && Cyboard)
            warnings.Add(Lang.T("MachineProfile.XMassDisabledCyboard"));
        else if (XMass)
        {
            string path = XMassPath;
            if (File.Exists(path))
                s.XMassPath = path;
            else
                warnings.Add(Lang.F("MachineProfile.XMassDisabledImageNotFoundCreate", path));
        }
        // M4 Board: its micro SD card (made if needed)
        if (M4Board)
        {
            string path = M4Path;
            try
            {
                Directory.CreateDirectory(path);
                s.M4Folder = path;
                s.M4Network = string.IsNullOrWhiteSpace(M4Network) ? null : M4Network;
            }
            catch (Exception ex)
            {
                warnings.Add(Lang.F("MachineProfile.M4DisabledFolder", path, ex.Message));
            }
        }
        // Net4CPC: its network card (not with the Cyboard: its W5100S is on the same ports)
        if (Net4Cpc && Cyboard)
            warnings.Add(Lang.T("MachineProfile.Net4CpcDisabledCyboard"));
        else if (Net4Cpc)
            s.Net4Cpc = Net4CpcNetwork ?? "";
        // Cyboard: the IDE of the X-Mass for its Compact Flash, the W5100S of the Net4CPC, the clock and the mouse of the Symbiface II
        if (Cyboard)
        {
            s.Cyboard = true;
            s.Net4Cpc = CyboardNetwork ?? "";
            string path = CyboardCfPath;
            if (File.Exists(path))
                s.XMassPath = path;
            else
                warnings.Add(Lang.F("MachineProfile.CyboardNoCard", path));
        }
        // Symbiface II: its disk (a folder of the PC, made if needed), its ROMs (file made if needed), its RAM; not with
        // the X-Mass nor the Cyboard (the same IDE ports) nor the X-Mem (RAM and ROMs on the same numbers)
        if (Symbiface2 && (s.XMassPath != null || Cyboard))
            warnings.Add(Lang.T("MachineProfile.Symbiface2DisabledIde"));
        else if (Symbiface2 && s.XMemRom != null)
            warnings.Add(Lang.T("MachineProfile.Symbiface2DisabledXMem"));
        else if (Symbiface2)
        {
            string path = Symbiface2Path;
            try
            {
                Directory.CreateDirectory(path);
                s.Symbiface2Folder = path;
                // the sizes of the disks of the X-Mass (DOM of 128 or 512 MB: their geometry), else whole cylinders of 16 heads and 63 sectors
                int mb = Math.Clamp(Symbiface2DiskMB, 128, 32768);
                s.Symbiface2DiskSize = mb == 128 ? XMassImage.Size128 : mb == 512 ? XMassImage.Size512 : (long)mb * 1024 * 1024 / (16 * 63 * 512) * (16 * 63 * 512);
                s.Use256kMemoryExtension = true;          // its 512 Ko: the standard expansion, C0 to FF
                s.Use256kSiliconDisc = true;
                s.Use64kMemoryExtension = false;
                s.Use4MMemoryExtension = false;
                s.Symbiface2KeepAmsdos = Symbiface2KeepAmsdos;
                string romPath = Symbiface2RomPath;
                s.Symbiface2RomPath = romPath;
                byte[] roms = new byte[32 * Native.ROM_SIZE];
                Array.Fill(roms, (byte)0xFF);
                if (File.Exists(romPath))
                {
                    byte[] data = File.ReadAllBytes(romPath);
                    data.AsSpan(0, Math.Min(data.Length, roms.Length)).CopyTo(roms);
                }
                s.Symbiface2Roms = roms;
                s.Symbiface2RomSlots = Symbiface2RomSlots >= 0 ? (uint)Symbiface2RomSlots : Symbiface2RomsHeld(roms);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warnings.Add(Lang.F("MachineProfile.Symbiface2DisabledFolder", path, ex.Message));
                s.Symbiface2Folder = null;
            }
        }
        // RSF3: its USB stick and SD card (folders made if needed), its RAM; not with the Symbiface II (the same ports of
        // compatibility) nor the X-Mem (the same ROM numbers)
        if (Rsf3 && s.Symbiface2Folder != null)
            warnings.Add(Lang.T("MachineProfile.Rsf3DisabledSymbiface2"));
        else if (Rsf3 && s.XMemRom != null)
            warnings.Add(Lang.T("MachineProfile.Rsf3DisabledXMem"));
        else if (Rsf3)
        {
            string usb = Rsf3UsbPath, sd = Rsf3SdPath;
            try
            {
                Directory.CreateDirectory(usb);
                Directory.CreateDirectory(sd);
                s.Rsf3UsbFolder = usb;
                s.Rsf3SdFolder = sd;
                int mb = Math.Clamp(Rsf3UsbDiskMB, 128, 32768);
                s.Rsf3UsbDiskSize = mb == 128 ? XMassImage.Size128 : mb == 512 ? XMassImage.Size512 : (long)mb * 1024 * 1024 / (16 * 63 * 512) * (16 * 63 * 512);
                s.Rsf3Ram = Rsf3Ram;
                s.Rsf3KeepAmsdos = Rsf3KeepAmsdos;
                s.Rsf3Network = Rsf3Network;
                s.Rsf3NetworkCard = string.IsNullOrWhiteSpace(Rsf3NetworkCard) ? null : Rsf3NetworkCard;
                if (Rsf3Ram)
                {
                    // its 2 MB: the extended expansion (the blocks of 512 KB of port &78xx-&7Fxx), in place of the other RAM
                    s.Use4MMemoryExtension = true;
                    s.Use64kMemoryExtension = false;
                    s.Use256kMemoryExtension = false;
                    s.Use256kSiliconDisc = false;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warnings.Add(Lang.F("MachineProfile.Rsf3DisabledFolder", usb + ", " + sd, ex.Message));
                s.Rsf3UsbFolder = null;
            }
        }
        // USIfAC II: its USB key (made if needed)
        if (Usifac)
        {
            string path = UsifacPath;
            try
            {
                Directory.CreateDirectory(path);
                s.UsifacFolder = path;
                if (UsifacModule == UsifacModuleKind.WiFi)
                    s.UsifacWifi = UsifacWifi == "*" ? "" : UsifacWifi ?? "";
                else if (UsifacModule == UsifacModuleKind.Bluetooth && !string.IsNullOrWhiteSpace(UsifacBluetooth))
                    s.UsifacBluetooth = UsifacBluetooth.Trim();
            }
            catch (Exception ex)
            {
                warnings.Add(Lang.F("MachineProfile.UsifacDisabledFolder", path, ex.Message));
            }
        }
        // Dobbertin HD20: its image (it must be there); with a Symbiface 3 and no HD20 chosen, HD20\HD20_01.IMG of its
        // USB stick (the HD20 mode of the board)
        if (Hd20)
        {
            string path = Hd20Path;
            if (File.Exists(path))
                s.Hd20Path = path;
            else
                warnings.Add(Lang.F("MachineProfile.Hd20DisabledImage", path));
        }
        else if (s.Rsf3UsbFolder != null)
            s.Hd20Path = CpcMachine.Rsf3Hd20Image(s.Rsf3UsbFolder);
        // Albireo: the shared folder (made if needed)
        if (Albireo)
        {
            string path = SharedPath;
            try
            {
                Directory.CreateDirectory(path);
                s.AlbireoFolder = path;
            }
            catch (Exception ex)
            {
                warnings.Add(Lang.F("MachineProfile.AlbireoDisabledSharedFolder", path, ex.Message));
            }
        }
        s.LowerROM = sys.AsSpan(0, Native.ROM_SIZE).ToArray();
        if (LowerROM != DefaultOS && !string.IsNullOrEmpty(LowerROM) && LowerROM != EmptyRom)
        {
            try
            {
                s.LowerROM = ReadRom(romsDirectory, LowerROM);
            }
            catch (FileNotFoundException)
            {
                warnings.Add(Lang.T("MachineProfile.LowerROMNotFound") + LowerROM + Lang.T("MachineProfile.OriginalROMUsed"));
            }
        }
        s.UpperROMs = new byte[Native.NB_UPPER_ROMS][];
        for (int i = 0; i < Native.NB_UPPER_ROMS; i++)
        {
            string r = UpperROMs[i]?.Trim();
            if (string.IsNullOrEmpty(r) || r == EmptyRom)
                continue;
            if (r == DefaultBASIC)
                s.UpperROMs[i] = sys.AsSpan(Native.ROM_SIZE, Native.ROM_SIZE).ToArray();
            else if (r == DefaultAMSDOS)
                s.UpperROMs[i] = amsdos;
            else if (r == DefaultBlankRom)
                s.UpperROMs[i] = BlankRom();
            else if (r == DefaultSiliconDisc)
                s.UpperROMs[i] = BuiltInRom("ROMSILICONDISK13");
            else if (r.Equals(DefaultDkSpeech, StringComparison.OrdinalIgnoreCase))
                s.UpperROMs[i] = BuiltInRom("ROMDKSPEECH");
            else if (r.Equals(DefaultM4, StringComparison.OrdinalIgnoreCase))
                s.UpperROMs[i] = BuiltInRom("ROMM4");
            else if (r.Equals(DefaultParaDOS, StringComparison.OrdinalIgnoreCase))
                s.UpperROMs[i] = BuiltInRom("ROMPARADOS12");
            else if (r.Equals(DefaultUsifac, StringComparison.OrdinalIgnoreCase))
                s.UpperROMs[i] = BuiltInRom("ROMUSIFAC2");
            else if (r.StartsWith("Default", StringComparison.OrdinalIgnoreCase))
                warnings.Add(Lang.F("MachineProfile.ROMNotAvailableThisVersionIgnored", i, r));
            else
            {
                try
                {
                    s.UpperROMs[i] = ReadRom(romsDirectory, r);
                }
                catch (FileNotFoundException)
                {
                    warnings.Add(Lang.F("MachineProfile.ROMNotFound", i, r));
                }
            }
        }
        // ROM 0 is always mapped (BASIC by default)
        s.UpperROMs[0] ??= sys.AsSpan(Native.ROM_SIZE, Native.ROM_SIZE).ToArray();
        // M4 Board: its ROM is not built in, the user puts it in the list
        if (s.M4Folder != null && !s.UpperROMs.Any(r => r != null && CpcMachine.IsM4Rom(r)))
            warnings.Add(Lang.T("MachineProfile.M4NoRom"));
        if (s.UsifacFolder != null && !s.UpperROMs.Any(r => r != null && UsifacBoard.IsUsifacRom(r)))
            warnings.Add(Lang.T("MachineProfile.UsifacNoRom"));
        return s;
    }

    static byte[] ReadMultiface2Rom(string romsDirectory, string name)
    {
        string path = PathCase.FindFile(null, name);
        if (path == null && romsDirectory != null)
        {
            // "Roms\Multiface 2\file" of the .ini profiles is relative to the Caprice Forever folder
            DirectoryInfo parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(romsDirectory));
            string rel = PathCase.Normalize(name);
            foreach (string dir in new[] { parent?.FullName, romsDirectory })
            {
                if (dir == null)
                    continue;
                path = FindFile(dir, rel) ?? FindFile(dir, Path.GetFileName(rel));
                if (path != null)
                    break;
            }
        }
        if (path == null)
            throw new FileNotFoundException(name);
        byte[] data = File.ReadAllBytes(path);
        if (data.Length < Native.MULTIFACE2_ROM_SIZE)
            Array.Resize(ref data, Native.MULTIFACE2_ROM_SIZE);
        return data;
    }

    public static byte[] ReadRom(string dir, string name)
    {
        string path = FindFile(dir, name);
        // a whole path of Windows (C:\...) or a folder that is not there: the file alone, in the ROMs folder
        if (path == null && (PathCase.IsWindowsRooted(name) || Path.IsPathRooted(PathCase.Normalize(name))))
            path = FindFile(dir, Path.GetFileName(PathCase.Normalize(name)));
        if (path == null)
            throw new FileNotFoundException(Lang.T("MachineProfile.ROMNotFound2") + name, name);
        byte[] data = File.ReadAllBytes(path);
        // AMSDOS header (128 bytes) in front of some ROM files
        if (data.Length == Native.ROM_SIZE + 128)
            data = data.AsSpan(128).ToArray();
        if (data.Length < Native.ROM_SIZE)
            Array.Resize(ref data, Native.ROM_SIZE);
        return data;
    }

    static string FindFile(string dir, string name) => PathCase.FindFile(dir, name);
}
