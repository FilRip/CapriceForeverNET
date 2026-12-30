// CapriceForever.Core - Hosting of the emulation engine.
// Port of the engine related parts of Windows/TEmulator.cpp (Start, ApplySettings,
// ApplyROMMapping, Reset, Execute). Copyright (C) Frédéric Coste - .NET port, GPL v3.
using System;
using System.Runtime.InteropServices;
using System.IO;

namespace CapriceForever.Core.Host;

/// <summary>Receives 16 bits signed stereo samples (L/R interleaved).</summary>
public delegate void AudioHandler(ReadOnlySpan<short> samples);

/// <summary>
/// One emulated Amstrad CPC. Owns the engine "context" (one unmanaged memory block,
/// exactly like the original code) and the 32 bits per pixel screen buffer.
/// </summary>
public sealed unsafe partial class CpcMachine : IDisposable
{
    public const int ScreenWidth = Native.CPC_SCR_WIDTH;
    public const int ScreenHeight = Native.CPC_SCR_HEIGHT;

    readonly CpcSettings _settings;
    byte* _context;
    uint* _screen;
    colours_rgb_entry* _palette;
    tContextResources* _resources;

    public tNativeCPC* NativeCPC { get; private set; }
    public uint* ScreenBits => _screen;
    public int ScreenBytesRow => ScreenWidth * 4;
    public long FrameCount { get; private set; }

    public CpcMachine(CpcSettings settings)
    {
        _settings = settings;
        _context = (byte*)Rt.Malloc((nuint)Native.SIZETAB_CONTEXT);
        _screen = (uint*)Rt.Malloc((nuint)(ScreenWidth * ScreenHeight * 4));
        _palette = Rt.Alloc<colours_rgb_entry>(Native.COLOURS_NBELEMENT);

        _resources = (tContextResources*)(_context + Native.CONTEXT_OFFSET_RESOURCES);
        _resources->BmpOffScreenBits = _screen;
        _resources->BmpOffScreenBytesRow = (ushort)(ScreenWidth * 4);
        _resources->BmpOffScreenSizeInBytes = (uint)(ScreenWidth * ScreenHeight);
        _resources->BmpBitsPerPixel = 32;
    }

    static void* MemNew(uint size) => Rt.Malloc(size);
    static void MemDelete(void* p) => Rt.Free(p);

    void ApplySettings()
    {
        tNativeCPC* cpc = NativeCPC;
        cpc->ScreenType = (byte)(_settings.ColorMonitor ? 0 : 1);
        cpc->ScreenIntensity = (byte)_settings.ScreenIntensity;
        cpc->NightModeActive = 0;
        cpc->ShowBrightSYNC = (byte)(_settings.ShowBrightSYNC ? 1 : 0);
        cpc->SoundVolume = 100;
        cpc->SpeakerStereo = (byte)(_settings.AudioSpeakerStereo ? 1 : 0);
        cpc->Speaker16Bits = (byte)(_settings.AudioSpeaker16Bits ? 1 : 0);
        cpc->SpeakerFreq = (ushort)_settings.AudioSpeakerFreq;
        cpc->PlayCityInvert = 1;            // DEFAULT_PLAYCITY_INVERT
        cpc->PlayCityStereo = 1;
        cpc->PlayCity16Bits = 1;
        cpc->PlayCityFreq = (ushort)_settings.AudioSpeakerFreq;

        int[] brandJumpers = [Native.CPC_JUMPER_AMSTRAD, Native.CPC_JUMPER_ORION, Native.CPC_JUMPER_SCHNEIDER, Native.CPC_JUMPER_AWA,
            Native.CPC_JUMPER_SOLAVOX, Native.CPC_JUMPER_SAISHO, Native.CPC_JUMPER_TRIUMPH, Native.CPC_JUMPER_ISP];
        cpc->jumpers = (byte)(Native.CPC_JUMPER_50HZ |
            (_settings.CPCBrand >= 0 && _settings.CPCBrand < brandJumpers.Length ? brandJumpers[_settings.CPCBrand] : Native.CPC_JUMPER_AMSTRAD));
        cpc->CPCModel = (byte)_settings.CPCDevice;
        cpc->Use64kMemoryExtension = (byte)(_settings.Use64kMemoryExtension ? 1 : 0);
        cpc->Use256kMemoryExtension = (byte)(_settings.Use256kMemoryExtension ? 1 : 0);
        cpc->Use256kSiliconDisc = (byte)(_settings.Use256kSiliconDisc ? 1 : 0);
        cpc->Use4MMemoryExtension = (byte)(_settings.Use4MMemoryExtension ? 1 : 0);
        cpc->UseXMEM = (byte)(_settings.XMemRom != null ? 1 : 0);
        cpc->UseXMass = (byte)(_settings.XMassPath != null || _settings.Symbiface2Folder != null ? 1 : 0);
        // the 2 MB of the RSF3: the extended expansion with 4 blocks of 512 KB (the blocks 4-7 are the blocks 0-3 again)
        Native.Ram4mBlockMask = _settings.Rsf3UsbFolder != null && _settings.Rsf3Ram ? 3 : 7;
        cpc->UseAlbireo = (byte)(_settings.AlbireoFolder != null ? 1 : 0);
    }

