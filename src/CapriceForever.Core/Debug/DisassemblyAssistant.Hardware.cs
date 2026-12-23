using System.Collections.Generic;

namespace CapriceForever.Core.Debug;

public static partial class DisassemblyAssistant
{
    // hardware colours (Gate Array, 0 to 31): firmware number and name
    static readonly int[] HardwareToFirmware = [13, 13, 19, 25, 1, 7, 10, 16, 7, 25, 24, 26, 6, 8, 15, 17, 1, 19, 18, 20, 0, 2, 9, 11, 4, 22, 21, 23, 3, 5, 12, 14];

    static readonly string[] ColoursFr =
    [
        "Noir", "Bleu", "Bleu vif", "Rouge", "Magenta", "Mauve", "Rouge vif", "Violet", "Magenta vif", "Vert", "Cyan",
        "Bleu ciel", "Jaune", "Blanc", "Bleu pastel", "Orange", "Rose", "Magenta pastel", "Vert vif", "Vert marin",
        "Cyan vif", "Vert citron", "Vert pastel", "Cyan pastel", "Jaune vif", "Jaune pastel", "Blanc brillant",
    ];

    static readonly string[] ColoursEn =
    [
        "Black", "Blue", "Bright Blue", "Red", "Magenta", "Mauve", "Bright Red", "Purple", "Bright Magenta", "Green", "Cyan",
        "Sky Blue", "Yellow", "White", "Pastel Blue", "Orange", "Pink", "Pastel Magenta", "Bright Green", "Sea Green",
        "Bright Cyan", "Lime", "Pastel Green", "Pastel Cyan", "Bright Yellow", "Pastel Yellow", "Bright White",
    ];

    static readonly string[] CrtcFr =
    [
        "total horizontal", "largeur affichée", "position de la synchro horizontale", "largeurs des synchros",
        "total vertical", "ajustement vertical", "hauteur affichée", "position de la synchro verticale",
        "entrelacement", "lignes par caractère - 1", "début du curseur", "fin du curseur", "adresse de l'écran (haut)",
        "adresse de l'écran (bas)", "curseur (haut)", "curseur (bas)", "crayon optique (haut)", "crayon optique (bas)",
    ];

    static readonly string[] CrtcEn =
    [
        "horizontal total", "horizontal displayed", "horizontal sync position", "sync widths", "vertical total",
        "vertical total adjust", "vertical displayed", "vertical sync position", "interlace and skew",
        "max raster address", "cursor start", "cursor end", "screen start (high)", "screen start (low)",
        "cursor (high)", "cursor (low)", "light pen (high)", "light pen (low)",
    ];

    /// <summary>A hardware colour (0 to 31): its firmware number and its name.</summary>
    static string Colour(int hardware, DebugSymbols s)
    {
        int firmware = HardwareToFirmware[hardware & 31];
        return $"{(s.French ? ColoursFr : ColoursEn)[firmware]} ({firmware})";
    }

    /// <summary>
    /// The chips that answer a port (the CPC decodes only some bits of the address: one OUT can reach several), with
    /// the meaning of the value written (null: a read, or not known).
    /// </summary>
    static string DescribePort(int port, int? value, bool write, Tracker t, DebugSymbols s)
    {
        List<string> parts = [];
        if ((port & 0xC000) == 0x4000)
            parts.Add("Gate Array" + (write && value is int v ? " : " + GateArray(v, s) : ""));
        if ((port & 0x4000) == 0)
        {
            int function = (port >> 8) & 3;
            switch (function)
            {
                case 0:
                    if (write && value is int r)
                        t.CrtcRegister = r & 31;
                    parts.Add("CRTC : " + (write && value is int reg ? s.Text($"sélection du registre R{reg & 31}", $"select register R{reg & 31}") + CrtcName(reg & 31, s)
                        : s.Text("sélection d'un registre", "register select")));
                    break;
                case 1:
                    parts.Add("CRTC : " + (t.CrtcRegister >= 0
                        ? s.Text($"écriture de R{t.CrtcRegister}", $"write R{t.CrtcRegister}") + CrtcName(t.CrtcRegister, s) + (value is int w ? $" = {w}" : "")
                        : s.Text("écriture du registre choisi", "write the selected register")));
                    break;
                case 2:
                    parts.Add("CRTC : " + s.Text("état (type 1)", "status (type 1)"));
                    break;
                default:
                    parts.Add("CRTC : " + s.Text("lecture du registre choisi", "read the selected register"));
                    break;
            }
        }
        if ((port & 0x2000) == 0 && write)
            parts.Add(s.Text("ROM haute", "upper ROM") + (value is int rom ? s.Text($" : sélection de la ROM {rom}", $": select ROM {rom}") + RomName(rom, s) : ""));
        if ((port & 0x1000) == 0)
            parts.Add(s.Text("imprimante", "printer"));
        if ((port & 0x0800) == 0)
            parts.Add(Ppi((port >> 8) & 3, value, write, s));
        if ((port & 0x0480) == 0)
        {
            bool motor = (port & 0x0100) == 0;
            parts.Add(motor ? s.Text("lecteurs : moteur", "drives: motor") + (write && value is int m ? s.Text((m & 1) != 0 ? " allumé" : " éteint", (m & 1) != 0 ? " on" : " off") : "")
                : (port & 1) == 0 ? s.Text("FDC : état", "FDC: status") : s.Text("FDC : données", "FDC: data"));
        }
        return parts.Count == 0 ? null : s.Text("port ", "port ") + $"#{port:X4} : " + string.Join(" + ", parts);
    }

