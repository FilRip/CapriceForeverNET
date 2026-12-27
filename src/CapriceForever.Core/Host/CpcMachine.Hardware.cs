// CapriceForever.Core - State of the CPC chips for the "Outils" windows: CRTC, Gate Array, PPI, PSG, FDC, ASIC.
// Read only, called on the emulation thread. Texts in French (shown as is by the user interface).
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>RGB of the 32 hardware colours of the Gate Array (number sent to &amp;7Fxx, bits 0-4).</summary>
    public static readonly int[] HardwareColors =
    [
        0x808080, 0x808080, 0x00FF80, 0xFFFF80, 0x000080, 0xFF0080, 0x008080, 0xFF8080,
        0xFF0080, 0xFFFF80, 0xFFFF00, 0xFFFFFF, 0xFF0000, 0xFF00FF, 0xFF8000, 0xFF80FF,
        0x000080, 0x00FF80, 0x00FF00, 0x00FFFF, 0x000000, 0x0000FF, 0x008000, 0x0080FF,
        0x800080, 0x80FF80, 0x80FF00, 0x80FFFF, 0x800000, 0x8000FF, 0x808000, 0x8080FF,
    ];

    /// <summary>Firmware (BASIC INK) number of each hardware colour.</summary>
    public static readonly int[] HardwareToFirmware =
    [
        13, 13, 19, 25, 1, 7, 10, 16, 7, 25, 24, 26, 6, 8, 15, 17,
        1, 19, 18, 20, 0, 2, 9, 11, 4, 22, 21, 23, 3, 5, 12, 14,
    ];

    public List<HardwareSection> GetHardwareInfo(HardwareComponent component) => component switch
    {
        HardwareComponent.Crtc => CrtcInfo(),
        HardwareComponent.GateArray => GateArrayInfo(),
        HardwareComponent.Ppi => PpiInfo(),
        HardwareComponent.Psg => PsgInfo(),
        HardwareComponent.Fdc => FdcInfo(),
        _ => AsicInfo(),
    };

    static string Bin(uint v, int bits)
    {
        StringBuilder sb = new(bits);
        for (int i = bits - 1; i >= 0; i--)
            sb.Append(((v >> i) & 1) != 0 ? '1' : '0');
        return sb.ToString();
    }

    static string YesNo(bool b) => b ? Lang.T("Hardware.Yes") : Lang.T("Hardware.No");

    // ------------------------------------------------------------------ CRTC
    static (string Name, string Detail)[] CrtcRegisters => new (string Name, string Detail)[] {
        ("R0", Lang.T("Hardware.TotalNumberCharactersPerLine1")),
        ("R1", Lang.T("Hardware.CharactersDisplayedPerLine")),
        ("R2", Lang.T("Hardware.HorizontalSyncPosition")),
        ("R3", Lang.T("Hardware.SyncWidthsVSYNCBits74HSYNCBits30")),
        ("R4", Lang.T("Hardware.TotalNumberCharacterLines1")),
        ("R5", Lang.T("Hardware.VerticalAdjustmentScanLines")),
        ("R6", Lang.T("Hardware.CharacterLinesDisplayed")),
        ("R7", Lang.T("Hardware.VerticalSyncPosition")),
        ("R8", Lang.T("Hardware.InterlaceSkew")),
        ("R9", Lang.T("Hardware.ScanLinesPerCharacter1")),
        ("R10", Lang.T("Hardware.CursorStart")),
        ("R11", Lang.T("Hardware.CursorEnd")),
        ("R12", Lang.T("Hardware.StartAddressHigh")),
        ("R13", Lang.T("Hardware.StartAddressLow")),
        ("R14", Lang.T("Hardware.CursorPositionHigh")),
        ("R15", Lang.T("Hardware.CursorPositionLow")),
        ("R16", Lang.T("Hardware.LightPenHigh")),
        ("R17", Lang.T("Hardware.LightPenLow")),
    };

    static readonly string[] CrtcTypes =
    [
        "0 : Hitachi HD6845S / UMC UM6845", "1 : UMC UM6845R", "2 : Motorola MC6845", "3 : AMS40489 (CPC+, ASIC)",
        "4 : AMS40226 (Pre-ASIC)",
    ];

    /// <summary>Bits really kept by each CRTC register R0-R15 (the value wraps inside them).</summary>
    static readonly uint[] CrtcMasks = [0xFF, 0xFF, 0xFF, 0xFF, 0x7F, 0x1F, 0x7F, 0x7F, 0xFF, 0x1F, 0x7F, 0x1F, 0x3F, 0xFF, 0x3F, 0xFF];

    /// <summary>
    /// Adds <paramref name="delta"/> to a CRTC register (R0-R15), as an OUT &amp;BDxx would do, without changing
    /// the register selected by the program. Returns the new value.
    /// </summary>
    uint AdjustCrtcRegisterCore(int register, int delta)
    {
        if (register < 0 || register > 15)
            return 0;
        tNativeCPC* cpc = NativeCPC;
        uint mask = CrtcMasks[register];
        uint value = (uint)(cpc->CRTC->registers[register] + delta) & mask;
        cpc->CRTC->signal_register_update++;
        cpc->SetCRTCRegisterPtr(cpc, (uint)register, value);
        return cpc->CRTC->registers[register];
    }

    /// <summary>Current value of a CRTC register.</summary>
    public uint NativeCPCRegister(int register) => NativeCPC->CRTC->registers[register];

    List<HardwareSection> CrtcInfo()
    {
        tCRTC* c = NativeCPC->CRTC;
        uint R(int i) => c->registers[i];
        List<HardwareRow> regs = [];
        for (int i = 0; i < 18; i++)
        {
            uint v = R(i);
            string extra = i switch
            {
                3 => $"  VSYNC {(v >> 4) & 15}, HSYNC {v & 15}",
                12 or 13 => "",
                _ => $"  ({v})",
            };
            regs.Add(new HardwareRow(CrtcRegisters[i].Name + (c->reg_select == i ? " ◄" : ""), $"&{v:X2}{extra}", CrtcRegisters[i].Detail)
            {
                Adjust = i < 16 ? i : null
            });
        }

        uint start = ((R(12) & 0x3F) << 8) | R(13);
        uint page = (start >> 12) & 3;
        uint screen = (page << 14) | ((start & 0x3FF) << 1);
        bool overscan = (start & 0x0C00) == 0x0C00;
        uint linesPerChar = R(9) + 1;
        uint totalLines = (R(4) + 1) * linesPerChar + R(5);
        uint lineUs = R(0) + 1;
        double frameUs = (double)totalLines * lineUs;
        List<HardwareRow> derived =
        [
            new(Lang.T("BasicDebugger.Type"), $"{NativeCPC->crtc_type}", NativeCPC->crtc_type < CrtcTypes.Length ? CrtcTypes[NativeCPC->crtc_type][4..] : Lang.T("Hardware.EmulatedCRTC")),
            new(Lang.T("Hardware.SelectedRegister"), $"R{c->reg_select}", Lang.T("Hardware.LastRegisterSelectedBCxx")),
            new(Lang.T("GraphicsExplorer.Screen"), $"&{screen:X4}", Lang.F("Hardware.StartAddressScreenBlock", page << 14, (overscan ? Lang.T("Hardware.32KBOverscan") : ""))),
            new(Lang.T("Hardware.VisibleSize"), Lang.F("Hardware.XChar", R(1), R(6)), Lang.F("Hardware.BytesPerLineScanLines", R(1) * 2, R(6) * linesPerChar)),
            new(Lang.T("Settings.Image"), Lang.F("Hardware.Lines", totalLines), frameUs > 0 ? Lang.F("Hardware.SPerLineSPerFrameHz", lineUs, frameUs, 1e6 / frameUs) : ""),
            new(Lang.T("Hardware.Cursor"), $"&{((R(14) & 0x3F) << 8) | R(15):X4}", Lang.F("Hardware.Lines2", R(10) & 31, R(11) & 31)),
        ];

        List<HardwareRow> counters =
        [
            new("HCC", $"{c->char_count}", Lang.T("Hardware.CharacterCounterHorizontalPosition")),
            new("VCC", $"{c->line_count}", Lang.T("Hardware.CharacterLineCounter")),
            new("VLC", $"{c->raster_count}", Lang.T("Hardware.ScanLineCharacter")),
            new(Lang.T("Hardware.VertAdjust"), c->flag_invta != 0 ? $"{c->vt_adjust_count}" : "-", Lang.T("Hardware.VerticalAdjustmentCounterR5")),
            new("HSYNC", c->flags1.inHSYNC != 0 ? Lang.F("Hardware.Running", c->hsw_count, c->hsw) : Lang.T("Hardware.No"), Lang.T("Hardware.HorizontalSync")),
            new("VSYNC", c->flag_invsync != 0 ? Lang.F("Hardware.Running", c->vsw_count, c->vsw) : Lang.T("Hardware.No"), Lang.T("Hardware.VerticalSyncVBL")),
            new(Lang.T("Hardware.Display"), c->flags1.dt.DISPTIMG != 0 && c->flags1.dt.HDSPTIMG != 0 ? Lang.T("Hardware.Yes") : Lang.T("Hardware.Border2"), Lang.T("Hardware.DisplayedAreaBorder")),
            new("MA", $"&{c->addr & 0x3FFF:X4}", Lang.T("Hardware.CurrentMemoryAddressCRTC")),
        ];
        return [new(Lang.T("Hardware.Registers"), regs), new("Configuration", derived), new(Lang.T("Hardware.ScanPosition"), counters)];
    }

    // ------------------------------------------------------------------ Gate Array
    static string[] ModeNames => new string[] { Lang.T("Hardware.160X20016Colours"), Lang.T("Hardware.320X2004Colours"), Lang.T("Hardware.640X2002Colours"), Lang.T("Hardware.160X2004ColoursUndocumented") };

    static readonly string[] RamConfigs =
    [
        "0 1 2 3 (normal)", "0 1 2 7", "4 5 6 7", "0 3 2 7", "0 4 2 3", "0 5 2 3", "0 6 2 3", "0 7 2 3",
    ];

    /// <summary>Hardware colour of each firmware colour (INK 0-26).</summary>
    public static readonly int[] FirmwareToHardware =
    [
        20, 4, 21, 28, 24, 29, 12, 5, 13, 22, 6, 23, 30, 0, 31, 14, 7, 15, 18, 2, 19, 26, 25, 27, 10, 3, 11,
    ];

    /// <summary>
    /// Gives a hardware colour (0-31) to a pen (0-15, 16 = border) at once, as OUT &amp;7Fxx would do,
    /// without changing the pen selected by the program. On the CPC+ the ASIC palette follows.
    /// </summary>
    void SetInkCore(int pen, int hardwareColor)
    {
        if (pen < 0 || pen > 16)
            return;
        tNativeCPC* cpc = NativeCPC;
        tGateArray* ga = cpc->GateArray;
        uint colour = (uint)hardwareColor & 31;
        ga->ink_values[pen] = colour;
        ga->palette[pen] = cpc->colours[colour];
        if (cpc->CPCModel >= 8 && cpc->ASIC != null)
        {
            tASIC* asic = cpc->ASIC;
            ushort rgb = Native.ASICColors[colour];
            asic->asic_colour_defined[pen] = 0;
            asic->RegisterPage[0x2400 + pen * 2] = (byte)(rgb & 255);
            asic->RegisterPage[0x2401 + pen * 2] = (byte)(rgb >> 8);
            (&asic->asic_colours_0)[pen].colour_g = (byte)((rgb >> 8) & 15);
            (&asic->asic_colours_0)[pen].colour_r = (byte)((rgb >> 4) & 15);
            (&asic->asic_colours_0)[pen].colour_b = (byte)(rgb & 15);
        }
        ga->signal_palette_update++;
        UpdateFirmwareInk(pen, colour);
    }

    /// <summary>
    /// The firmware (BASIC, AMSDOS programs...) sends its own colours to the Gate Array again at each flash
    /// period: its two tables of colours (border then pens 0-15, one table per flash phase) are changed too,
    /// as the BASIC INK command does, otherwise the colour would come back after a fraction of a second.
    /// The tables are only changed when they really hold the colours of the Gate Array (firmware in use).
    /// </summary>
    void UpdateFirmwareInk(int pen, uint colour)
    {
        tGateArray* ga = NativeCPC->GateArray;
        foreach (ushort table in new ushort[] { 0xB7D4, 0xB1D9 })          // 664/6128/Plus, 464
        {
            int matches = 0;
            for (int p = 0; p < 17; p++)
            {
                if (p == pen)
                    continue;
                ushort offset = (ushort)(p == 16 ? 0 : p + 1);
                uint hw = ga->ink_values[p] & 31;
                if ((PeekZ80((ushort)(table + offset)) & 31) == hw || (PeekZ80((ushort)(table + 17 + offset)) & 31) == hw)
                    matches++;
            }
            if (matches < 15)
                continue;
            ushort at = (ushort)(pen == 16 ? 0 : pen + 1);
            for (int set = 0; set < 2; set++)
            {
                ushort address = (ushort)(table + set * 17 + at);
                PokeZ80(address, (byte)((uint)(PeekZ80(address) & 0xE0) | colour));
            }
            return;
        }
    }

    List<HardwareSection> GateArrayInfo()
    {
        tGateArray* ga = NativeCPC->GateArray;
        uint rom = ga->ROM_config, ram = ga->RAM_config;
        List<HardwareRow> config =
        [
            new(Lang.T("Hardware.ScreenMode"), $"{ga->scr_mode}", ModeNames[ga->scr_mode & 3]
                + (ga->requested_scr_mode != ga->scr_mode ? Lang.F("Hardware.ModeNextHSYNC", ga->requested_scr_mode) : "")),
            new("&7Fxx RMR", $"&{rom & 0xFF:X2}  %{Bin(rom & 0xFF, 8)}", Lang.T("Hardware.ModeLowerROMBit2UpperROMBit3")),
            new(Lang.T("Hardware.LowerROM"), (rom & 4) == 0 ? Lang.T("Hardware.On3") : Lang.T("Hardware.Off2"), "&0000-&3FFF"),
            new(Lang.T("Hardware.UpperROM"), (rom & 8) == 0 ? Lang.F("Hardware.ROM", ga->upper_ROM) : Lang.F("Hardware.OffROMChosen", ga->upper_ROM), Lang.T("Hardware.C000FFFFChosenDFxx")),
            new("&7Fxx MMR", $"&{ram & 0xFF:X2}", Lang.F("Hardware.RAMConfigurationBlocks", ram & 7, RamConfigs[ram & 7])
                + ((ram >> 3 & 7) != 0 ? Lang.F("Hardware.64KBBankNo", ram >> 3 & 7) : "")),
            new(Lang.T("Hardware.SelectedPen"), ga->pen == 16 ? Lang.T("Hardware.Border2") : $"{ga->pen}", Lang.T("Hardware.LastPenSelected7Fxx")),
        ];
        List<HardwareRow> mapping = [];
        for (int b = 0; b < 4; b++)
            mapping.Add(new($"&{b << 14:X4}", MappingAt((ushort)(b << 14)), Lang.F("Hardware.ReadZ80From", b << 14, (b << 14) + 0x3FFF)));

        List<HardwareRow> interrupts =
        [
            new(Lang.T("Hardware.R52Counter"), $"{ga->sl_count}", Lang.T("Hardware.LinesSinceLastInterruptInterrupt52")),
            new(Lang.T("Hardware.HSYNCAfterVSYNC"), $"{ga->hs_count}", Lang.T("Hardware.ResynchronizationInterruptsVBL")),
        ];

        List<HardwareRow> inks = [];
        for (int i = 0; i < 17; i++)
        {
            uint hw = ga->ink_values[i] & 31;
            inks.Add(new(i == 16 ? Lang.T("Hardware.Border") : Lang.F("Hardware.Pen", i), $"&{hw:X2}", Lang.F("Hardware.HardwareColourINK", hw, HardwareToFirmware[hw]), HardwareColors[hw])
            {
                Ink = i
            });
        }
        List<HardwareSection> sections = [new("Configuration", config), new(Lang.T("Debugger.MemorySeenZ802"), mapping), new(Lang.T("Hardware.Interrupts"), interrupts), new(Lang.T("Hardware.Colours"), inks)];
        if (_markedPick is ScreenPick pick)
        {
            // the point clicked with the target: its line, its address, and which colours below are its own
            List<PaletteSpan> now = PaletteSpans();
            string colours = now.Count > 1 && now.FindIndex(s => pick.Line >= s.FirstLine && pick.Line <= s.LastLine) is int k and >= 0
                ? Lang.F("Hardware.PickedColoursLines", now[k].FirstLine, now[k].LastLine) : Lang.T("Hardware.PickedColoursAll");
            sections.Insert(3, new(Lang.T("Hardware.PickedPoint"),
            [
                new(Lang.T("Hardware.PickedLine"), $"{pick.Line}", colours),
                new(Lang.T("Hardware.PickedAddress"), pick.Address >= 0 ? $"&{pick.Address:X4}" : "-", pick.Address >= 0 ? Lang.T("Hardware.PickedAddressTip") : Lang.T("Hardware.PickedBorder")),
            ]));
        }
        // inks changed during the frame (raster): the palette of each part of the screen, read only
        List<PaletteSpan> spans = PaletteSpans();
        if (spans.Count > 1)
        {
            foreach (PaletteSpan span in spans)
            {
                List<HardwareRow> rows = [];
                for (int i = 0; i < 17; i++)
                {
                    int hw = span.Hw[i];
                    rows.Add(new(i == 16 ? Lang.T("Hardware.Border") : Lang.F("Hardware.Pen", i), $"&{hw:X2}", Lang.F("Hardware.HardwareColourINK", hw, HardwareToFirmware[hw]), HardwareColors[hw]));
                }
                bool picked = _markedPick is ScreenPick p && p.Line >= span.FirstLine && p.Line <= span.LastLine;
                sections.Add(new(Lang.F("Hardware.ColoursLines", span.FirstLine, span.LastLine) + (picked ? "  " + Lang.T("Hardware.ColoursPicked") : ""), rows));
            }
        }
        return sections;
    }

    // ------------------------------------------------------------------ PPI 8255
    static readonly string[] Brands = ["Isp", "Triumph", "Saisho", "Solavox", "Awa", "Schneider", "Orion", "Amstrad"];
    static string[] PsgFunctions => new string[] { Lang.T("Hardware.Inactive"), Lang.T("Hardware.Read"), Lang.T("Hardware.Write"), Lang.T("Hardware.RegisterSelect") };

    List<HardwareSection> PpiInfo()
    {
        tPPI* p = NativeCPC->PPI;
        uint ctrl = p->control, cc = p->portC;
        // port B is an input: the value the Z80 reads (same computation as the engine)
        uint b = (uint)(Native.ppi_get_tape_level(NativeCPC) | (Native.printer_getbusy(NativeCPC->Printer) != 0 ? 0x40 : 0)
                        | (NativeCPC->jumpers & 0x1E) | (NativeCPC->CRTC->flag_invsync != 0 ? 1 : 0));
        List<HardwareRow> ports =
        [
            new("Port A (&F4xx)", $"&{p->portA & 0xFF:X2}  %{Bin(p->portA & 0xFF, 8)}", Lang.T("Hardware.DataBusPSG") + ((ctrl & 0x10) != 0 ? Lang.T("Hardware.Input") : Lang.T("Hardware.Output2"))),
            new("Port B (&F5xx)", $"&{b & 0xFF:X2}  %{Bin(b & 0xFF, 8)}", Lang.T("Hardware.InputVBLBrand5060HzPrinterTape")),
            new("Port C (&F6xx)", $"&{cc & 0xFF:X2}  %{Bin(cc & 0xFF, 8)}", Lang.T("Hardware.OutputKeyboardMotorTapePSG")),
            new(Lang.T("Hardware.ControlF7xx"), $"&{ctrl & 0xFF:X2}  %{Bin(ctrl & 0xFF, 8)}",
                (ctrl & 0x80) != 0 ? Lang.F("Hardware.PortAsPortBAsPortCAsOutput", ((ctrl & 0x10) != 0 ? Lang.T("Hardware.Input2") : Lang.T("Hardware.Output")), ((ctrl & 2) != 0 ? Lang.T("Hardware.Input2") : Lang.T("Hardware.Output"))) : ""),
        ];
        List<HardwareRow> portB =
        [
            new("Bit 0 VSYNC", (b & 1) != 0 ? "1" : "0", Lang.T("Hardware.VerticalSyncCRTCProgress")),
            new(Lang.T("Hardware.Bits13Brand"), $"{(b >> 1) & 7}", Brands[(b >> 1) & 7] + Lang.T("Hardware.LK1LK3Jumpers")),
            new(Lang.T("Hardware.Bit4Frequency"), (b & 0x10) != 0 ? "1" : "0", (b & 0x10) != 0 ? "50 Hz" : "60 Hz"),
            new("Bit 5 /EXP", (b & 0x20) != 0 ? "1" : "0", Lang.T("Hardware.ExpansionConnector")),
            new(Lang.T("Hardware.Bit6Printer"), (b & 0x40) != 0 ? "1" : "0", (b & 0x40) != 0 ? Lang.T("Hardware.BusyAbsent") : Lang.T("Hardware.Ready")),
            new(Lang.T("Hardware.Bit7Tape"), (b & 0x80) != 0 ? "1" : "0", Lang.T("Hardware.TapeRead")),
        ];
        List<HardwareRow> portC =
        [
            new(Lang.T("Hardware.Bits03Keyboard"), $"{cc & 15}", Lang.T("Hardware.LineKeyboardMatrixReadPSG")),
            new(Lang.T("Hardware.Bit4Motor"), (cc & 0x10) != 0 ? "1" : "0", (cc & 0x10) != 0 ? Lang.T("Hardware.TapeMotorRunning") : Lang.T("Hardware.TapeMotorStopped")),
            new(Lang.T("Hardware.Bit5Tape"), (cc & 0x20) != 0 ? "1" : "0", Lang.T("Hardware.TapeWrite")),
            new("Bits 6-7 PSG", $"{(cc >> 6) & 3}", "BC1/BDIR : " + PsgFunctions[(cc >> 6) & 3]),
        ];
        return [new("Ports", ports), new("Port B", portB), new("Port C", portC)];
    }

    // ------------------------------------------------------------------ PSG AY-3-8912
    static string[] PsgRegisterNames => new string[] {
        Lang.T("Hardware.PeriodFine"), Lang.T("Hardware.PeriodCoarse"), Lang.T("Hardware.PeriodBFine"), Lang.T("Hardware.PeriodBCoarse"), Lang.T("Hardware.PeriodCFine"), Lang.T("Hardware.PeriodCCoarse"),
        Lang.T("Hardware.NoisePeriod"), Lang.T("Hardware.Mixer"), "Volume A", "Volume B", "Volume C", Lang.T("Hardware.EnvelopeFine"), Lang.T("Hardware.EnvelopeCoarse"),
        Lang.T("Hardware.EnvelopeShape"), Lang.T("Hardware.PortKeyboard"), "Port B",
    };

    static readonly string[] EnvelopeShapes =
    [
        "\\___", "\\___", "\\___", "\\___", "/___", "/___", "/___", "/___",
        "\\\\\\\\", "\\___", "\\/\\/", "\\‾‾‾", "////", "/‾‾‾", "/\\/\\", "/___",
    ];

    List<HardwareSection> PsgInfo()
    {
        tPSG* p = NativeCPC->PSG;
        byte Reg(int i) => p->RegisterAY.Index[i];
        List<HardwareRow> regs = [];
        for (int i = 0; i < 16; i++)
            regs.Add(new($"R{i}" + (p->reg_select == i ? " ◄" : ""), $"&{Reg(i):X2}  %{Bin(Reg(i), 8)}", PsgRegisterNames[i]));

        const double clock = 1_000_000;          // AY clock on the CPC
        byte mixer = Reg(7);
        List<HardwareRow> channels = [];
        for (int ch = 0; ch < 3; ch++)
        {
            int period = Reg(ch * 2) | (Reg(ch * 2 + 1) & 15) << 8;
            byte vol = Reg(8 + ch);
            bool tone = (mixer & (1 << ch)) == 0, noise = (mixer & (8 << ch)) == 0;
            string volume = (vol & 0x10) != 0 ? Lang.T("Hardware.Envelope2") : $"{vol & 15}";
            channels.Add(new(Lang.F("Hardware.Channel3", (char)('A' + ch)), Lang.F("Hardware.Period", period),
                Lang.F("Hardware.ToneNoiseVolume", (period > 0 ? $"{clock / (16 * period):F1} Hz" : "-"), (tone ? Lang.T("Hardware.Yes") : Lang.T("Hardware.No")), (noise ? Lang.T("Hardware.Yes") : Lang.T("Hardware.No")), volume))
            {
                Channel = ch
            });
        }
        int noisePeriod = Reg(6) & 31;
        int envPeriod = Reg(11) | Reg(12) << 8;
        List<HardwareRow> other =
        [
            new(Lang.T("Hardware.Noise"), Lang.F("Hardware.Period2", noisePeriod), noisePeriod > 0 ? $"{clock / (16 * noisePeriod):F0} Hz" : ""),
            new(Lang.T("Hardware.Envelope"), Lang.F("Hardware.Period2", envPeriod), (envPeriod > 0 ? $"{clock / (256.0 * envPeriod):F2} Hz" : "-") + Lang.F("Hardware.Shape", Reg(13) & 15, EnvelopeShapes[Reg(13) & 15])),
            new("Port A", (mixer & 0x40) != 0 ? Lang.T("Hardware.Output") : Lang.T("Hardware.Input2"), Lang.T("Hardware.KeyboardReadR14")),
            new(Lang.T("Hardware.Function"), PsgFunctions[p->control & 3], Lang.T("Hardware.BC1BDIRCommandFromPPI")),
        ];
        return [new(Lang.T("Hardware.Registers"), regs), new(Lang.T("Hardware.Channels"), channels), new(Lang.T("Hardware.NoiseEnvelope"), other)];
    }

    // ------------------------------------------------------------------ FDC µPD765
    static string FdcCommandName(uint cmd) => (cmd & 0x1F) switch
    {
        2 => "Read Track",
        3 => "Specify",
        4 => "Sense Drive Status",
        5 => "Write Data",
        6 => "Read Data",
        7 => "Recalibrate",
        8 => "Sense Interrupt Status",
        9 => "Write Deleted Data",
        10 => "Read ID",
        12 => "Read Deleted Data",
        13 => "Format Track",
        15 => "Seek",
        17 => "Scan Equal",
        25 => "Scan Low or Equal",
        30 => "Scan High or Equal",
        _ => Lang.T("Hardware.Invalid"),
    };

    static string Flags(uint value, params (int Bit, string Name)[] flags)
    {
        List<string> names = [];
        foreach ((int bit, string name) in flags)
            if ((value & (1u << bit)) != 0)
                names.Add(name);
        return names.Count == 0 ? "-" : string.Join(" ", names);
    }

    List<HardwareSection> FdcInfo()
    {
        tFDC* f = NativeCPC->FDC;
        uint msr = f->main_status_register;
        string phase = f->phase switch
        {
            Native.CMD_PHASE => Lang.T("Hardware.Command2"),
            Native.EXEC_PHASE => Lang.T("Hardware.Execution"),
            Native.RESULT_PHASE => Lang.T("Hardware.Result"),
            _ => $"{f->phase}",
        };
        List<HardwareRow> state =
        [
            new("Phase", phase, f->phase == Native.CMD_PHASE ? Lang.F("Hardware.CommandByteSReceived", f->byte_count) : ""),
            new(Lang.T("Hardware.Motor"), f->motor != 0 ? Lang.T("Hardware.Running2") : Lang.T("Scripts.Stopped"), "&FA7E"),
            new("MSR (&FB7E)", $"&{msr & 0xFF:X2}  %{Bin(msr & 0xFF, 8)}",
                Flags(msr, (7, "RQM"), (6, "DIO"), (5, "EXM"), (4, "CB"), (1, Lang.T("Hardware.BBusy")), (0, Lang.T("Hardware.Busy")))),
            new(Lang.T("Hardware.Command"), $"&{f->command[0] & 0xFF:X2}", FdcCommandName(f->command[0])
                + ((f->command[0] & 0xE0) != 0 ? " " + Flags(f->command[0], (7, "MT"), (6, "MFM"), (5, "SK")) : "")),
        ];
        StringBuilder cmd = new();
        for (int i = 0; i < 9; i++)
            cmd.Append($"{f->command[i] & 0xFF:X2} ");
        StringBuilder res = new();
        for (int i = 0; i < 7; i++)
            res.Append($"{f->result[i] & 0xFF:X2} ");
        state.Add(new(Lang.T("Hardware.CommandBytes"), cmd.ToString().Trim(), Lang.T("Hardware.CommandParametersReadDataCmdDriveCHR")));
        state.Add(new(Lang.T("Hardware.ResultBytes"), res.ToString().Trim(), Lang.T("Hardware.DependsCommandReadDataST0ST1ST2CHRN")));

        uint st0 = f->ST0_register, st1 = f->ST1_register, st2 = f->ST2_register, st3 = f->ST3_register;
        string[] ic = [Lang.T("Hardware.Normal"), Lang.T("Hardware.Abnormal"), Lang.T("Hardware.InvalidCommand"), Lang.T("Hardware.DriveChanged")];
        List<HardwareRow> status =
        [
            new("ST0", $"&{st0 & 0xFF:X2}", Lang.F("Hardware.End", ic[(st0 >> 6) & 3]) + ((st0 & 0x3C) != 0 ? Flags(st0, (5, "SE"), (4, "EC"), (3, "NR"), (2, "HD")) + ", " : "") + Lang.F("Hardware.Drive", (char)('A' + (st0 & 3)))),
            new("ST1", $"&{st1 & 0xFF:X2}", Flags(st1, (7, Lang.T("Hardware.ENEndTrack")), (5, Lang.T("Hardware.DECRCError")), (4, "OR"), (2, Lang.T("Hardware.NDNoData")), (1, Lang.T("Hardware.NWProtected")), (0, Lang.T("Hardware.MANoMark")))),
            new("ST2", $"&{st2 & 0xFF:X2}", Flags(st2, (6, Lang.T("Hardware.CMDeleted")), (5, Lang.T("Hardware.DDDataCRCError")), (4, Lang.T("Hardware.WCWrongTrack")), (3, "SH"), (2, "SN"), (1, "BC"), (0, "MD"))),
            new("ST3", $"&{st3 & 0xFF:X2}", Flags(st3, (7, "FT"), (6, Lang.T("Hardware.WPProtected")), (5, Lang.T("Hardware.RYReady")), (4, Lang.T("Hardware.T0Track0")), (3, Lang.T("Hardware.TSDoubleSided")), (2, "HD"))),
        ];
        List<HardwareRow> drives = [];
        for (int n = 0; n < 2; n++)
        {
            tDrive* d = n == 0 ? f->DriveA : f->DriveB;
            string name = n == 0 ? Lang.T("Main.Drive") : Lang.T("Main.DriveB");
            if (d == null)
                continue;
            bool present = d->tracks > 0;
            drives.Add(new(name + (f->active_drive == d ? " ◄" : ""),
                present ? Lang.F("Hardware.TrackSide", d->current_track, d->current_side) : Lang.T("Hardware.Empty"),
                present ? Lang.F("Hardware.TracksSideS", d->tracks, d->sides + (d->sides <= 1 ? 1 : 0), (d->write_protected != 0 ? Lang.T("Hardware.Protected") : ""), (d->altered != 0 ? Lang.T("Hardware.Modified") : "")) : Lang.T("Hardware.NoDisk")));
        }
        return [new(Lang.T("Disk.State"), state), new(Lang.T("Hardware.StatusRegisters"), status), new(Lang.T("Hardware.Drives"), drives)];
    }

    // ------------------------------------------------------------------ ASIC (CPC+)
    List<HardwareSection> AsicInfo()
    {
        if (!IsPlus || NativeCPC->ASIC == null || NativeCPC->ASIC->RegisterPage == null)
            return [new("ASIC", [new(Lang.T("Hardware.Absent"), "", Lang.T("Hardware.ASICExistsOnlyCPCGX4000"))])];
        tASIC* a = NativeCPC->ASIC;
        byte* page = a->RegisterPage;          // &4000-&7FFF when the register page is connected
        byte P(int addr) => page[addr - 0x4000];

        List<HardwareRow> state =
        [
            new(Lang.T("Hardware.Lock"), a->locked != 0 ? Lang.T("Hardware.Locked") : Lang.T("Hardware.Unlocked"), Lang.T("Hardware.CPCFunctionsAvailableAfterUnlocking")),
            new(Lang.T("Hardware.RegisterPage"), a->registerPageOn != 0 ? Lang.T("Hardware.Connected") : Lang.T("Hardware.NotConnected"), "&4000-&7FFF (RMR2 &7FB8)"),
            new("PRI (&6800)", $"{P(0x6800)}", P(0x6800) != 0 ? Lang.F("Hardware.InterruptLine", P(0x6800)) : Lang.T("Hardware.NormalInterruptsEvery52Lines")),
            new("SPLT (&6801)", $"{P(0x6801)}", P(0x6801) != 0 ? Lang.F("Hardware.ScreenSplitLine", P(0x6801)) : Lang.T("Hardware.NoScreenSplit")),
            new("SSA (&6802)", $"&{P(0x6802) << 8 | P(0x6803):X4}", Lang.T("Hardware.AddressSecondPartScreenR12R13Format")),
            new("SSCR (&6804)", $"&{P(0x6804):X2}", Lang.F("Hardware.FineScrollingHorizontalVertical", P(0x6804) & 15, (P(0x6804) >> 4) & 7, ((P(0x6804) & 0x80) != 0 ? Lang.T("Hardware.ExtendedBorder") : ""))),
            new("IVR (&6805)", $"&{P(0x6805):X2}", Lang.T("Hardware.InterruptVectorIM2")),
        ];

        List<HardwareRow> dma = [];
        byte dcsr = P(0x6C0F);
        tDMAChannel* ch = &a->dma_ch_0;
        for (int i = 0; i < 3; i++, ch++)
            dma.Add(new(Lang.F("Hardware.Channel2", i), (dcsr & (1 << i)) != 0 ? Lang.F("Hardware.On2", ch->current_address) : Lang.F("Hardware.Stopped", P(0x6C00 + i * 4 + 1) << 8 | P(0x6C00 + i * 4)),
                Lang.F("Hardware.DividerLoopsPause", P(0x6C02 + i * 4), ch->loops, ch->pause_ticks, ((dcsr & (0x40 >> i)) != 0 ? Lang.T("Hardware.InterruptRequested") : "")))
            {
                Dma = i
            });
        dma.Add(new("DCSR (&6C0F)", $"&{dcsr:X2}  %{Bin(dcsr, 8)}", Lang.T("Hardware.ControlStateDMAChannels")));

        List<HardwareRow> sprites = [];
        for (int s = 0; s < 16; s++)
        {
            int baseAddr = 0x6000 + s * 8;
            short x = (short)(P(baseAddr) | P(baseAddr + 1) << 8), y = (short)(P(baseAddr + 2) | P(baseAddr + 3) << 8);
            byte mag = P(baseAddr + 4);
            int mx = (mag >> 2) & 3, my = mag & 3;
            sprites.Add(new($"Sprite {s}", mx == 0 || my == 0 ? Lang.T("Hardware.Invisible") : $"x {x,4}  y {y,4}", Lang.F("Hardware.MagnificationXY", (mx == 0 ? 0 : 1 << (mx - 1)), (my == 0 ? 0 : 1 << (my - 1))))
            {
                Sprite = s
            });
        }

        List<HardwareRow> colours = [];
        for (int i = 0; i < 32; i++)
        {
            int lo = P(0x6400 + i * 2), hi = P(0x6401 + i * 2);
            int r = lo >> 4, b = lo & 15, g = hi & 15;
            string name = i < 16 ? Lang.F("Hardware.Pen", i) : i == 16 ? Lang.T("Hardware.Border") : Lang.F("Hardware.SpriteColour", i - 16);
            colours.Add(new(name, $"&{(g << 8) | (r << 4) | b:X3}", Lang.F("Hardware.GreenRedBlue", g, r, b), (r * 17) << 16 | (g * 17) << 8 | b * 17)
            {
                AsicColour = i
            });
        }
        return [new(Lang.T("Hardware.Registers"), state), new(Lang.T("Hardware.DMASound"), dma), new("Sprites", sprites) { ShowSprites = true }, new(Lang.T("Hardware.Palette12Bits"), colours)];
    }
}