    /// <summary>TEmulator::Start</summary>
    public uint Start()
    {
        NativeCPC = (tNativeCPC*)(_context + Native.CONTEXT_OFFSET_NATIVECPC);
        tNativeCPC* cpc = NativeCPC;
        ApplySettings();

        cpc->contextP = _context;
        cpc->BmpOffScreenBits = _resources->BmpOffScreenBits;
        cpc->BmpOffScreenBytesRow = _resources->BmpOffScreenBytesRow;
        cpc->BmpOffScreenSizeInBytes = _resources->BmpOffScreenSizeInBytes;
        cpc->BitsPerPixel = _resources->BmpBitsPerPixel;
        cpc->WinPalettePtr = _palette;
        cpc->MemPtrNewPtr = &MemNew;
        cpc->MemPtrDeletePtr = &MemDelete;
        cpc->random = (uint)Random.Shared.Next();
        cpc->No64KRandom = 0;
        cpc->FDCCommandTable = Native.FDCCommandTable;
        cpc->DAATable = Native.DAATable;
        cpc->crtc_type = (uint)_settings.CRTCType;
        cpc->floppy_drive = (uint)(_settings.UseFloppyDrive ? 1 : 0);
        cpc->fast_fdc = (uint)(_settings.UseFastFDC ? 1 : 0);
        cpc->vhold_adjust = (uint)_settings.VHoldAdjust;
        SetupCartridge(cpc);

        // Keyboard: all keys released
        for (int i = 0; i < Native.NATIVECPC_KEYBOARD_MATRIX_NBLINES; i++)
            cpc->keyboard_matrix[i] = 0xFF;
        KeyboardMap = _settings.CPCDevice switch
        {
            Native.CPC_MODEL_464_FR or Native.CPC_MODEL_6128_FR or Native.PLUS_MODEL_464_FR or Native.PLUS_MODEL_6128_FR => Native.cpc_kbd_fr,
            Native.CPC_MODEL_464_SP or Native.CPC_MODEL_6128_SP or Native.PLUS_MODEL_464_SP or Native.PLUS_MODEL_6128_SP => Native.cpc_kbd_sp,
            _ => Native.cpc_kbd_uk,
        };

        uint err = Native.Engine_CPCStart(cpc);
        if (err != 0)
            return err;

        SetupXMem(cpc);
        ApplyROMMapping();
        SetupSymbiface2(cpc);
        SetupPeripherals(cpc);
        SetupXMass(cpc);
        SetupAlbireo();
        SetupSpeech();
        SetupM4();
        SetupUsifac();
        SetupNet4Cpc();
        SetupHd20();
        UpdateSymbifacePorts();

        err = Reset();
        if (err != 0)
            return err;

        err = Native.Engine_CPCSetColor(cpc);
        if (err != 0)
            return err;

        err = Native.Engine_FirstCPCExecute(cpc);

        // Audio (speaker): 16 bits stereo at SND_FREQ Hz, one buffer per frame
        cpc->PSG->SndBufferSize = (uint)Native.SND_BUFFER_SIZE;
        cpc->PSG->FilledBufferSize = 0;
        return err & Native.EC_ERROR_MASK;
    }

