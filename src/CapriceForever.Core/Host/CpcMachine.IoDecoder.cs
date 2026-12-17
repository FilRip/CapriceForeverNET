// CapriceForever.Core - Input/output decoder (TFormINOUTEditor of the original, Outils > Éditeur d'entrées/sorties):
// what an IN or an OUT does on the CPC. The circuits are chosen by the address lines which are at 0 (A15-A14:
// Gate Array, A14: CRTC, A13: upper ROM, A12: printer, A11: PPI, A10+A7: FDC...); the explanation uses the
// current state of the circuits (pen selected by the Gate Array, register of the CRTC, of the PSG...).
using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

/// <summary>IN or OUT instruction at PC: its port and its value (written, or read now from the port).</summary>
public readonly record struct IoInstruction(ushort PC, bool IsIo, bool Output, ushort Port, byte Value, string Text);

public sealed unsafe partial class CpcMachine
{
    static readonly string[] CrtcRegisterNames =
    {
        "total horizontal", "affiché horizontal", "position de la synchro H", "largeur des synchros",
        "total vertical", "ajustement vertical", "affiché vertical", "position de la synchro V",
        "entrelacement et décalage", "dernière ligne de caractère", "début du curseur", "fin du curseur",
        "adresse de début (poids fort)", "adresse de début (poids faible)", "curseur (poids fort)", "curseur (poids faible)",
        "crayon optique (poids fort)", "crayon optique (poids faible)",
    };

    static string CrtcName(uint r) => r < CrtcRegisterNames.Length ? $"({CrtcRegisterNames[r]})" : r == 31 ? "(état)" : "(inconnu)";

    /// <summary>
    /// Value read on a port (as IN would read it). Null for the data register of the FDC, whose reading would
    /// change the state of the controller.
    /// </summary>
    public byte? ReadPort(ushort port)
    {
        if ((port & 0x0581) == 0x0101) return null;          // FDC data (A10 = 0, A7 = 0, A8 = 1, A0 = 1)
        tLittleEndianRegister r = default;
        r.UShort.l = port;
        return Native.Engine_Z80_IN_Handler(NativeCPC, r);
    }

    /// <summary>The instruction at PC if it is an IN or an OUT (PanelButtonPeekPCClick).</summary>
    public IoInstruction IoAtPc()
    {
        var z = GetZ80State();
        ushort pc = z.PC;
        byte a = (byte)(z.AF >> 8);
        byte op = PeekZ80(pc);
        byte n = PeekZ80((ushort)(pc + 1));
        switch (op)
        {
            case 0xD3: return new(pc, true, true, (ushort)(a << 8 | n), a, $"out (#{n:X2}),a");
            case 0xDB:
            {
                ushort port = (ushort)(a << 8 | n);
                return new(pc, true, false, port, ReadPort(port) ?? 0, $"in a,(#{n:X2})");
            }
            case 0xED:
            {
                ushort bc = z.BC;
                byte hl = PeekZ80(z.HL);
                string[] regs = { "b", "c", "d", "e", "h", "l", "f", "a" };
                if ((n & 0xC7) == 0x40)                               // IN r,(C)
                    return new(pc, true, false, bc, ReadPort(bc) ?? 0, $"in {regs[(n >> 3) & 7]},(c)");
                if ((n & 0xC7) == 0x41)                               // OUT (C),r
                {
                    int r = (n >> 3) & 7;
                    byte v = r switch
                    {
                        0 => (byte)(z.BC >> 8), 1 => (byte)z.BC, 2 => (byte)(z.DE >> 8), 3 => (byte)z.DE,
                        4 => (byte)(z.HL >> 8), 5 => (byte)z.HL, 6 => 0, _ => a,
                    };
                    return new(pc, true, true, bc, v, r == 6 ? "out (c),0" : $"out (c),{regs[r]}");
                }
                switch (n)
                {
                    case 0xA2: case 0xAA: case 0xB2: case 0xBA:
                        return new(pc, true, false, bc, ReadPort(bc) ?? 0, n switch { 0xA2 => "ini", 0xAA => "ind", 0xB2 => "inir", _ => "indr" });
                    case 0xA3: case 0xAB: case 0xB3: case 0xBB:
                        return new(pc, true, true, bc, hl, n switch { 0xA3 => "outi", 0xAB => "outd", 0xB3 => "otir", _ => "otdr" });
                }
                break;
            }
        }
        return new(pc, false, true, 0xFFFF, 0xFF, Disassemble(pc).Text);
    }

