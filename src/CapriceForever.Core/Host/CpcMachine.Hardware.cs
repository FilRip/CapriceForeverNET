// CapriceForever.Core - State of the CPC chips for the "Outils" windows: CRTC, Gate Array, PPI, PSG, FDC, ASIC.
// Read only, called on the emulation thread. Texts in French (shown as is by the user interface).
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Core.Host;

public enum HardwareComponent { Crtc, GateArray, Ppi, Psg, Fdc, Asic }

/// <summary>One line: name, value, explanation; Color = 0xRRGGBB to show a colour sample.</summary>
public sealed record HardwareRow(string Name, string Value, string Detail = "", int? Color = null)
{
    /// <summary>Register that the "-" and "+" buttons change (null: no buttons).</summary>
    public int? Adjust { get; init; }

    /// <summary>Gate Array pen (0-15, 16 = border) whose colour can be chosen by a click (null: none).</summary>
    public int? Ink { get; init; }

    /// <summary>PSG channel (0-2) of the line: button to mute it and vu-meter (null: none).</summary>
    public int? Channel { get; init; }

    /// <summary>DMA channel (0-2) of the ASIC: button to mute it and vu-meter (null: none).</summary>
    public int? Dma { get; init; }

    /// <summary>Sprite (0-15) of the ASIC: button to hide it on the screen (null: none).</summary>
    public int? Sprite { get; init; }

    /// <summary>Colour of the ASIC palette (0-31) that a click changes with red/green/blue bars (null: none).</summary>
    public int? AsicColour { get; init; }
}

public sealed record HardwareSection(string Title, List<HardwareRow> Rows)
{
    /// <summary>The images of the 16 sprites are shown on the right of this section.</summary>
    public bool ShowSprites { get; init; }
}

public unsafe partial class CpcMachine
{
    /// <summary>RGB of the 32 hardware colours of the Gate Array (number sent to &amp;7Fxx, bits 0-4).</summary>
    public static readonly int[] HardwareColors =
    {
        0x808080, 0x808080, 0x00FF80, 0xFFFF80, 0x000080, 0xFF0080, 0x008080, 0xFF8080,
        0xFF0080, 0xFFFF80, 0xFFFF00, 0xFFFFFF, 0xFF0000, 0xFF00FF, 0xFF8000, 0xFF80FF,
        0x000080, 0x00FF80, 0x00FF00, 0x00FFFF, 0x000000, 0x0000FF, 0x008000, 0x0080FF,
        0x800080, 0x80FF80, 0x80FF00, 0x80FFFF, 0x800000, 0x8000FF, 0x808000, 0x8080FF,
    };