    /// <summary>TEmulator::ApplyROMMapping (without cartridges and extended binaries).</summary>
    void ApplyROMMapping()
    {
        tNativeCPC* cpc = NativeCPC;
        byte* lower = _context + Native.CONTEXT_OFFSET_LOWERROM;
        byte* upper = _context + Native.CONTEXT_OFFSET_UPPERROM;
        byte* xmem = XMemFlash;
        bool boot = xmem != null && _settings.XMemBoot;
        // start on the X-Mem: the lower ROM is the page 7 of the flash
        cpc->pbROMlo = boot ? xmem + 7 * Native.ROM_SIZE : lower;
        Copy(_settings.LowerROM, lower);

        byte[][] roms = _settings.UpperROMs;
        if (roms == null)
        {
            roms = new byte[Native.NB_UPPER_ROMS][];
            roms[0] = _settings.BasicROM;
            roms[7] = _settings.AmsdosROM;
        }
        // ROM 0 (BASIC) is always mapped (TEmulator: memmap_ROM[0] = mUpperROMP); page 0 of the X-Mem when starting on it
        Copy(roms[0], upper);
        cpc->memmap_ROM[0] = boot ? xmem : upper;
        cpc->pbROMhi = cpc->pbExpansionROM = cpc->memmap_ROM[0];
        for (int i = 1; i < Native.NB_UPPER_ROMS; i++)
        {
            // X-Mem: every upper ROM but the 7 (AMSDOS) is the page of the flash of the same number
            if (xmem != null && i != 7)
            {
                cpc->memmap_ROM[i] = xmem + i * Native.ROM_SIZE;
                continue;
            }
            if (roms[i] == null)
            {
                cpc->memmap_ROM[i] = null;
                continue;
            }
            cpc->memmap_ROM[i] = upper + i * Native.ROM_SIZE;
            Copy(roms[i], cpc->memmap_ROM[i]);
        }
        // a CPC+: the lower ROM and the ROM 0 are the pages 0 and 1 of its cartridge themselves (not copies), and the
        // ROM 7 its page 3 when it is that AMSDOS, as on the hardware: a program that switches the content of its
        // cartridge (XPR, CRO) sees them change, its reads there are seen, and the bytes changed in the explorer of
        // the cartridge are those the Z80 reads
        if (_cartridgeImage != null && xmem == null)
        {
            cpc->pbROMlo = _cartridgeTable[0];
            cpc->memmap_ROM[0] = _cartridgeTable[1];
            cpc->pbROMhi = cpc->pbExpansionROM = cpc->memmap_ROM[0];
            if (cpc->CartridgePagesCount > 3 && roms[7] != null && roms[7].Length >= Native.ROM_SIZE
                && roms[7].AsSpan(0, Native.ROM_SIZE).SequenceEqual(new ReadOnlySpan<byte>(_cartridgeTable[3], Native.ROM_SIZE)))
                cpc->memmap_ROM[7] = _cartridgeTable[3];
        }
    }

    byte* _cartridgeData;
    byte** _cartridgeTable;

    /// <summary>TEmulator: mNativeCPC->CartridgePages / CartridgePagesCount.</summary>
    void SetupCartridge(tNativeCPC* cpc)
    {
        FreeCartridge();
        byte[][] pages = _settings.CartridgeImage?.Window ?? _settings.CartridgePages;
        if (pages == null || pages.Length == 0 || _settings.CPCDevice < Native.PLUS_MODEL_464_UK)
        {
            cpc->CartridgePagesCount = 0;
            cpc->CartridgePages = null;
            return;
        }
        // The secondary ROM mapping register (RMR2) selects pages 0 to 7 without checking the count:
        // the table always has 8 entries at least, the missing pages are mirrored (as on the hardware).
        int entries = Math.Max(pages.Length, 8);
        _cartridgeData = (byte*)NativeMemory.AllocZeroed((nuint)(pages.Length * Native.ROM_SIZE));
        _cartridgeTable = (byte**)NativeMemory.AllocZeroed((nuint)(entries * sizeof(byte*)));
        for (int i = 0; i < pages.Length; i++)
            pages[i].AsSpan(0, Math.Min(pages[i].Length, Native.ROM_SIZE)).CopyTo(new Span<byte>(_cartridgeData + i * Native.ROM_SIZE, Native.ROM_SIZE));
        for (int i = 0; i < entries; i++)
            _cartridgeTable[i] = _cartridgeData + (i % pages.Length) * Native.ROM_SIZE;
        cpc->CartridgePagesCount = (uint)pages.Length;
        cpc->CartridgePages = _cartridgeTable;
        // the cartridge as its file holds it: its window is the pages of the machine; XPR, CRO, extended CPR: the
        // reads of the Z80 there go to it (CpcMachine.CartridgeBus.cs)
        _cartridgeImage = _settings.CartridgeImage != null && pages == _settings.CartridgeImage.Window ? _settings.CartridgeImage : null;
        CartridgeBusActive = _cartridgeImage?.Switches == true;
        if (_cartridgeImage != null && _cartridgeImage.Reset())
            CopyCartridgeWindow();
    }

