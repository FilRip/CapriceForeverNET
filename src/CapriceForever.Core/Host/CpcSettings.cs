namespace CapriceForever.Core.Host;

/// <summary>Machine configuration (subset of TSettings used by the engine).</summary>
public sealed class CpcSettings
{
    public int CPCDevice = Native.CPC_MODEL_6128_UK;
    public int CPCBrand = 0;            // 0 = Amstrad
    public int CRTCType = 0;
    public bool UseFloppyDrive = true;
    public bool UseFastFDC = false;
    public bool Use64kMemoryExtension = false;
    public bool Use256kMemoryExtension = false;
    public bool Use256kSiliconDisc = false;
    public bool Use4MMemoryExtension = false;
    public bool ColorMonitor = true;
    public int ScreenIntensity = 10;
    public bool ShowBrightSYNC = false;
    public int VHoldAdjust = 0;
    public bool AudioSpeakerStereo = true;
    public bool AudioSpeaker16Bits = true;
    public int AudioSpeakerFreq = (int)Native.SND_FREQ;

    /// <summary>Lower ROM (OS), 16 Ko.</summary>
    public byte[] LowerROM;
    /// <summary>Upper ROM 0 (BASIC), 16 Ko.</summary>
    public byte[] BasicROM;
    /// <summary>Upper ROM 7 (AMSDOS), 16 Ko, or null.</summary>
    public byte[] AmsdosROM;
    /// <summary>The 32 upper ROMs (null = empty slot). When null, BasicROM and AmsdosROM are used.</summary>
    public byte[][] UpperROMs;
    /// <summary>16 Ko pages of the cartridge (CPC+ only). Page 0 = lower ROM, 1 = BASIC, 3 = AMSDOS.</summary>
    public byte[][] CartridgePages;
    /// <summary>A cartridge of more than 512 KB or that switches its content (XPR, CRO, extended CPR): its blocks or groups.</summary>
    public CartridgeImage CartridgeImage;
    /// <summary>Path of the cartridge file (information, snapshots).</summary>
    public string CartridgePath;
    /// <summary>ROM of the Multiface 2 (8 Ko); null = no Multiface 2.</summary>
    public byte[] Multiface2ROM;
    /// <summary>ROM of Le Hacker / Hackit (16 Ko, foreground); null = no Hacker (CpcMachine.Hacker.cs).</summary>
    public byte[] HackerROM;
    /// <summary>Techni-Musique speech synthesizer (TMPI, MEA 8000).</summary>
    public bool UseTechniMusique;
    /// <summary>PlayCity (two more AY sound chips, stereo).</summary>
    public bool UsePlayCity;
    /// <summary>Digiblaster (8 bits DAC on the printer port).</summary>
    public bool UseDigiblaster;
    /// <summary>Speech synthesizer with the SP0256 chip: dk'tronics or Amstrad SSA-1 (one at a time).</summary>
    public SpeechSynthesizer Speech;

    /// <summary>X-Mem: content of its flash (512 Ko, 32 ROMs of 16 Ko); null = no X-Mem. Its RAM (512 Ko) comes with it.</summary>
    public byte[] XMemRom;
    /// <summary>File of the X-Mem flash, written again when the CPC changes the flash.</summary>
    public string XMemPath;
    /// <summary>Flash chip of the X-Mem: SST (true) or Winbond (false), which are programmed differently.</summary>
    public bool XMemSST;
    /// <summary>Start on the X-Mem: lower ROM = page 7 of the flash, ROM 0 = page 0.</summary>
    public bool XMemBoot;
    /// <summary>X-Mass (IDE interface): image file of its disk; null = no X-Mass.</summary>
    public string XMassPath;
    /// <summary>Dobbertin HD20 (SASI at &amp;FBE0-&amp;FBE4): image file of its disc; null = no HD20.</summary>
    public string Hd20Path;
    /// <summary>Albireo (USB, CH376): folder of the PC seen as the USB key; null = no Albireo.</summary>
    public string AlbireoFolder;
    /// <summary>M4 Board (its ROM given in the upper ROMs): folder of the PC seen as its micro SD card; null = no M4 Board.</summary>
    public string M4Folder;
    /// <summary>USIfAC II (its ROM given in the upper ROMs): folder of the PC seen as its USB key; null = no USIfAC II.</summary>
    public string UsifacFolder;
    /// <summary>USIfAC II: its WiFi module (ESP8266) is the network card of this id ("": that of the system); null = none.</summary>
    public string UsifacWifi;
    /// <summary>USIfAC II: its Bluetooth module (HC-05) linked to "COM3", "host:port" or ":port"; null = none (not with the WiFi).</summary>
    public string UsifacBluetooth;
    /// <summary>M4 Board: id of the network card of the PC used by its network; null = the one of the system.</summary>
    public string M4Network;
    /// <summary>Net4CPC (W5100S at &amp;FD20-&amp;FD23): id of the network card of the PC used ("": that of the system); null = no Net4CPC.</summary>
    public string Net4Cpc;
    /// <summary>
    /// Cyboard (a Symbiface II with a network): its clock (&amp;FD14-&amp;FD15) always there, its mouse (&amp;FD10) the PS/2
    /// mouse; its Compact Flash is the IDE of the X-Mass (XMassPath), its W5100S the one of the Net4CPC (Net4Cpc).
    /// </summary>
    public bool Cyboard;
    /// <summary>Symbiface II: folder of the PC seen as its IDE disk (a FAT32 volume); null = no Symbiface II.</summary>
    public string Symbiface2Folder;
    /// <summary>Symbiface II: size of its disk, in bytes.</summary>
    public long Symbiface2DiskSize = 512L * 1024 * 1024;
    /// <summary>Symbiface II: its 32 rewritable ROMs (512 Ko).</summary>
    public byte[] Symbiface2Roms;
    /// <summary>Symbiface II: file of its ROMs, written again when the CPC changes them.</summary>
    public string Symbiface2RomPath;
    /// <summary>Symbiface II: the ROMs seen by the CPC (bit n: ROM n; its switches 0-7 and its jumper J2 for 8-31).</summary>
    public uint Symbiface2RomSlots;
    /// <summary>Symbiface II: the ROM 7 is left to the CPC (AMSDOS), even when the 7 of the board is seen.</summary>
    public bool Symbiface2KeepAmsdos = true;
    /// <summary>RSF3: folder of the PC that is its USB stick; null = no RSF3.</summary>
    public string Rsf3UsbFolder;
    /// <summary>RSF3: folder of the PC that is its SD card (its ROM table CPC/ROMTABLE).</summary>
    public string Rsf3SdFolder;
    /// <summary>RSF3: size of its USB stick seen as a disk, in bytes.</summary>
    public long Rsf3UsbDiskSize = 512L * 1024 * 1024;
    /// <summary>RSF3: its 2 MB of RAM are on.</summary>
    public bool Rsf3Ram = true;
    /// <summary>RSF3: the ROM 7 is left to the CPC (AMSDOS).</summary>
    public bool Rsf3KeepAmsdos = true;
    /// <summary>RSF3: its Wi-Fi may use the network of the PC.</summary>
    public bool Rsf3Network;
    /// <summary>RSF3: network card of the PC used by its Wi-Fi (its id); null: the one of the system.</summary>
    public string Rsf3NetworkCard;
}