    /// <summary>What an OUT (or an IN) of <paramref name="value"/> on <paramref name="port"/> does (UpdateOperations).</summary>
    public List<string> DecodeIo(ushort port, byte value, bool output)
    {
        var lines = new List<string>();
        tNativeCPC* cpc = NativeCPC;
        void Block(params string[] l) { lines.AddRange(l); lines.Add(""); }

        // A15 = 0, A14 = 1: Gate Array (written only)
        if ((port & 0xC000) == 0x4000 && output)
        {
            switch ((value >> 6) & 3)
            {
                case 0: Block($"Gate Array : choix du stylo {((value & 0x10) != 0 ? "16 (bord)" : $"{value & 0x0F}")}"); break;
                case 1:
                    Block($"Gate Array : stylo {cpc->GateArray->pen} = couleur matérielle &{value & 0x1F:X2} (INK {HardwareToFirmware[value & 0x1F]})");
                    break;
                case 2:
                    Block($"Gate Array : ROM basse {((value & 0x04) != 0 ? "désactivée" : "activée")}",
                          $"Gate Array : ROM haute {((value & 0x08) != 0 ? "désactivée" : "activée")}",
                          $"Gate Array : remise à zéro du compteur d'interruptions = {((value & 0x10) != 0 ? 1 : 0)}",
                          $"Gate Array : mode {value & 3}");
                    break;
                case 3:
                    Block($"Gate Array : banque de RAM {(value >> 3) & 7}", $"Gate Array : configuration de RAM {value & 7} (&{0xC0 | value & 0x3F:X2})");
                    break;
            }
        }

        // A14 = 0: CRTC
        if ((port & 0x4000) == 0)
        {
            uint sel = cpc->CRTC->reg_select;
            int fn = (port >> 8) & 3;
            if (output)
                Block(fn switch
                {
                    0 => $"CRTC : choix du registre R{value} {(value <= 31 ? CrtcName(value) : "(inconnu)")}",
                    1 => $"CRTC : R{sel} {CrtcName(sel)} = {value} (&{value:X2})",
                    _ => "CRTC : écriture sans effet (fonction de lecture)",
                });
            else
                Block(fn switch
                {
                    3 => $"CRTC : lecture de R{sel} {CrtcName(sel)} = &{(sel < 18 ? cpc->CRTC->registers[sel] : 0):X2}",
                    2 => "CRTC : lecture de l'état",
                    _ => "CRTC : lecture sans effet (fonction d'écriture)",
                });
        }

        // A13 = 0: upper ROM
        if ((port & 0x2000) == 0)
            Block(output ? $"ROM haute : choix de la ROM {value}" : "ROM haute : lecture sans effet");

        // A12 = 0: printer
        if ((port & 0x1000) == 0)
            Block(output ? $"Imprimante : donnée &{value & 0x7F:X2}, strobe {((value & 0x80) != 0 ? "actif" : "inactif")}" : "Imprimante : lecture sans effet");

        // A11 = 0: PPI 8255
        if ((port & 0x0800) == 0) DecodePpi(lines, port, value, output);

        // A10 = 0 and A7 = 0: floppy disc controller
        if ((port & 0x0480) == 0) DecodeFdc(lines, port, value, output);

        // 4 MB extension: bank of 512 KB
        if (cpc->Use4MMemoryExtension != 0 && ((port >> 8) & 0xF8) == 0x78 && (value & 0xC0) == 0xC0 && output)
            Block($"Mémoire : bloc de 512 Ko n° {7 - ((port >> 8) & 7)}");

        if (cpc->UseXMass != 0 && (port & 0xFFF8) == 0xFD08)
        {
            string reg = (port & 7) switch
            {
                0 => "donnée", 1 => output ? "fonctions" : "erreur", 7 => output ? "commande" : "état", int r => $"registre {r}",
            };
            Block($"X-Mass : {(output ? "écriture" : "lecture")} {reg} = &{value:X2}");
        }
        if (cpc->UseAlbireo != 0 && (port & 0xFE80) == 0xFE80)
            Block((port & 1) == 0
                ? $"Albireo : {(output ? "écriture" : "lecture")} donnée = &{value:X2}"
                : output ? $"Albireo : commande = &{value:X2}" : $"Albireo : lecture de l'état = &{value:X2}");

        if (port == 0xFEE8) Block("Multiface 2 : ROM et RAM présentes (page IN)");
        else if (port == 0xFEEA) Block("Multiface 2 : ROM et RAM cachées (page OUT)");

        if (lines.Count == 0) lines.Add("Aucun circuit sélectionné par ce port.");
        else lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    void DecodePpi(List<string> lines, ushort port, byte value, bool output)
    {
        tNativeCPC* cpc = NativeCPC;
        tPPI* ppi = cpc->PPI;
        tPSG* psg = cpc->PSG;
        int fn = (port >> 8) & 3;
        if (output)
        {
            switch (fn)
            {
                case 0:
                    if ((ppi->control & 0x10) == 0)
                        lines.Add((psg->control & 0xC0) == 0xC0
                            ? $"PSG : choix du registre {value}"
                            : $"PSG : registre {psg->reg_select} = {value} (&{value:X2}), si la fonction du PSG est l'écriture");
                    else lines.Add("PPI : le port A est en entrée");
                    break;
                case 1: lines.Add("PPI : le port B devrait être en entrée"); break;
                case 2:
                    lines.Add((ppi->control & 1) == 0 ? $"PPI : ligne du clavier = {value & 0x0F}" : "PPI : moitié basse du port C en entrée");
                    if ((ppi->control & 0x08) == 0)
                    {
                        lines.Add($"PPI : moteur de la cassette = {((value & 0x10) != 0 ? 1 : 0)}");
                        lines.Add($"PPI : sortie cassette = {((value & 0x20) != 0 ? 1 : 0)}");
                        lines.Add("PPI : fonction du PSG = " + ((value >> 6) & 3) switch { 0 => "inactif", 1 => "lecture", 2 => "écriture", _ => "choix du registre" });
                    }
                    else lines.Add("PPI : moitié haute du port C en entrée !");
                    break;
                case 3:
                    if ((value & 0x80) != 0)
                    {
                        lines.Add($"PPI : groupe A en mode {(value >> 5) & 3}, groupe B en mode {(value >> 2) & 1}");
                        lines.Add($"PPI : port A en {((value & 0x10) != 0 ? "entrée" : "sortie")}");
                        lines.Add($"PPI : port B en {((value & 0x02) != 0 ? "entrée" : "sortie")}");
                        lines.Add($"PPI : port C haut en {((value & 0x08) != 0 ? "entrée" : "sortie")}");
                        lines.Add($"PPI : port C bas en {((value & 0x01) != 0 ? "entrée" : "sortie")}");
                    }
                    else lines.Add($"PPI : bit {(value >> 1) & 7} du port C = {value & 1}");
                    break;
            }
        }
        else
        {
            switch (fn)
            {
                case 0:
                    lines.Add($"PPI : port A = &{value:X2}");
                    if ((ppi->control & 0x10) != 0 && (psg->control & 0xC0) == 0x40 && psg->reg_select == 14
                        && (psg->RegisterAY.Index[7] & 0x40) == 0)
                        lines.Add($"PPI : ligne {cpc->keyboard_line & 0x0F} de la matrice du clavier = &{value:X2}");
                    break;
                case 1:
                    lines.Add($"PPI : port B = &{value:X2}");
                    if ((ppi->control & 2) != 0)
                    {
                        lines.Add($"PPI : cassette = {(value >> 7) & 1}, imprimante occupée = {(value >> 6) & 1}, /EXP = {(value >> 5) & 1}");
                        lines.Add($"PPI : 50 Hz = {(value >> 4) & 1}, marque = {(value >> 1) & 7}, VSYNC = {value & 1}");
                    }
                    else lines.Add("PPI : le port B devrait être en entrée !");
                    break;
                case 2:
                    lines.Add($"PPI : port C = &{value:X2}");
                    if ((ppi->control & 9) != 0) lines.Add("PPI : le port C devrait être en sortie !");
                    break;
                default: lines.Add("PPI : lecture interdite (registre de contrôle) !"); break;
            }
        }
        lines.Add("");
    }

    static void DecodeFdc(List<string> lines, ushort port, byte value, bool output)
    {
        if ((port & 0x0100) == 0)
            lines.Add(output ? $"FDC : moteur des lecteurs = {value & 1}" : "FDC : lecture sans effet (moteur)");
        else if ((port & 1) == 0)
            lines.Add(output ? "FDC : écriture interdite (registre d'état) !" : $"FDC : registre d'état (MSR) = &{value:X2}");
        else
            lines.Add(output ? $"FDC : écriture d'une donnée = &{value:X2}" : "FDC : lecture d'une donnée (non faite ici : elle changerait l'état du contrôleur)");
        lines.Add("");
    }
}