    void FreeCartridge()
    {
        if (_cartridgeData != null)
            NativeMemory.Free(_cartridgeData);
        if (_cartridgeTable != null)
            NativeMemory.Free(_cartridgeTable);
        _cartridgeData = null;
        _cartridgeTable = null;
        _cartridgeImage = null;
        CartridgeBusActive = false;
    }

    public bool IsPlus => _settings.CPCDevice >= Native.PLUS_MODEL_464_UK;
    public string CartridgePath => _settings.CartridgePath;

    static void Copy(byte[] src, byte* dst)
    {
        if (src == null)
        {
            new Span<byte>(dst, Native.ROM_SIZE).Clear();
            return;
        }
        if (src.Length < Native.ROM_SIZE)
            throw new InvalidDataException(Lang.T("CpcMachine.ROMTooShort"));
        src.AsSpan(0, Native.ROM_SIZE).CopyTo(new Span<byte>(dst, Native.ROM_SIZE));
    }

    /// <summary>Reset of the CPC (TEmulator::Reset): the Multiface 2 keeps its RAM, its ROM is restored.</summary>
    uint ResetCore()
    {
        // a reset of the user: Le Hacker switched off, BASIC again (CpcMachine.Hacker.cs)
        HackerOff();
        return ResetMachine();
    }

    uint ResetMachine()
    {
        SaveXMemIfModified();
        uint err = Native.Engine_CPCReset(NativeCPC);
        SpeechReset();
        ResetM4();
        ResetUsifac();
        ResetNet4Cpc();
        ResetHd20();
        RestoreMultiface2Rom();
        ResetSymbiface2();
        ResetCartridgeBus();
        ReapplyMouseDevice();         // the reset unplugs the lightguns of the engine
        return err;
    }

    // ------------------------------------------------------------------ peripherals
    byte* _mf2Memory;   // 8 Ko ROM + 8 Ko RAM of the Multiface 2 (mMultiface2MemP)

    void SetupPeripherals(tNativeCPC* cpc)
    {
        // Techni-Musique (TMPI): mono samples at the speaker frequency, mixed with the PSG (FlushAudio)
        cpc->TMPISpeech->enabled = (byte)(_settings.UseTechniMusique ? 1 : 0);
        cpc->TMPISpeech->BufferSize = (uint)Native.SIZETAB_TMPI_BUFFER;
        cpc->TMPISpeech->FilledBufferSize = 0;

        // PlayCity: stereo 16 bits samples, same clock as the speaker
        cpc->PlayCity->enabled = (byte)(_settings.UsePlayCity ? 1 : 0);
        cpc->PlayCity->snd_enabled = (byte)(_settings.UsePlayCity ? 1 : 0);   // TEmulator::AudioStart
        cpc->PlayCity->SndBufferSize = (uint)Native.SIZETAB_PLAYCITY_BUFFER;
        cpc->PlayCity->FilledBufferSize = 0;

        // Digiblaster: stereo 8 bits unsigned samples, same clock as the speaker
        cpc->Digiblaster->enabled = (byte)(_settings.UseDigiblaster ? 1 : 0);
        cpc->Digiblaster->BufferSize = (uint)Native.SIZETAB_DIGIBLASTER_BUFFER;
        cpc->Digiblaster->FilledBufferSize = 0;

        // Multiface 2: memory paged by the engine when STOP is pressed
        if (_mf2Memory != null)
        {
            NativeMemory.Free(_mf2Memory);
            _mf2Memory = null;
        }
        cpc->pbMF2ROM = null;
        if (_settings.Multiface2ROM != null)
        {
            _mf2Memory = (byte*)NativeMemory.AllocZeroed((nuint)Native.ROM_SIZE);
            RestoreMultiface2Rom();
            cpc->pbMF2ROM = _mf2Memory;
        }
    }