    static string CrtcName(int register, DebugSymbols s) => register < CrtcFr.Length ? $" ({(s.French ? CrtcFr : CrtcEn)[register]})" : "";

    static string RomName(int rom, DebugSymbols s) => rom switch
    {
        0 => " (BASIC)",
        7 => " (AMSDOS)",
        _ => "",
    };

    /// <summary>A byte written to the Gate Array: pen, colour, mode and ROMs, RAM configuration.</summary>
    static string GateArray(int v, DebugSymbols s)
    {
        switch (v & 0xC0)
        {
            case 0x00:
                return (v & 0x10) != 0 ? s.Text("sélection du bord", "select the border") : s.Text($"sélection du stylo {v & 15}", $"select pen {v & 15}");
            case 0x40:
                return s.Text($"couleur {Colour(v, s)}", $"colour {Colour(v, s)}");
            case 0x80:
                return s.Text($"mode {v & 3}, ROM basse {((v & 4) != 0 ? "désactivée" : "active")}, ROM haute {((v & 8) != 0 ? "désactivée" : "active")}",
                              $"mode {v & 3}, lower ROM {((v & 4) != 0 ? "off" : "on")}, upper ROM {((v & 8) != 0 ? "off" : "on")}")
                       + ((v & 0x10) != 0 ? s.Text(", compteur des interruptions remis à 0", ", interrupt counter reset") : "");
            default:
                return s.Text($"configuration de la RAM {v & 7}", $"RAM configuration {v & 7}") + ((v & 0x38) != 0 ? s.Text($", bloc de 64 Ko {((v >> 3) & 7) + 1}", $", 64 KB block {((v >> 3) & 7) + 1}") : "");
        }
    }

    /// <summary>The PPI 8255 (port A: PSG data and keyboard; B: VSYNC, brand, tape; C: PSG control, keyboard line, motor).</summary>
    static string Ppi(int port, int? value, bool write, DebugSymbols s)
    {
        switch (port)
        {
            case 0:
                return s.Text("PPI port A (données du PSG, clavier)", "PPI port A (PSG data, keyboard)");
            case 1:
                return s.Text("PPI port B (VSYNC, marque, cassette)", "PPI port B (VSYNC, brand, tape)");
            case 2:
                if (!write || value is not int c)
                    return s.Text("PPI port C", "PPI port C");
                string psg = (c >> 6) switch
                {
                    0 => s.Text("PSG inactif", "PSG inactive"),
                    1 => s.Text("lecture du PSG", "PSG read"),
                    2 => s.Text("écriture dans le PSG", "PSG write"),
                    _ => s.Text("sélection d'un registre du PSG", "PSG register select"),
                };
                return s.Text($"PPI port C : {psg}, ligne du clavier {c & 15}, moteur de la cassette {((c & 0x10) != 0 ? "allumé" : "éteint")}",
                              $"PPI port C: {psg}, keyboard line {c & 15}, tape motor {((c & 0x10) != 0 ? "on" : "off")}");
            default:
                if (!write || value is not int k)
                    return s.Text("PPI contrôle", "PPI control");
                return (k & 0x80) != 0 ? s.Text("PPI contrôle : configuration des ports", "PPI control: port configuration")
                    : s.Text($"PPI contrôle : bit {(k >> 1) & 7} du port C à {k & 1}", $"PPI control: bit {(k >> 1) & 7} of port C to {k & 1}");
        }
    }
}