    /// <summary>Firmware (BASIC INK) number of each hardware colour.</summary>
    public static readonly int[] HardwareToFirmware =
    {
        13, 13, 19, 25, 1, 7, 10, 16, 7, 25, 24, 26, 6, 8, 15, 17,
        1, 19, 18, 20, 0, 2, 9, 11, 4, 22, 21, 23, 3, 5, 12, 14,
    };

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
        var sb = new StringBuilder(bits);
        for (int i = bits - 1; i >= 0; i--) sb.Append(((v >> i) & 1) != 0 ? '1' : '0');
        return sb.ToString();
    }

    static string YesNo(bool b) => b ? "oui" : "non";

    // ------------------------------------------------------------------ CRTC
    static readonly (string Name, string Detail)[] CrtcRegisters =
    {
        ("R0", "Nombre total de caractères par ligne - 1"),
        ("R1", "Caractères affichés par ligne"),
        ("R2", "Position de la synchro horizontale"),
        ("R3", "Largeurs des synchros (VSYNC : bits 7-4, HSYNC : bits 3-0)"),
        ("R4", "Nombre total de lignes de caractères - 1"),
        ("R5", "Ajustement vertical (lignes de balayage)"),
        ("R6", "Lignes de caractères affichées"),
        ("R7", "Position de la synchro verticale"),
        ("R8", "Entrelacement et décalage"),
        ("R9", "Lignes de balayage par caractère - 1"),
        ("R10", "Début du curseur"),
        ("R11", "Fin du curseur"),
        ("R12", "Adresse de début (poids fort)"),
        ("R13", "Adresse de début (poids faible)"),
        ("R14", "Position du curseur (poids fort)"),
        ("R15", "Position du curseur (poids faible)"),
        ("R16", "Crayon optique (poids fort)"),
        ("R17", "Crayon optique (poids faible)"),
    };

    static readonly string[] CrtcTypes =
    {
        "0 : Hitachi HD6845S / UMC UM6845", "1 : UMC UM6845R", "2 : Motorola MC6845", "3 : AMS40489 (CPC+, ASIC)",
        "4 : AMS40226 (Pre-ASIC)",
    };

    /// <summary>Bits really kept by each CRTC register R0-R15 (the value wraps inside them).</summary>
    static readonly uint[] CrtcMasks = { 0xFF, 0xFF, 0xFF, 0xFF, 0x7F, 0x1F, 0x7F, 0x7F, 0xFF, 0x1F, 0x7F, 0x1F, 0x3F, 0xFF, 0x3F, 0xFF };

    /// <summary>
    /// Adds <paramref name="delta"/> to a CRTC register (R0-R15), as an OUT &amp;BDxx would do, without changing
    /// the register selected by the program. Returns the new value.
    /// </summary>
    public uint AdjustCrtcRegister(int register, int delta)
    {
        if (register < 0 || register > 15) return 0;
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
        var regs = new List<HardwareRow>();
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
                     { Adjust = i < 16 ? i : null });
        }

        uint start = ((R(12) & 0x3F) << 8) | R(13);
        uint page = (start >> 12) & 3;
        uint screen = (page << 14) | ((start & 0x3FF) << 1);
        bool overscan = (start & 0x0C00) == 0x0C00;
        uint linesPerChar = R(9) + 1;
        uint totalLines = (R(4) + 1) * linesPerChar + R(5);
        uint lineUs = R(0) + 1;
        double frameUs = (double)totalLines * lineUs;
        var derived = new List<HardwareRow>
        {
            new("Type", $"{NativeCPC->crtc_type}", NativeCPC->crtc_type < CrtcTypes.Length ? CrtcTypes[NativeCPC->crtc_type][4..] : "CRTC émulé"),
            new("Registre choisi", $"R{c->reg_select}", "Dernier registre sélectionné par &BCxx"),
            new("Écran", $"&{screen:X4}", $"Adresse de début de l'écran (bloc &{page << 14:X4}{(overscan ? ", 32 Ko : overscan" : "")})"),
            new("Taille visible", $"{R(1)} x {R(6)} car.", $"{R(1) * 2} octets par ligne, {R(6) * linesPerChar} lignes de balayage"),
            new("Image", $"{totalLines} lignes", frameUs > 0 ? $"{lineUs} µs par ligne, {frameUs:F0} µs par image ({1e6 / frameUs:F2} Hz)" : ""),
            new("Curseur", $"&{((R(14) & 0x3F) << 8) | R(15):X4}", $"Lignes {R(10) & 31} à {R(11) & 31}"),
        };

        var counters = new List<HardwareRow>
        {
            new("HCC", $"{c->char_count}", "Compteur de caractères (position horizontale)"),
            new("VCC", $"{c->line_count}", "Compteur de lignes de caractères"),
            new("VLC", $"{c->raster_count}", "Ligne de balayage dans le caractère"),
            new("Ajust. vertical", c->flag_invta != 0 ? $"{c->vt_adjust_count}" : "-", "Compteur de l'ajustement vertical (R5)"),
            new("HSYNC", c->flags1.inHSYNC != 0 ? $"en cours ({c->hsw_count}/{c->hsw})" : "non", "Synchro horizontale"),
            new("VSYNC", c->flag_invsync != 0 ? $"en cours ({c->vsw_count}/{c->vsw})" : "non", "Synchro verticale (VBL)"),
            new("Affichage", c->flags1.dt.DISPTIMG != 0 && c->flags1.dt.HDSPTIMG != 0 ? "oui" : "bord", "Zone affichée ou bord"),
            new("MA", $"&{c->addr & 0x3FFF:X4}", "Adresse mémoire du CRTC en cours"),
        };
        return new() { new("Registres", regs), new("Configuration", derived), new("Position du balayage", counters) };
    }

    // ------------------------------------------------------------------ Gate Array
    static readonly string[] ModeNames = { "160 x 200, 16 couleurs", "320 x 200, 4 couleurs", "640 x 200, 2 couleurs", "160 x 200, 4 couleurs (non documenté)" };

    static readonly string[] RamConfigs =
    {
        "0 1 2 3 (normal)", "0 1 2 7", "4 5 6 7", "0 3 2 7", "0 4 2 3", "0 5 2 3", "0 6 2 3", "0 7 2 3",
    };

    /// <summary>Hardware colour of each firmware colour (INK 0-26).</summary>
    public static readonly int[] FirmwareToHardware =
    {
        20, 4, 21, 28, 24, 29, 12, 5, 13, 22, 6, 23, 30, 0, 31, 14, 7, 15, 18, 2, 19, 26, 25, 27, 10, 3, 11,
    };

    /// <summary>
    /// Gives a hardware colour (0-31) to a pen (0-15, 16 = border) at once, as OUT &amp;7Fxx would do,
    /// without changing the pen selected by the program. On the CPC+ the ASIC palette follows.
    /// </summary>
    public void SetInk(int pen, int hardwareColor)
    {
        if (pen < 0 || pen > 16) return;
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
                if (p == pen) continue;
                ushort offset = (ushort)(p == 16 ? 0 : p + 1);
                uint hw = ga->ink_values[p] & 31;
                if ((PeekZ80((ushort)(table + offset)) & 31) == hw || (PeekZ80((ushort)(table + 17 + offset)) & 31) == hw) matches++;
            }
            if (matches < 15) continue;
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
        var config = new List<HardwareRow>
        {
            new("Mode écran", $"{ga->scr_mode}", ModeNames[ga->scr_mode & 3]
                + (ga->requested_scr_mode != ga->scr_mode ? $" (mode {ga->requested_scr_mode} à la prochaine HSYNC)" : "")),
            new("&7Fxx RMR", $"&{rom & 0xFF:X2}  %{Bin(rom & 0xFF, 8)}", "Mode, ROM basse (bit 2), ROM haute (bit 3), remise à zéro interruptions (bit 4)"),
            new("ROM basse", (rom & 4) == 0 ? "active" : "coupée", "&0000-&3FFF"),
            new("ROM haute", (rom & 8) == 0 ? $"active (ROM {ga->upper_ROM})" : $"coupée (ROM {ga->upper_ROM} choisie)", "&C000-&FFFF, choix par &DFxx"),
            new("&7Fxx MMR", $"&{ram & 0xFF:X2}", $"Configuration RAM {ram & 7} : blocs {RamConfigs[ram & 7]}"
                + ((ram >> 3 & 7) != 0 ? $", banque de 64 Ko n° {ram >> 3 & 7}" : "")),
            new("Stylo choisi", ga->pen == 16 ? "bord" : $"{ga->pen}", "Dernier stylo sélectionné par &7Fxx"),
        };
        var mapping = new List<HardwareRow>();
        for (int b = 0; b < 4; b++) mapping.Add(new($"&{b << 14:X4}", MappingAt((ushort)(b << 14)), $"Lecture par le Z80 de &{b << 14:X4} à &{(b << 14) + 0x3FFF:X4}"));

        var interrupts = new List<HardwareRow>
        {
            new("Compteur R52", $"{ga->sl_count}", "Lignes depuis la dernière interruption (interruption à 52)"),
            new("HSYNC après VSYNC", $"{ga->hs_count}", "Resynchronisation des interruptions sur le VBL"),
        };

        var inks = new List<HardwareRow>();
        for (int i = 0; i < 17; i++)
        {
            uint hw = ga->ink_values[i] & 31;
            inks.Add(new(i == 16 ? "Bord" : $"Stylo {i}", $"&{hw:X2}", $"couleur matérielle {hw}, INK {HardwareToFirmware[hw]}", HardwareColors[hw]) { Ink = i });
        }
        return new() { new("Configuration", config), new("Mémoire vue par le Z80", mapping), new("Interruptions", interrupts), new("Couleurs", inks) };
    }

    // ------------------------------------------------------------------ PPI 8255
    static readonly string[] Brands = { "Isp", "Triumph", "Saisho", "Solavox", "Awa", "Schneider", "Orion", "Amstrad" };
    static readonly string[] PsgFunctions = { "inactif", "lecture", "écriture", "choix du registre" };

    List<HardwareSection> PpiInfo()
    {
        tPPI* p = NativeCPC->PPI;
        uint ctrl = p->control, cc = p->portC;
        // port B is an input: the value the Z80 reads (same computation as the engine)
        uint b = (uint)(Native.ppi_get_tape_level(NativeCPC) | (Native.printer_getbusy(NativeCPC->Printer) != 0 ? 0x40 : 0)
                        | (NativeCPC->jumpers & 0x1E) | (NativeCPC->CRTC->flag_invsync != 0 ? 1 : 0));
        var ports = new List<HardwareRow>
        {
            new("Port A (&F4xx)", $"&{p->portA & 0xFF:X2}  %{Bin(p->portA & 0xFF, 8)}", "Bus de données du PSG" + ((ctrl & 0x10) != 0 ? " (entrée)" : " (sortie)")),
            new("Port B (&F5xx)", $"&{b & 0xFF:X2}  %{Bin(b & 0xFF, 8)}", "Entrée : VBL, marque, 50/60 Hz, imprimante, cassette"),
            new("Port C (&F6xx)", $"&{cc & 0xFF:X2}  %{Bin(cc & 0xFF, 8)}", "Sortie : clavier, moteur, cassette, PSG"),
            new("Contrôle (&F7xx)", $"&{ctrl & 0xFF:X2}  %{Bin(ctrl & 0xFF, 8)}",
                (ctrl & 0x80) != 0 ? $"Port A en {((ctrl & 0x10) != 0 ? "entrée" : "sortie")}, port B en {((ctrl & 2) != 0 ? "entrée" : "sortie")}, port C en sortie" : ""),
        };
        var portB = new List<HardwareRow>
        {
            new("Bit 0 VSYNC", (b & 1) != 0 ? "1" : "0", "Synchro verticale du CRTC en cours"),
            new("Bits 1-3 marque", $"{(b >> 1) & 7}", Brands[(b >> 1) & 7] + " (cavaliers LK1-LK3)"),
            new("Bit 4 fréquence", (b & 0x10) != 0 ? "1" : "0", (b & 0x10) != 0 ? "50 Hz" : "60 Hz"),
            new("Bit 5 /EXP", (b & 0x20) != 0 ? "1" : "0", "Connecteur d'extension"),
            new("Bit 6 imprimante", (b & 0x40) != 0 ? "1" : "0", (b & 0x40) != 0 ? "occupée ou absente" : "prête"),
            new("Bit 7 cassette", (b & 0x80) != 0 ? "1" : "0", "Lecture cassette"),
        };
        var portC = new List<HardwareRow>
        {
            new("Bits 0-3 clavier", $"{cc & 15}", "Ligne de la matrice du clavier lue par le PSG"),
            new("Bit 4 moteur", (cc & 0x10) != 0 ? "1" : "0", (cc & 0x10) != 0 ? "moteur cassette en marche" : "moteur cassette arrêté"),
            new("Bit 5 cassette", (cc & 0x20) != 0 ? "1" : "0", "Écriture cassette"),
            new("Bits 6-7 PSG", $"{(cc >> 6) & 3}", "BC1/BDIR : " + PsgFunctions[(cc >> 6) & 3]),
        };
        return new() { new("Ports", ports), new("Port B", portB), new("Port C", portC) };
    }

    // ------------------------------------------------------------------ PSG AY-3-8912
    static readonly string[] PsgRegisterNames =
    {
        "Période A (fin)", "Période A (grossier)", "Période B (fin)", "Période B (grossier)", "Période C (fin)", "Période C (grossier)",
        "Période du bruit", "Mixeur", "Volume A", "Volume B", "Volume C", "Enveloppe (fin)", "Enveloppe (grossier)",
        "Forme d'enveloppe", "Port A (clavier)", "Port B",
    };

    static readonly string[] EnvelopeShapes =
    {
        "\\___", "\\___", "\\___", "\\___", "/___", "/___", "/___", "/___",
        "\\\\\\\\", "\\___", "\\/\\/", "\\‾‾‾", "////", "/‾‾‾", "/\\/\\", "/___",
    };

    List<HardwareSection> PsgInfo()
    {
        tPSG* p = NativeCPC->PSG;
        byte Reg(int i) => p->RegisterAY.Index[i];
        var regs = new List<HardwareRow>();
        for (int i = 0; i < 16; i++)
            regs.Add(new($"R{i}" + (p->reg_select == i ? " ◄" : ""), $"&{Reg(i):X2}  %{Bin(Reg(i), 8)}", PsgRegisterNames[i]));

        const double clock = 1_000_000;          // AY clock on the CPC
        byte mixer = Reg(7);
        var channels = new List<HardwareRow>();
        for (int ch = 0; ch < 3; ch++)
        {
            int period = Reg(ch * 2) | (Reg(ch * 2 + 1) & 15) << 8;
            byte vol = Reg(8 + ch);
            bool tone = (mixer & (1 << ch)) == 0, noise = (mixer & (8 << ch)) == 0;
            string volume = (vol & 0x10) != 0 ? "enveloppe" : $"{vol & 15}";
            channels.Add(new($"Voie {(char)('A' + ch)}", $"période {period,4}",
                $"{(period > 0 ? $"{clock / (16 * period):F1} Hz" : "-")}, son {(tone ? "oui" : "non")}, bruit {(noise ? "oui" : "non")}, volume {volume}") { Channel = ch });
        }
        int noisePeriod = Reg(6) & 31;
        int envPeriod = Reg(11) | Reg(12) << 8;
        var other = new List<HardwareRow>
        {
            new("Bruit", $"période {noisePeriod}", noisePeriod > 0 ? $"{clock / (16 * noisePeriod):F0} Hz" : ""),
            new("Enveloppe", $"période {envPeriod}", (envPeriod > 0 ? $"{clock / (256.0 * envPeriod):F2} Hz" : "-") + $", forme {Reg(13) & 15} {EnvelopeShapes[Reg(13) & 15]}"),
            new("Port A", (mixer & 0x40) != 0 ? "sortie" : "entrée", "Lecture du clavier (R14)"),
            new("Fonction", PsgFunctions[p->control & 3], "Commande BC1/BDIR venant du PPI"),
        };
        return new() { new("Registres", regs), new("Voies", channels), new("Bruit et enveloppe", other) };
    }

    // ------------------------------------------------------------------ FDC µPD765
    static string FdcCommandName(uint cmd) => (cmd & 0x1F) switch
    {
        2 => "Read Track", 3 => "Specify", 4 => "Sense Drive Status", 5 => "Write Data", 6 => "Read Data",
        7 => "Recalibrate", 8 => "Sense Interrupt Status", 9 => "Write Deleted Data", 10 => "Read ID",
        12 => "Read Deleted Data", 13 => "Format Track", 15 => "Seek", 17 => "Scan Equal",
        25 => "Scan Low or Equal", 30 => "Scan High or Equal", _ => "Invalide",
    };

    static string Flags(uint value, params (int Bit, string Name)[] flags)
    {
        var names = new List<string>();
        foreach (var (bit, name) in flags) if ((value & (1u << bit)) != 0) names.Add(name);
        return names.Count == 0 ? "-" : string.Join(" ", names);
    }

    List<HardwareSection> FdcInfo()
    {
        tFDC* f = NativeCPC->FDC;
        uint msr = f->main_status_register;
        string phase = f->phase switch
        {
            Native.CMD_PHASE => "commande", Native.EXEC_PHASE => "exécution", Native.RESULT_PHASE => "résultat", _ => $"{f->phase}",
        };
        var state = new List<HardwareRow>
        {
            new("Phase", phase, f->phase == Native.CMD_PHASE ? $"{f->byte_count} octet(s) de commande reçu(s)" : ""),
            new("Moteur", f->motor != 0 ? "en marche" : "arrêté", "&FA7E"),
            new("MSR (&FB7E)", $"&{msr & 0xFF:X2}  %{Bin(msr & 0xFF, 8)}",
                Flags(msr, (7, "RQM"), (6, "DIO"), (5, "EXM"), (4, "CB"), (1, "B occupé"), (0, "A occupé"))),
            new("Commande", $"&{f->command[0] & 0xFF:X2}", FdcCommandName(f->command[0])
                + ((f->command[0] & 0xE0) != 0 ? " " + Flags(f->command[0], (7, "MT"), (6, "MFM"), (5, "SK")) : "")),
        };
        var cmd = new StringBuilder();
        for (int i = 0; i < 9; i++) cmd.Append($"{f->command[i] & 0xFF:X2} ");
        var res = new StringBuilder();
        for (int i = 0; i < 7; i++) res.Append($"{f->result[i] & 0xFF:X2} ");
        state.Add(new("Octets de commande", cmd.ToString().Trim(), "Commande et paramètres (Read Data : cmd lecteur C H R N EOT GPL DTL)"));
        state.Add(new("Octets de résultat", res.ToString().Trim(), "Selon la commande (Read Data : ST0 ST1 ST2 C H R N)"));

        uint st0 = f->ST0_register, st1 = f->ST1_register, st2 = f->ST2_register, st3 = f->ST3_register;
        string[] ic = { "normal", "anormal", "commande invalide", "lecteur changé" };
        var status = new List<HardwareRow>
        {
            new("ST0", $"&{st0 & 0xFF:X2}", $"fin : {ic[(st0 >> 6) & 3]}, " + ((st0 & 0x3C) != 0 ? Flags(st0, (5, "SE"), (4, "EC"), (3, "NR"), (2, "HD")) + ", " : "") + $"lecteur {(char)('A' + (st0 & 3))}"),
            new("ST1", $"&{st1 & 0xFF:X2}", Flags(st1, (7, "EN fin de piste"), (5, "DE erreur CRC"), (4, "OR"), (2, "ND pas de données"), (1, "NW protégé"), (0, "MA pas de marque"))),
            new("ST2", $"&{st2 & 0xFF:X2}", Flags(st2, (6, "CM effacé"), (5, "DD erreur CRC données"), (4, "WC mauvaise piste"), (3, "SH"), (2, "SN"), (1, "BC"), (0, "MD"))),
            new("ST3", $"&{st3 & 0xFF:X2}", Flags(st3, (7, "FT"), (6, "WP protégé"), (5, "RY prêt"), (4, "T0 piste 0"), (3, "TS double face"), (2, "HD"))),
        };
        var drives = new List<HardwareRow>();
        for (int n = 0; n < 2; n++)
        {
            tDrive* d = n == 0 ? f->DriveA : f->DriveB;
            string name = n == 0 ? "Lecteur A" : "Lecteur B";
            if (d == null) continue;
            bool present = d->tracks > 0;
            drives.Add(new(name + (f->active_drive == d ? " ◄" : ""),
                present ? $"piste {d->current_track,2}, face {d->current_side}" : "vide",
                present ? $"{d->tracks} pistes, {d->sides + (d->sides <= 1 ? 1 : 0)} face(s){(d->write_protected != 0 ? ", protégée" : "")}{(d->altered != 0 ? ", modifiée" : "")}" : "pas de disquette"));
        }
        return new() { new("État", state), new("Registres d'état", status), new("Lecteurs", drives) };
    }

    // ------------------------------------------------------------------ ASIC (CPC+)
    List<HardwareSection> AsicInfo()
    {
        if (!IsPlus || NativeCPC->ASIC == null || NativeCPC->ASIC->RegisterPage == null)
            return new() { new("ASIC", new() { new("Absent", "", "L'ASIC n'existe que sur les CPC+ et la GX4000.") }) };
        tASIC* a = NativeCPC->ASIC;
        byte* page = a->RegisterPage;          // &4000-&7FFF when the register page is connected
        byte P(int addr) => page[addr - 0x4000];

        var state = new List<HardwareRow>
        {
            new("Verrou", a->locked != 0 ? "verrouillé" : "déverrouillé", "Fonctions CPC+ accessibles après la séquence de déverrouillage"),
            new("Page de registres", a->registerPageOn != 0 ? "connectée" : "non connectée", "&4000-&7FFF (RMR2 &7FB8)"),
            new("PRI (&6800)", $"{P(0x6800)}", P(0x6800) != 0 ? $"Interruption à la ligne {P(0x6800)}" : "Interruptions normales (toutes les 52 lignes)"),
            new("SPLT (&6801)", $"{P(0x6801)}", P(0x6801) != 0 ? $"Écran coupé à la ligne {P(0x6801)}" : "Pas de coupure d'écran"),
            new("SSA (&6802)", $"&{P(0x6802) << 8 | P(0x6803):X4}", "Adresse de la seconde partie de l'écran (format R12/R13)"),
            new("SSCR (&6804)", $"&{P(0x6804):X2}", $"Défilement fin : horizontal {P(0x6804) & 15}, vertical {(P(0x6804) >> 4) & 7}{((P(0x6804) & 0x80) != 0 ? ", bord étendu" : "")}"),
            new("IVR (&6805)", $"&{P(0x6805):X2}", "Vecteur d'interruption (IM 2)"),
        };

        var dma = new List<HardwareRow>();
        byte dcsr = P(0x6C0F);
        tDMAChannel* ch = &a->dma_ch_0;
        for (int i = 0; i < 3; i++, ch++)
            dma.Add(new($"Canal {i}", (dcsr & (1 << i)) != 0 ? $"actif &{ch->current_address:X4}" : $"arrêté &{P(0x6C00 + i * 4 + 1) << 8 | P(0x6C00 + i * 4):X4}",
                $"diviseur {P(0x6C02 + i * 4)}, boucles {ch->loops}, pause {ch->pause_ticks}{((dcsr & (0x40 >> i)) != 0 ? ", interruption demandée" : "")}") { Dma = i });
        dma.Add(new("DCSR (&6C0F)", $"&{dcsr:X2}  %{Bin(dcsr, 8)}", "Contrôle et état des canaux DMA"));

        var sprites = new List<HardwareRow>();
        for (int s = 0; s < 16; s++)
        {
            int baseAddr = 0x6000 + s * 8;
            short x = (short)(P(baseAddr) | P(baseAddr + 1) << 8), y = (short)(P(baseAddr + 2) | P(baseAddr + 3) << 8);
            byte mag = P(baseAddr + 4);
            int mx = (mag >> 2) & 3, my = mag & 3;
            sprites.Add(new($"Sprite {s}", mx == 0 || my == 0 ? "invisible" : $"x {x,4}  y {y,4}", $"agrandissement x{(mx == 0 ? 0 : 1 << (mx - 1))} / y{(my == 0 ? 0 : 1 << (my - 1))}") { Sprite = s });
        }

        var colours = new List<HardwareRow>();
        for (int i = 0; i < 32; i++)
        {
            int lo = P(0x6400 + i * 2), hi = P(0x6401 + i * 2);
            int r = lo >> 4, b = lo & 15, g = hi & 15;
            string name = i < 16 ? $"Stylo {i}" : i == 16 ? "Bord" : $"Sprite, couleur {i - 16}";
            colours.Add(new(name, $"&{(g << 8) | (r << 4) | b:X3}", $"vert {g}, rouge {r}, bleu {b}", (r * 17) << 16 | (g * 17) << 8 | b * 17) { AsicColour = i });
        }
        return new() { new("Registres", state), new("DMA (son)", dma), new("Sprites", sprites) { ShowSprites = true }, new("Palette (12 bits)", colours) };
    }
}