    void RestoreMultiface2Rom()
    {
        if (_mf2Memory == null || _settings.Multiface2ROM == null)
            return;
        int n = Math.Min(_settings.Multiface2ROM.Length, Native.MULTIFACE2_ROM_SIZE);
        _settings.Multiface2ROM.AsSpan(0, n).CopyTo(new Span<byte>(_mf2Memory, n));
    }

    public bool HasMultiface2 => _mf2Memory != null;

    /// <summary>Red STOP button of the Multiface 2 (TEmulator::StopMultiFace2): NMI at the next instruction.</summary>
    void StopMultiface2Core()
    {
        if (_mf2Memory != null)
            NativeCPC->mf2_stop_pressed = 1;
    }

    /// <summary>
    /// Changes the monitor and the brightness (<paramref name="intensity"/> 5 to 15, 10 = normal) of the running
    /// machine: the palette is recomputed by the engine, the CPC+ ASIC colours included.
    /// </summary>
    public void SetDisplay(Monitor monitor, int intensity)
    {
        tNativeCPC* cpc = NativeCPC;
        cpc->ScreenType = (byte)(monitor == Monitor.Colour ? 0 : 1);
        cpc->NightModeActive = (byte)(monitor == Monitor.Night ? 1 : 0);
        cpc->ScreenIntensity = (byte)Math.Clamp(intensity, 1, 20);
        Native.Engine_CPCSetColor(cpc);
    }

    // ------------------------------------------------------------------ keyboard
    /// <summary>CPC keyboard layout (cpc_kbd_uk / cpc_kbd_fr / cpc_kbd_sp): CPC_KEY_xxx -> matrix code.</summary>
    public ushort* KeyboardMap { get; private set; }

    /// <summary>PRESS_KEY macro (Native_CPC.h).</summary>
    public void PressMatrixKey(ushort key)
    {
        if (InputLocked)
            return;               // a session is played: the keyboard is that of the session
        if (_netLocal != null)
        {
            _netLocal[(byte)key >> 4] &= (byte)~(1 << ((byte)key & 7));
            return;
        }   // network game
        NativeCPC->keyboard_matrix[(byte)key >> 4] &= (byte)~(1 << ((byte)key & 7));
    }

    /// <summary>RELEASE_KEY macro (Native_CPC.h).</summary>
    public void ReleaseMatrixKey(ushort key)
    {
        if (InputLocked)
            return;
        if (_netLocal != null)
        {
            _netLocal[(byte)key >> 4] |= (byte)(1 << ((byte)key & 7));
            return;
        }
        NativeCPC->keyboard_matrix[(byte)key >> 4] |= (byte)(1 << ((byte)key & 7));
    }

    /// <summary>Presses the CPC key (CPC_KEY_xxx index) with SHIFT/CTRL as required by the layout.</summary>
    public void CpcKeyDown(int cpcKeyIndex)
    {
        ushort k = KeyboardMap[cpcKeyIndex];
        PressMatrixKey(k);
        if ((k & Native.MOD_CPC_SHIFT) != 0)
            PressMatrixKey(Native.CPC_KBD_SHIFT);
        else
            ReleaseMatrixKey(Native.CPC_KBD_SHIFT);
        if ((k & Native.MOD_CPC_CTRL) != 0)
            PressMatrixKey(Native.CPC_KBD_CTRL);
        else
            ReleaseMatrixKey(Native.CPC_KBD_CTRL);
    }

    public void CpcKeyUp(int cpcKeyIndex)
    {
        ushort k = KeyboardMap[cpcKeyIndex];
        ReleaseMatrixKey(k);
        if ((k & Native.MOD_CPC_SHIFT) != 0)
            ReleaseMatrixKey(Native.CPC_KBD_SHIFT);
        if ((k & Native.MOD_CPC_CTRL) != 0)
            ReleaseMatrixKey(Native.CPC_KBD_CTRL);
    }

