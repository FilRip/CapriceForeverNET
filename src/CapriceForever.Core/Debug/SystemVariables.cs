// CapriceForever.Core - The variables of the system in the RAM of the CPC (AMSDOS, BASIC, firmware), from the table
// "Use of memory by the Operating System" (David Cantrell, 1996): what an address holds, on the 664 / 6128 and on
// the 464 (most addresses differ). The debugger shows it in the comment of a line that reads or writes there, for
// a register that points there and under the memory.
using System.Collections.Generic;

namespace CapriceForever.Core.Debug;

public static class SystemVariables
{
    /// <summary>The variable that holds this address (its first byte, or inside it: <paramref name="offset"/>), or null.</summary>
    public static SystemVariable? Find(ushort address, bool is464, out int offset)
    {
        foreach (SystemVariable v in All)
        {
            ushort start = is464 ? v.Address464 : v.Address6128;
            if (start == 0 || address < start || address >= start + v.Size)
                continue;
            offset = address - start;
            return v;
        }
        offset = 0;
        return null;
    }

    public static readonly SystemVariable[] All =
    [
        // AMSDOS
        new(0xA6FC, 0xA6FC, 4, "AMSDOS : bloc de chaînage des ROM", "AMSDOS: ROM chaining block"),
        new(0xA700, 0xA700, 1, "AMSDOS : lecteur courant (0 = A, 1 = B)", "AMSDOS: current drive (0 = A, 1 = B)"),
        new(0xA701, 0xA701, 1, "AMSDOS : numéro d'utilisateur courant (USER)", "AMSDOS: current USER number"),
        new(0xA708, 0xA708, 1, "AMSDOS : fichier OPENIN (&FF = fermé)", "AMSDOS: OPENIN file (&FF = closed)"),
        new(0xA709, 0xA709, 0x20, "AMSDOS : entrée du catalogue du fichier lu (OPENIN / LOAD)", "AMSDOS: directory entry of the file read (OPENIN / LOAD)"),
        new(0xA72C, 0xA72C, 1, "AMSDOS : fichier OPENOUT (&FF = fermé)", "AMSDOS: OPENOUT file (&FF = closed)"),
        new(0xA72D, 0xA72D, 0x20, "AMSDOS : entrée du catalogue du fichier écrit (OPENOUT / SAVE)", "AMSDOS: directory entry of the file written (OPENOUT / SAVE)"),
        new(0xA755, 0xA755, 0x45, "AMSDOS : en-tête du fichier lu (nom, type &A767, adresse &A76A, longueur &A76D, exécution &A76F)", "AMSDOS: header of the file read (name, type &A767, address &A76A, length &A76D, entry &A76F)"),
        new(0xA79F, 0xA79F, 0x45, "AMSDOS : en-tête du fichier écrit (nom, type &A7B1, adresse &A7B4, longueur &A7B7, exécution &A7B9)", "AMSDOS: header of the file written (name, type &A7B1, address &A7B4, length &A7B7, entry &A7B9)"),
        new(0xA7E4, 0xA7E4, 0x80, "AMSDOS : tampon d'un enregistrement (128 octets)", "AMSDOS: record buffer (128 bytes)"),
        new(0xA864, 0xA864, 14 * 3, "AMSDOS : vecteurs de la cassette gardés (rétablis par |TAPE)", "AMSDOS: saved cassette vectors (restored by |TAPE)"),
        new(0xA890, 0xA890, 0x19, "AMSDOS : paramètres de la disquette du lecteur A (XDPB)", "AMSDOS: disc parameters of the drive A (XDPB)"),
        new(0xA8D0, 0xA8D0, 0x19, "AMSDOS : paramètres de la disquette du lecteur B (XDPB)", "AMSDOS: disc parameters of the drive B (XDPB)"),
        new(0xA930, 0xA930, 0x80, "AMSDOS : entrées du catalogue lues", "AMSDOS: directory entries read"),
        new(0xA9B0, 0xA9B0, 0x200, "AMSDOS : tampon du dernier secteur lu", "AMSDOS: buffer of the last sector read"),

        // BASIC
        new(0xAC00, 0xAC00, 1, "BASIC : suppression des espaces des lignes (0 = gardés)", "BASIC: removal of the spaces of the lines (0 = kept)"),
        new(0xAC01, 0xAC1C, 1, "BASIC : AUTO actif", "BASIC: AUTO on"),
        new(0xAC02, 0xAC1D, 2, "BASIC : numéro de ligne d'AUTO", "BASIC: line number of AUTO"),
        new(0xAC04, 0xAC1F, 2, "BASIC : pas d'AUTO", "BASIC: step of AUTO"),
        new(0xAC09, 0xAC24, 1, "BASIC : WIDTH", "BASIC: WIDTH"),
        new(0xAC1E, 0xAC38, 0x24, "BASIC : blocs d'événement de ON SQ", "BASIC: event blocks of ON SQ"),
        new(0xAC42, 0xAC5C, 0x48, "BASIC : blocs des chronomètres AFTER / EVERY (0 à 3)", "BASIC: blocks of the AFTER / EVERY timers (0 to 3)"),
        new(0xAC8A, 0xACA4, 0x100, "BASIC : tampon de la ligne tapée (ou INPUT)", "BASIC: buffer of the line typed (or INPUT)"),
        new(0xAD8C, 0xADA6, 2, "BASIC : adresse de la ligne de l'erreur", "BASIC: address of the line of the error"),
        new(0xAD90, 0xADAA, 1, "BASIC : ERR (numéro de l'erreur)", "BASIC: ERR (error number)"),
        new(0xAD91, 0, 1, "BASIC : DERR (erreur de la disquette)", "BASIC: DERR (disc error)"),
        new(0xAD96, 0xADAF, 2, "BASIC : ligne de ON ERROR GOTO", "BASIC: line of ON ERROR GOTO"),
        new(0xAD99, 0xADB2, 9, "BASIC : paramètres du SOUND en cours", "BASIC: parameters of the current SOUND"),
        new(0xADF3, 0xAE0C, 26, "BASIC : type par défaut des variables a à z (DEFINT, DEFSTR, DEFREAL)", "BASIC: default type of the variables a to z (DEFINT, DEFSTR, DEFREAL)"),
        new(0xAE15, 0xAE2E, 2, "BASIC : adresse de la dernière ligne", "BASIC: address of the last line"),
        new(0xAE17, 0xAE30, 2, "BASIC : pointeur de DATA (READ)", "BASIC: DATA pointer (READ)"),
        new(0xAE19, 0xAE32, 2, "BASIC : sommet de la pile GOSUB / FOR / WHILE", "BASIC: top of the GOSUB / FOR / WHILE stack"),
        new(0xAE1D, 0xAE36, 2, "BASIC : ligne en cours d'exécution (0 = mode direct)", "BASIC: line being run (0 = direct mode)"),
        new(0xAE1F, 0xAE38, 1, "BASIC : TRON / TROFF", "BASIC: TRON / TROFF"),
        new(0xAE26, 0xAE3F, 2, "BASIC : adresse de chargement d'un fichier de la cassette", "BASIC: load address of a cassette file"),
        new(0xAE2C, 0xAE45, 1, "BASIC : programme protégé", "BASIC: protected program"),
        new(0xAE5C, 0xAE79, 2, "BASIC : ZONE", "BASIC: ZONE"),
        new(0xAE5E, 0xAE7B, 2, "BASIC : HIMEM (MEMORY)", "BASIC: HIMEM (MEMORY)"),
        new(0xAE64, 0xAE81, 2, "BASIC : fin de la zone basse (octet avant le programme)", "BASIC: end of the lower area (byte before the program)"),
        new(0xAE66, 0xAE83, 2, "BASIC : fin du programme", "BASIC: end of the program"),
        new(0xAE68, 0xAE85, 2, "BASIC : début des variables", "BASIC: start of the variables"),
        new(0xAE6A, 0xAE87, 2, "BASIC : début des tableaux", "BASIC: start of the arrays"),
        new(0xAE6C, 0xAE89, 2, "BASIC : début de la mémoire libre", "BASIC: start of the free memory"),
        new(0xAE70, 0xAE8C, 0x1FF, "BASIC : pile GOSUB / FOR / WHILE", "BASIC: GOSUB / FOR / WHILE stack"),
        new(0xB071, 0xB08D, 2, "BASIC : fin de la mémoire libre", "BASIC: end of the free memory"),
        new(0xB073, 0xB08F, 2, "BASIC : fin des chaînes (HIMEM)", "BASIC: end of the strings (HIMEM)"),
        new(0xB09F, 0xB0C1, 1, "BASIC : type de l'accumulateur virtuel (2 entier, 3 chaîne, 5 réel)", "BASIC: type of the virtual accumulator (2 integer, 3 string, 5 real)"),
        new(0xB0A0, 0xB0C2, 5, "BASIC : accumulateur virtuel (calculs)", "BASIC: virtual accumulator (maths)"),
        new(0xB113, 0xB8F7, 1, "BASIC : DEG / RAD (&FF = DEG)", "BASIC: DEG / RAD (&FF = DEG)"),

        // cassette
        new(0xB118, 0xB800, 1, "cassette : messages (0 = affichés)", "cassette: messages (0 = shown)"),
        new(0xB11A, 0xB802, 1, "cassette : état du fichier lu", "cassette: state of the input file"),
        new(0xB11F, 0xB807, 0x40, "cassette : en-tête du fichier lu", "cassette: header of the input file"),
        new(0xB15F, 0xB847, 1, "cassette : état du fichier écrit", "cassette: state of the output file"),
        new(0xB164, 0xB84C, 0x40, "cassette : en-tête du fichier écrit", "cassette: header of the output file"),
        new(0xB1E9, 0xB8D1, 1, "cassette : précompensation (SPEED WRITE)", "cassette: precompensation (SPEED WRITE)"),
        new(0xB1EA, 0xB8D2, 1, "cassette : durée d'un demi-zéro (SPEED WRITE)", "cassette: half-zero duration (SPEED WRITE)"),

        // sound
        new(0xB1F8, 0xB55C, 0x3F, "son : canal A", "sound: channel A"),
        new(0xB237, 0xB59B, 0x3F, "son : canal B", "sound: channel B"),
        new(0xB276, 0xB5DA, 0x3F, "son : canal C", "sound: channel C"),
        new(0xB2B6, 0xB61A, 15 * 16, "son : enveloppes de volume ENV 1 à 15 (16 octets chacune)", "sound: amplitude envelopes ENV 1 to 15 (16 bytes each)"),
        new(0xB3A6, 0xB70A, 15 * 16, "son : enveloppes de ton ENT 1 à 15 (16 octets chacune)", "sound: tone envelopes ENT 1 to 15 (16 bytes each)"),

        // keyboard
        new(0xB496, 0xB34C, 0x50, "clavier : table des touches normales", "keyboard: normal key table"),
        new(0xB4E6, 0xB39C, 0x50, "clavier : table des touches avec Shift", "keyboard: shifted key table"),
        new(0xB536, 0xB3EC, 0x50, "clavier : table des touches avec Control", "keyboard: control key table"),
        new(0xB586, 0xB43C, 10, "clavier : touches qui se répètent", "keyboard: repeating keys"),
        new(0xB590, 0xB446, 0x98, "clavier : définitions de KEY (touches d'extension)", "keyboard: KEY definitions (expansion tokens)"),
        new(0xB631, 0xB4E7, 1, "clavier : Shift lock (&FF = actif)", "keyboard: Shift lock (&FF = on)"),
        new(0xB632, 0xB4E8, 1, "clavier : Caps lock (&FF = actif)", "keyboard: Caps lock (&FF = on)"),
        new(0xB633, 0xB4E9, 1, "clavier : période de répétition (SPEED KEY)", "keyboard: repeat period (SPEED KEY)"),
        new(0xB634, 0xB4EA, 1, "clavier : délai avant répétition (SPEED KEY)", "keyboard: repeat delay (SPEED KEY)"),
        new(0xB635, 0xB4EB, 10, "clavier : état des 10 lignes de la matrice (bit à 0 = touche enfoncée ; ligne 9 = joystick 0)", "keyboard: state of the 10 lines of the matrix (bit 0 = key pressed; line 9 = joystick 0)"),
        new(0xB63F, 0xB4F5, 10, "clavier : complément de l'état de la matrice", "keyboard: complement of the matrix state"),
        new(0xB657, 0xB50D, 7, "clavier : bloc d'événement du clavier", "keyboard: keyboard event block"),
        new(0xB65E, 0xB514, 40, "clavier : tampon des touches (20 touches)", "keyboard: key buffer (20 keys)"),

        // graphics, text
        new(0xB693, 0xB328, 2, "graphique : ORIGIN x", "graphics: ORIGIN x"),
        new(0xB695, 0xB32A, 2, "graphique : ORIGIN y", "graphics: ORIGIN y"),
        new(0xB697, 0xB32C, 2, "graphique : curseur graphique x", "graphics: graphics cursor x"),
        new(0xB699, 0xB32E, 2, "graphique : curseur graphique y", "graphics: graphics cursor y"),
        new(0xB69B, 0xB330, 8, "graphique : fenêtre graphique (x1, x2, y1, y2)", "graphics: graphics window (x1, x2, y1, y2)"),
        new(0xB6A3, 0xB338, 1, "graphique : GRAPHICS PEN", "graphics: GRAPHICS PEN"),
        new(0xB6A4, 0xB339, 1, "graphique : GRAPHICS PAPER", "graphics: GRAPHICS PAPER"),
        new(0xB6B5, 0xB20C, 1, "texte : flux (fenêtre) courant", "text: current stream (window)"),
        new(0xB6B6, 0xB20D, 0x70, "texte : réglages des fenêtres 0 à 7", "text: settings of the windows 0 to 7"),
        new(0xB726, 0xB285, 1, "texte : ligne du curseur", "text: cursor row"),
        new(0xB727, 0xB286, 1, "texte : colonne du curseur", "text: cursor column"),
        new(0xB729, 0xB288, 4, "texte : fenêtre courante (haut, gauche, bas, droite)", "text: current window (top, left, bottom, right)"),
        new(0xB72D, 0xB28C, 1, "texte : compteur de défilement", "text: scroll count"),
        new(0xB72E, 0xB28D, 1, "texte : état du curseur", "text: cursor state"),
        new(0xB72F, 0xB28F, 1, "texte : PEN courant (codé)", "text: current PEN (encoded)"),
        new(0xB730, 0xB290, 1, "texte : PAPER courant (codé)", "text: current PAPER (encoded)"),
        new(0xB734, 0xB294, 1, "texte : premier caractère redéfini (SYMBOL AFTER)", "text: first user character (SYMBOL AFTER)"),
        new(0xB736, 0xB296, 2, "texte : adresse de la table des caractères redéfinis", "text: address of the user character table"),
        new(0xB763, 0xB2C3, 32 * 3, "texte : table des codes de contrôle 0 à 31", "text: table of the control codes 0 to 31"),

        // screen
        new(0xB7C3, 0xB1C8, 1, "écran : MODE", "screen: MODE"),
        new(0xB7C4, 0xB1C9, 2, "écran : décalage du début de l'écran", "screen: offset of the start of the screen"),
        new(0xB7C6, 0xB1CB, 1, "écran : page de la mémoire vidéo (octet haut)", "screen: page of the video memory (high byte)"),
        new(0xB7D2, 0xB1D7, 1, "écran : première durée de clignotement (SPEED INK)", "screen: first flash period (SPEED INK)"),
        new(0xB7D3, 0xB1D8, 1, "écran : seconde durée de clignotement (SPEED INK)", "screen: second flash period (SPEED INK)"),
        new(0xB7D4, 0xB1D9, 17, "écran : premières couleurs (matériel) du bord puis des stylos 0 à 15", "screen: first (hardware) inks of the border then of the pens 0 to 15"),
        new(0xB7E5, 0xB1EA, 17, "écran : secondes couleurs (matériel) du bord puis des stylos 0 à 15", "screen: second (hardware) inks of the border then of the pens 0 to 15"),
        new(0xB804, 0, 1, "imprimante : nombre d'entrées de la table de traduction", "printer: number of entries of the translation table"),
        new(0xB805, 0, 40, "imprimante : table de traduction (écran, imprimante)", "printer: translation table (screen, printer)"),

        // kernel
        new(0xB832, 0xB105, 2, "noyau : SP gardé pendant une interruption", "kernel: SP saved during an interrupt"),
        new(0xB834, 0xB107, 0x70, "noyau : pile des interruptions", "kernel: interrupt stack"),
        new(0xB8B4, 0xB187, 4, "noyau : TIME (1/300 s, octet bas en premier)", "kernel: TIME (1/300 s, low byte first)"),
        new(0xB8BD, 0xB190, 2, "noyau : premier bloc chronométré (ticker)", "kernel: first ticker block"),
        new(0xB8BF, 0xB192, 1, "noyau : lecture du clavier demandée", "kernel: keyboard scan needed"),
        new(0xB8C0, 0xB193, 2, "noyau : premier bloc d'événement", "kernel: first event block"),
        new(0xB8C3, 0xB196, 0x10, "noyau : nom de la dernière commande RSX", "kernel: name of the last RSX command"),
        new(0xB8D3, 0xB1A6, 2, "noyau : premier bloc de chaînage des RSX", "kernel: first RSX chaining block"),
        new(0xB8D5, 0, 1, "noyau : configuration de la RAM (bancs)", "kernel: RAM configuration (banks)"),
        new(0xB8D6, 0xB1A8, 1, "noyau : état de la ROM haute", "kernel: upper ROM state"),
        new(0xB8D7, 0xB1A9, 2, "noyau : point d'entrée de la ROM de premier plan", "kernel: entry of the foreground ROM"),
        new(0xB8D9, 0xB1AB, 1, "noyau : ROM de premier plan (0 = BASIC)", "kernel: foreground ROM (0 = BASIC)"),
        new(0xB8DA, 0xB1AC, 32, "noyau : zones de travail (IY) des ROM", "kernel: work areas (IY) of the ROMs"),

        // AMSDOS (high)
        new(0xBE40, 0xBE40, 2, "AMSDOS : adresse du bloc des lecteurs", "AMSDOS: address of the drive block"),
        new(0xBE42, 0xBE42, 2, "AMSDOS : adresse des paramètres du lecteur A", "AMSDOS: address of the parameters of the drive A"),
        new(0xBE44, 0xBE44, 2, "AMSDOS : durée de démarrage du moteur (20 ms)", "AMSDOS: motor on period (20 ms)"),
        new(0xBE46, 0xBE46, 2, "AMSDOS : délai d'arrêt du moteur (20 ms)", "AMSDOS: motor off period (20 ms)"),
        new(0xBE48, 0xBE48, 1, "AMSDOS : durée d'écriture", "AMSDOS: write current off period"),
        new(0xBE49, 0xBE49, 1, "AMSDOS : stabilisation de la tête (ms)", "AMSDOS: head settle time (ms)"),
        new(0xBE4A, 0xBE4A, 1, "AMSDOS : vitesse de déplacement de la tête (ms)", "AMSDOS: step rate (ms)"),
        new(0xBE4F, 0xBE4F, 1, "AMSDOS : dernière piste", "AMSDOS: last track"),
        new(0xBE51, 0xBE51, 1, "AMSDOS : dernier secteur", "AMSDOS: last sector"),
        new(0xBE5F, 0xBE5F, 1, "AMSDOS : moteur des lecteurs", "AMSDOS: drive motor"),
        new(0xBE66, 0xBE66, 1, "AMSDOS : nombre d'essais", "AMSDOS: number of retries"),
        new(0xBE67, 0xBE67, 0x11, "AMSDOS : bloc d'événement (arrêt du moteur)", "AMSDOS: event block (motor off)"),
        new(0xBE78, 0xBE78, 1, "AMSDOS : messages d'erreur (&FF = cachés)", "AMSDOS: error messages (&FF = hidden)"),
        new(0xBE7D, 0xBE7D, 2, "AMSDOS : adresse de sa zone de travail", "AMSDOS: address of its work area"),
        new(0xBFFF, 0xBFFF, 1, "pile du système (sommet)", "system stack (top)"),
    ];
}