    /// <summary>TEmulator::KeyboardSetAsciiKeyDown</summary>
    public bool AsciiKeyDown(char c)
    {
        byte idx = Native.ascii_to_cpc_keyindex[(byte)c];
        if (idx == Native.CPC_KEY_INVALID || KeyboardMap[idx] == 0xFF)   // no key for it on this CPC
            return false;
        CpcKeyDown(idx);
        return true;
    }

    /// <summary>TEmulator::KeyboardSetAsciiKeyUp</summary>
    public void AsciiKeyUp(char c)
    {
        byte idx = Native.ascii_to_cpc_keyindex[(byte)c];
        if (idx != Native.CPC_KEY_INVALID && KeyboardMap[idx] != 0xFF)
            CpcKeyUp(idx);
    }

    /// <summary>Types a text (one key per 2 frames, released for 2 frames).</summary>
    public void TypeText(string text)
    {
        foreach (char c in text)
        {
            if (!AsciiKeyDown(c))
                continue;
            RunFrame();
            RunFrame();
            AsciiKeyUp(c);
            RunFrame();
            RunFrame();
        }
    }

    // ------------------------------------------------------------------ audio
    /// <summary>Sample rate of the speaker output (Hz).</summary>
    public const int AudioFrequency = Native.SND_FREQ;

    /// <summary>Enables or disables the sound synthesis (TEmulator::AudioStart / AudioStop).</summary>
    public bool AudioEnabled
    {
        get => NativeCPC != null && NativeCPC->PSG->snd_enabled != 0;
        set
        {
            if (NativeCPC != null)
                NativeCPC->PSG->snd_enabled = (byte)(value ? 1 : 0);
        }
    }

    /// <summary>
    /// Called with the audio produced by the engine (16 bits signed stereo samples, L/R interleaved).
    /// The span is only valid during the call.
    /// </summary>
    public AudioHandler AudioOutput;

    short[] _mix = [];

    /// <summary>
    /// Speaker samples (stereo 16 bits) mixed with the sound peripherals, which all produce one sample per
    /// speaker sample (Z80_WAIT_STATES_AUDIO). The original plays them on separate sources with the same gain
    /// (90): the PlayCity is added as is (same level tables as the CPC AY), the TMPI voice and the Digiblaster
    /// (full scale signals) at half level.
    /// </summary>
    void FlushAudio()
    {
        tPSG* psg = NativeCPC->PSG;
        tTMPISpeech* tmpi = NativeCPC->TMPISpeech;
        tPlayCity* city = NativeCPC->PlayCity;
        tDigiblaster* digi = NativeCPC->Digiblaster;
        uint bytes = psg->FilledBufferSize;
        if (bytes > 0 && AudioOutput != null)
        {
            ReadOnlySpan<short> speaker = new(psg->pbSndBuffer, (int)(bytes / 2));
            int frames = speaker.Length / 2;
            int voice = tmpi->enabled != 0 ? (int)(tmpi->FilledBufferSize / 2) : 0;
            int cityFrames = city->enabled != 0 ? (int)(city->FilledBufferSize / 4) : 0;
            int digiFrames = digi->enabled != 0 ? (int)(digi->FilledBufferSize / 2) : 0;
            bool drive = DriveSoundActive;
            bool spo = SpeechSoundActive;
            if (voice == 0 && cityFrames == 0 && digiFrames == 0 && !drive && !spo)
                AudioOutput(speaker);
            else
            {
                if (_mix.Length != speaker.Length)
                    _mix = new short[speaker.Length];
                float speech = _mixVolume[(int)SoundSource.Speech], playCity = _mixVolume[(int)SoundSource.PlayCity];
                float digiblaster = _mixVolume[(int)SoundSource.Digiblaster];
                short* v = (short*)tmpi->pbBufferStart;
                short* c = (short*)city->pbSndBuffer;
                byte* d = digi->pbBufferStart;
                for (int i = 0; i < frames; i++)
                {
                    int l = speaker[2 * i], r = speaker[2 * i + 1];
                    if (i < voice)
                    {
                        int s = (int)(v[i] / 2 * speech);
                        l += s;
                        r += s;
                    }
                    if (i < cityFrames)
                    {
                        l += (int)(c[2 * i] * playCity);
                        r += (int)(c[2 * i + 1] * playCity);
                    }
                    if (i < digiFrames)
                    {
                        l += (int)((d[2 * i] - 128) * 128 * digiblaster);
                        r += (int)((d[2 * i + 1] - 128) * 128 * digiblaster);
                    }
                    if (drive)
                    {
                        int s = DriveSoundSample(i);
                        l += s;
                        r += s;
                    }
                    if (spo)
                    {
                        int s = SpeechSample(i);
                        l += s;
                        r += s;
                    }
                    _mix[2 * i] = (short)Math.Clamp(l, short.MinValue, short.MaxValue);
                    _mix[2 * i + 1] = (short)Math.Clamp(r, short.MinValue, short.MaxValue);
                }
                if (drive)
                    EndDriveSound(frames);
                if (spo)
                    EndSpeechSound();
                AudioOutput(_mix);
            }
        }
        _headSteps.Clear();
        psg->FilledBufferSize = 0;
        tmpi->FilledBufferSize = 0;
        tmpi->bufferptr = (short*)tmpi->pbBufferStart;
        city->FilledBufferSize = 0;
        city->snd_bufferptr = city->pbSndBuffer;
        digi->FilledBufferSize = 0;
        digi->bufferptr = digi->pbBufferStart;
    }

    /// <summary>Runs the engine until the end of the current video frame.</summary>
    public uint RunFrame()
    {
        uint code;
        int guard = 0;
        BreakpointHit = false;
        ForgetPortHit();           // a port reached by a step before: not a stop now
        _running = this;           // the hooks of the engine (head steps of the FDC) go to this machine
        UpdateDriveMotor();
        // the image of a frame gone back (CpcMachine.Rewind.cs): the frame only, nothing recorded or typed
        if (!_rwRendering)
        {
            HandleAutoType();
            NetFrame();
            RecordSnrFrame();
            RecordSnr2Keys();
        }
        StartLightgunProbe();
        do
        {
            code = Native.Engine_CPCExecute(NativeCPC);
            SpeechAfterExecute(code);
            ServiceExpansions();
            CheckTapeRelay();
            SamplePsgLevels();
            EnforceHiddenSprites();
            CheckLightgunTrigger();
            if ((code & Native.EC_SOUND_BUFFER) != 0)
                FlushAudio();
            if ((code & Native.EC_ERROR_MASK) != 0)
                break;
            // debugger: stop in the middle of the frame (the next RunFrame goes on from there)
            // (not in the image of a frame gone back: its breakpoints, traces and passes were met when it ran)
            if ((code & Native.EC_BREAKPOINT) != 0 && !_rwRendering && OnBreakpoint())
                return code;
        }
        while ((code & Native.EC_FRAME_COMPLETE) == 0 && ++guard < 100000);
        ApplyLightgunProbe();
        UpdateDiskLed();
        if (_rwRendering)
            return code;
        FrameCount++;
        TickTapeRecording();
        TickCheatMode();
        TickSnr();
        TickSnr2();
        TickPrinter();
        TickXMem();
        TickYmRecording();
        TickM4();
        TickUsifac();
        TickNet4Cpc();
        TickHd20();
        return code;
    }

    /// <summary>Visible part of the screen buffer (Engine_GetGraphicFormat): 768 x 272.</summary>
    public static readonly int VisibleWidth = 768, VisibleHeight = 272, VisibleY = 0;

    public void Dispose()
    {
        if (NativeCPC != null)
            SaveXMemIfModified();
        FreeHacker();
        CloseExpansions();
        CloseM4();
        if (NativeCPC != null)
            DisposeUsifac();
        DisposeNet4Cpc();
        DisposeHd20();
        if (NativeCPC != null)
            Native.Engine_CPCStop(NativeCPC);
        NativeCPC = null;
        Rt.Free(_context);
        _context = null;
        Rt.Free(_screen);
        _screen = null;
        Rt.Free(_palette);
        _palette = null;
        FreeCartridge();
        if (_mf2Memory != null)
        {
            NativeMemory.Free(_mf2Memory);
            _mf2Memory = null;
        }
        FreeBreakpoints();
    }
}
