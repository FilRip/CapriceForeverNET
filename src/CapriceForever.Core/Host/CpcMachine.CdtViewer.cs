// CapriceForever.Core - Content of a CDT / TZX tape (TFormCDTViewer of the original, Cassette > Voir le contenu):
// the blocks of the image (type, file name of the AMSDOS header, time offset, duration), the detail of a block
// (its fields, its data, the AMSDOS header record), the block played, a block chosen as the next one played, and
// the change of the timings of the turbo (&11), pure tone (&12) and direct recording (&15) blocks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

/// <summary>A block of a CDT tape in the list.</summary>
public sealed record CdtBlockInfo(int Index, int Id, string Label, int Length, uint OffsetMs, uint DurationMs);

/// <summary>The tape inserted: name, CDT blocks (empty for a WAV / CSW tape), block played.</summary>
public sealed record CdtTapeInfo(string Name, bool IsCdt, List<CdtBlockInfo> Blocks, uint TotalMs, int CurrentBlock);

/// <summary>Detail of a block: its fields, its data (null: none), the AMSDOS header (null: none), its timings.</summary>
public sealed record CdtBlockDetail(int Index, int Id, string FullLabel, List<string> Info, byte[] Data, List<string> Header,
    (string Label, int Value)[] Params);

public sealed unsafe partial class CpcMachine
{
    public static string CdtShortLabel(int id) => id switch
    {
        0x10 => "DONNÉES STD", 0x11 => "DONNÉES TURBO", 0x12 => "TON PUR", 0x13 => "IMPULSIONS", 0x14 => "DONNÉES PURES",
        0x15 => "ENREG. DIRECT", 0x18 => "ENREG. CSW", 0x19 => "DONNÉES GÉN.", 0x20 => "PAUSE", 0x21 => "GROUPE = ",
        0x22 => "FIN DE GROUPE", 0x2B => "NIVEAU", 0x30 => "TEXTE = ", 0x31 => "MESSAGE", 0x32 => "INFOS D'ARCHIVE",
        0x33 => "MATÉRIEL", _ => $"BLOC &{id:X2}",
    };

    public static string CdtFullLabel(int id) => id switch
    {
        0x10 => "DONNÉES À VITESSE STANDARD", 0x11 => "DONNÉES À CHARGEMENT TURBO", 0x12 => "TON PUR",
        0x13 => "SUITE D'IMPULSIONS DE LONGUEURS DIFFÉRENTES", 0x14 => "BLOC DE DONNÉES PURES", 0x15 => "ENREGISTREMENT DIRECT",
        0x18 => "ENREGISTREMENT CSW", 0x19 => "DONNÉES GÉNÉRALISÉES", 0x20 => "PAUSE", 0x21 => "DÉBUT DE GROUPE",
        0x22 => "FIN DE GROUPE", 0x2B => "NIVEAU DU SIGNAL", 0x30 => "DESCRIPTION", 0x31 => "MESSAGE",
        0x32 => "INFORMATIONS D'ARCHIVE", 0x33 => "TYPE DE MATÉRIEL", _ => $"BLOC INCONNU &{id:X2}",
    };

    /// <summary>Colour of a type of block in the list (those of the original).</summary>
    public static int CdtColour(int id) => id switch
    {
        0x10 => 0xCACEFF, 0x11 => 0xBDFFD6, 0x12 => 0x5AF7CE, 0x13 => 0x5AF3F7, 0x14 => 0xC6F75A, 0x15 => 0x00C54B,
        0x18 => 0xE0A878, 0x19 => 0xE3DCC8, 0x20 => 0xFFFFBD, 0x21 => 0xF7B25A, 0x22 => 0xF7B25A, 0x2B => 0xA0CCA0,
        0x30 => 0xFFFFFF, 0x31 => 0xF6DDFD, 0x32 => 0xFF8080, 0x33 => 0xFFFF80, _ => 0xFFFFFF,
    };

    static string Ascii(byte* p, int n)
    {
        var sb = new StringBuilder(n);
        for (int i = 0; i < n; i++) { byte c = p[i]; if (c == 0) break; sb.Append(c >= 32 && c < 127 ? (char)c : '.'); }
        return sb.ToString();
    }

    static string Duration(uint ms) => ms / 60000 == 0 && ms / 1000 % 60 == 0 && ms < 1000 ? $"{ms} ms" : $"{ms / 60000:00} mn {ms / 1000 % 60:00} s";

    /// <summary>The tape and its blocks (OnCDTEvent).</summary>
    public CdtTapeInfo GetCdtInfo()
    {
        tTape* t = Tape;
        var blocks = new List<CdtBlockInfo>();
        bool cdt = IsTapeInserted && t->pbTapeImage != null && t->blocks != null && t->nb_blocks > 0;
        if (cdt)
            for (int i = 0; i < t->nb_blocks; i++)
            {
                tTapeBlock* b = &t->blocks[i];
                string label = CdtShortLabel(b->block_id);
                byte* d = b->pbImageData + 1;
                switch (b->block_id)
                {
                    case 0x11:
                    {
                        var bt = (tTapeBlockType11*)d;
                        int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                        if (IsTapeHeaderRecord(&bt->FirstData, length))
                        {
                            var h = (tTapeHeaderRecord*)(&bt->FirstData + 1);
                            label += $"  Fichier \"{Ascii((byte*)h->Filename, 16)}\" bloc {h->BlockNumber}";
                        }
                        break;
                    }
                    case 0x21: label += Ascii(&((tTapeBlockType21*)d)->FirstNameChar, ((tTapeBlockType21*)d)->NameLength); break;
                    case 0x30: label += Ascii(&((tTapeBlockType30*)d)->FirstTextChar, ((tTapeBlockType30*)d)->TextLength); break;
                }
                blocks.Add(new CdtBlockInfo(i, b->block_id, label, (int)b->length, b->time_offset_ms, b->duration_ms));
            }
        return new CdtTapeInfo(TapeName, cdt, blocks, t->total_duration_ms, (int)t->current_block);
    }

    /// <summary>Block played now (current_block).</summary>
    public int CurrentTapeBlock => (int)Tape->current_block;

    /// <summary>
    /// The record of the data is an AMSDOS header (IsHeaderRecordValid): sync byte &amp;2C, a file name of letters,
    /// and the CRC of the 256 bytes.
    /// </summary>
    static bool IsTapeHeaderRecord(byte* d, int length)
    {
        if (length < 259 || d[0] != 0x2C) return false;
        byte* name = d + 1;
        byte last = (byte)'0';
        int i;
        for (i = 0; i < 16; i++)
        {
            byte c = name[i];
            if (c == 0) { }
            else if (c < ' ' || c > 'z' || last == 0) break;
            last = c;
        }
        if (i < 16 && last != 0) return false;
        ushort crc = (ushort)(Native.CRC_CCITT(d + 1, 256) ^ 0xFFFF);
        return crc == (ushort)(d[257] << 8 | d[258]);
    }

    static List<string> HeaderRecord(byte* d)
    {
        var h = (tTapeHeaderRecord*)d;
        string type = (h->FileType & 1) != 0 ? "protégé " : "";
        type += ((h->FileType >> 1) & 7) switch { 0 => "BASIC", 1 => "binaire", 2 => "image d'écran", 3 => "ASCII", _ => "non attribué" };
        type += $", version {(h->FileType >> 4) & 15}";
        ushort crc = (ushort)(Native.CRC_CCITT(d, 256) ^ 0xFFFF);
        return new List<string>
        {
            "Champs du système", "=================",
            $"Nom du fichier = \"{Ascii((byte*)h->Filename, 16)}\"",
            $"Numéro de bloc = {h->BlockNumber} (&{h->BlockNumber:X2})",
            $"Type de fichier = {type}",
            $"Longueur des données = {h->DataLength} (&{h->DataLength:X4})",
            $"Adresse des données = &{h->DataLocation:X4}",
            $"Premier bloc = {h->FirstBlock} (&{h->FirstBlock:X2})",
            $"Dernier bloc = {h->LastBlock} (&{h->LastBlock:X2})",
            "",
            "Champs de l'utilisateur", "=======================",
            $"Longueur logique = {h->LogicalLength} (&{h->LogicalLength:X4})",
            $"Adresse d'exécution = &{h->EntryAddress:X4}",
            "",
            $"CRC calculé = &{crc:X4}",
        };
    }

    static readonly string[] ArchiveLabels =
    {
        "Titre complet", "Éditeur", "Auteur(s)", "Année de publication", "Langue", "Type de jeu / utilitaire", "Prix",
        "Protection / chargeur", "Origine",
    };
    static readonly string[] HardwareTypes =
    {
        "Ordinateurs", "Stockage externe", "Extensions ROM/RAM", "Son", "Manettes", "Souris", "Autres contrôleurs", "Ports série",
        "Ports parallèles", "Imprimantes", "Modems", "Numériseurs", "Réseau", "Claviers", "Convertisseurs A/N", "Programmateurs d'EPROM", "Graphismes",
    };
    static readonly string[] Computers =
    {
        "ZX Spectrum 16k", "ZX Spectrum 48k, Plus", "ZX Spectrum 48k ISSUE 1", "ZX Spectrum 128k (Sinclair)", "ZX Spectrum 128k +2 (gris)",
        "ZX Spectrum 128k +2A, +3", "Timex Sinclair TC-2048", "Timex Sinclair TS-2068", "Pentagon 128", "Sam Coupe", "Didaktik M",
        "Didaktik Gama", "ZX-81 1k", "ZX-81 16k ou plus", "ZX Spectrum 128k espagnol", "ZX Spectrum arabe", "TK 90-X", "TK 95", "Byte",
        "Elwro", "ZS Scorpion", "Amstrad CPC 464", "Amstrad CPC 664", "Amstrad CPC 6128", "Amstrad CPC 464+", "Amstrad CPC 6128+",
        "Jupiter ACE", "Enterprise", "Commodore 64", "Commodore 128", "Inves Spectrum+", "Profi", "GrandRomMax", "Kay 1024",
        "Ice Felix HC 91", "Ice Felix HC 2000", "Amaterske RADIO Mistrum", "Quorum 128", "MicroART ATM", "MicroART ATM Turbo 2",
        "Chrome", "ZX Badaloc", "TS-1500", "Lambda", "TK-65", "ZX-97",
    };
    static readonly string[] HardwareValues =
    {
        "La cassette FONCTIONNE sur cette machine ou avec ce matériel (et peut utiliser ses particularités).",
        "La cassette UTILISE ce matériel ou les particularités de la machine (mémoire, son...).",
        "La cassette FONCTIONNE mais N'UTILISE PAS ce matériel ni les particularités de la machine.",
        "La cassette NE FONCTIONNE PAS sur cette machine ou avec ce matériel.",
    };

    /// <summary>Detail of a block (ShowBlockTypeXX).</summary>
    public CdtBlockDetail GetCdtBlock(int index)
    {
        tTape* t = Tape;
        if (t->blocks == null || index < 0 || index >= t->nb_blocks) return null;
        tTapeBlock* b = &t->blocks[index];
        byte* d = b->pbImageData + 1;
        int id = b->block_id;
        var info = new List<string>
        {
            $"Type &{id:X2}",
            $"Position = {Duration(b->time_offset_ms)}",
            $"Durée = {(b->duration_ms < 1000 ? $"{b->duration_ms} ms" : Duration(b->duration_ms))}",
            "",
        };
        byte[] data = null;
        List<string> header = null;
        (string, int)[] param = null;
        static byte[] Copy(byte* p, int n) { var a = new byte[Math.Max(0, n)]; for (int i = 0; i < a.Length; i++) a[i] = p[i]; return a; }
        string Size() => $"Taille du bloc (octets) = {b->length} (&{b->length:X4})";

        switch (id)
        {
            case 0x10:
            {
                var bt = (tTapeBlockType10*)d;
                info.Add($"Pause après le bloc (ms) = {bt->PauseLength}");
                info.Add($"Longueur des données (octets) = {bt->DataLength} (&{bt->DataLength:X4})");
                info.Add(""); info.Add(Size());
                data = Copy(&bt->FirstData, bt->DataLength);
                break;
            }
            case 0x11:
            {
                var bt = (tTapeBlockType11*)d;
                int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                info.Add($"Impulsion PILOTE (cycles) = {bt->PilotPulseLength}");
                info.Add($"1re impulsion de SYNCHRO (cycles) = {bt->SyncFirstPulseLength}");
                info.Add($"2e impulsion de SYNCHRO (cycles) = {bt->SyncSecondPulseLength}");
                info.Add($"Impulsion d'un bit 0 (cycles) = {bt->ZeroBitPulseLength}");
                info.Add($"Impulsion d'un bit 1 (cycles) = {bt->OneBitPulseLength}");
                info.Add($"Ton PILOTE (impulsions) = {bt->PilotToneLength}");
                info.Add($"Bits utilisés du dernier octet = {bt->UsedBitsLastByte}");
                info.Add($"Pause après le bloc (ms) = {bt->PauseLength}");
                info.Add($"Longueur des données (octets) = {length} (&{length:X6})");
                info.Add(""); info.Add(Size());
                data = Copy(&bt->FirstData, length);
                if (IsTapeHeaderRecord(&bt->FirstData, length)) header = HeaderRecord(&bt->FirstData + 1);
                param = new[]
                {
                    ("Impulsion PILOTE (cycles)", (int)bt->PilotPulseLength), ("1re impulsion de SYNCHRO", (int)bt->SyncFirstPulseLength),
                    ("2e impulsion de SYNCHRO", (int)bt->SyncSecondPulseLength), ("Impulsion d'un bit 0", (int)bt->ZeroBitPulseLength),
                    ("Impulsion d'un bit 1", (int)bt->OneBitPulseLength), ("Ton PILOTE (impulsions)", (int)bt->PilotToneLength),
                };
                break;
            }
            case 0x12:
            {
                var bt = (tTapeBlockType12*)d;
                info.Add($"Longueur d'impulsion (cycles) = {bt->PulseLength}");
                info.Add($"Nombre d'impulsions = {bt->NumberPulses} (&{bt->NumberPulses:X4})");
                info.Add(""); info.Add(Size());
                param = new[] { ("Longueur d'impulsion (cycles)", (int)bt->PulseLength), ("Nombre d'impulsions", (int)bt->NumberPulses) };
                break;
            }
            case 0x13:
            {
                var bt = (tTapeBlockType13*)d;
                info.Add($"Nombre d'impulsions = {bt->NumberPulses}");
                ushort* p = &bt->FirstPulseLength;
                for (int i = 0; i < bt->NumberPulses; i++) info.Add($"Impulsion {i + 1} (cycles) = {p[i]}");
                info.Add(""); info.Add(Size());
                break;
            }
            case 0x14:
            {
                var bt = (tTapeBlockType14*)d;
                int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                info.Add($"Impulsion d'un bit 0 (cycles) = {bt->ZeroBitPulseLength}");
                info.Add($"Impulsion d'un bit 1 (cycles) = {bt->OneBitPulseLength}");
                info.Add($"Bits utilisés du dernier octet = {bt->UsedBitsLastByte}");
                info.Add($"Pause après le bloc (ms) = {bt->PauseLength}");
                info.Add($"Longueur des données (octets) = {length} (&{length:X6})");
                info.Add(""); info.Add(Size());
                data = Copy(&bt->FirstData, length);
                break;
            }
            case 0x15:
            {
                var bt = (tTapeBlockType15*)d;
                int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                info.Add($"Cycles par échantillon = {bt->TStatesPerSampleNumber}");
                info.Add($"Pause après le bloc (ms) = {bt->PauseLength}");
                info.Add($"Bits utilisés du dernier octet = {bt->UsedBitsLastByte}");
                info.Add($"Longueur des données (octets) = {length} (&{length:X6})");
                info.Add(""); info.Add(Size());
                data = Copy(&bt->FirstData, length);
                param = new[] { ("Cycles par échantillon", (int)bt->TStatesPerSampleNumber) };
                break;
            }
            case 0x19:
            {
                var bt = (tTapeBlockType19*)d;
                int pilotTable = bt->PilotSyncNumberSymbolsInTable == 0 && bt->PilotSyncNumberSymbols != 0 ? 256 : bt->PilotSyncNumberSymbolsInTable;
                int dataTable = bt->DataNumberSymbolsInTable == 0 && bt->DataNumberSymbols != 0 ? 256 : bt->DataNumberSymbolsInTable;
                int bits = 1;
                while ((1 << bits) < bt->DataNumberSymbolsInTable) bits++;
                long stream = ((long)bits * bt->DataNumberSymbols + 7) / 8;
                info.Add("Pilote / synchro :");
                info.Add($"   Nombre de symboles = {bt->PilotSyncNumberSymbols}");
                info.Add($"   Impulsions max par symbole = {bt->PilotSyncMaxPulsesPerSymbol}");
                info.Add($"   Symboles dans la table = {pilotTable}");
                info.Add("");
                info.Add("Données :");
                info.Add($"   Nombre de symboles = {bt->DataNumberSymbols}");
                info.Add($"   Impulsions max par symbole = {bt->DataMaxPulsesPerSymbol}");
                info.Add($"   Symboles dans la table = {dataTable}");
                info.Add($"   Bits par donnée = {bits}");
                info.Add($"   Longueur du flux = {stream}");
                info.Add("");
                info.Add($"Pause après le bloc (ms) = {bt->PauseLength}");
                if (bt->DataNumberSymbols != 0)
                {
                    byte* p = &bt->FirstData;
                    if (bt->PilotSyncNumberSymbols != 0)
                    {
                        p += (1 + bt->PilotSyncMaxPulsesPerSymbol * 2) * pilotTable;     // symbols of the pilot
                        p += bt->PilotSyncNumberSymbols * 3;                               // its run lengths
                    }
                    p += (1 + bt->DataMaxPulsesPerSymbol * 2) * (dataTable == 0 ? 256 : dataTable);
                    data = Copy(p, (int)Math.Min(stream, b->length));
                }
                break;
            }
            case 0x20:
                info.Add($"Durée de la pause (ms) = {((tTapeBlockType20*)d)->PauseLength}");
                info.Add(""); info.Add(Size());
                break;
            case 0x21:
                info.Add($"Nom = {Ascii(&((tTapeBlockType21*)d)->FirstNameChar, ((tTapeBlockType21*)d)->NameLength)}");
                info.Add(""); info.Add(Size());
                break;
            case 0x22:
                break;
            case 0x2B:
            {
                byte level = ((tTapeBlockType2B*)d)->SignalLevel;
                info.Add($"Niveau du signal = {level} ({(level != 0 ? "haut" : "bas")})");
                info.Add(""); info.Add(Size());
                break;
            }
            case 0x30:
                info.Add($"Texte = {Ascii(&((tTapeBlockType30*)d)->FirstTextChar, ((tTapeBlockType30*)d)->TextLength)}");
                info.Add(""); info.Add(Size());
                break;
            case 0x31:
            {
                var bt = (tTapeBlockType31*)d;
                info.Add($"Durée d'affichage (secondes) = {bt->DisplayDuration}");
                info.Add($"Message = {Ascii(&bt->FirstMessageChar, bt->MessageLength)}");
                info.Add(""); info.Add(Size());
                break;
            }
            case 0x32:
            {
                var bt = (tTapeBlockType32*)d;
                byte* p = &bt->FirstTextID;
                for (int i = 0; i < bt->NumberOfTextStrings; i++)
                {
                    byte textId = p[0], len = p[1];
                    info.Add((textId == 0xFF ? "Commentaire(s)" : textId < ArchiveLabels.Length ? ArchiveLabels[textId] : $"Texte &{textId:X2}") + " :");
                    info.Add("> " + Ascii(p + 2, len));
                    p += len + 2;
                }
                info.Add(""); info.Add(Size());
                break;
            }
            case 0x33:
            {
                var bt = (tTapeBlockType33*)d;
                byte* p = &bt->FirstHardwareType;
                for (int i = 0; i < bt->NumberOfMachines; i++, p += 3)
                {
                    string type = p[0] < HardwareTypes.Length ? HardwareTypes[p[0]] : $"type &{p[0]:X2}";
                    string what = p[0] == 0 && p[1] < Computers.Length ? Computers[p[1]] : $"n° &{p[1]:X2}";
                    info.Add($"[{type}] {what} :");
                    info.Add(p[2] < HardwareValues.Length ? HardwareValues[p[2]] : $"valeur &{p[2]:X2}");
                    info.Add("");
                }
                info.Add(Size());
                break;
            }
            default:
                info.Add(Size());
                break;
        }
        return new CdtBlockDetail(index, id, CdtFullLabel(id), info, data, header, param);
    }

    /// <summary>The next block played is <paramref name="index"/> (TEmulator::TapeSetCurrentBlock).</summary>
    public void SetTapeBlock(int index)
    {
        tTape* t = Tape;
        if (t->blocks == null || index < 0 || index >= t->nb_blocks) return;
        t->pbTapeBlock = t->blocks[index].pbImageData;
        t->current_block = (uint)index;
        t->bTapeLevel = Native.TAPE_LEVEL_LOW;
        t->iTapeCycleCount = Native.TAPE_PLAY_START_PAUSE;
        if (Native.Engine_TapeGetNextBlock(t) != 0) t->timer_from_play_ms = t->blocks[t->current_block].time_offset_ms;
        else t->timer_from_play_ms = t->total_duration_ms;
        t->timer_play_ms = 0;
    }

    /// <summary>New timings of a block &amp;11, &amp;12 or &amp;15 (PanelButtonParamApplyClick), in the image in memory.</summary>
    public bool SetCdtParams(int index, int[] values)
    {
        tTape* t = Tape;
        if (t->blocks == null || index < 0 || index >= t->nb_blocks) return false;
        tTapeBlock* b = &t->blocks[index];
        byte* d = b->pbImageData + 1;
        foreach (int v in values) if (v < 0 || v > 0xFFFF) return false;
        switch (b->block_id)
        {
            case 0x11 when values.Length == 6:
            {
                var bt = (tTapeBlockType11*)d;
                bt->PilotPulseLength = (ushort)values[0]; bt->SyncFirstPulseLength = (ushort)values[1];
                bt->SyncSecondPulseLength = (ushort)values[2]; bt->ZeroBitPulseLength = (ushort)values[3];
                bt->OneBitPulseLength = (ushort)values[4]; bt->PilotToneLength = (ushort)values[5];
                return true;
            }
            case 0x12 when values.Length == 2:
                ((tTapeBlockType12*)d)->PulseLength = (ushort)values[0];
                ((tTapeBlockType12*)d)->NumberPulses = (ushort)values[1];
                return true;
            case 0x15 when values.Length == 1:
                ((tTapeBlockType15*)d)->TStatesPerSampleNumber = (ushort)values[0];
                return true;
        }
        return false;
    }
}

public sealed unsafe partial class CpcMachine
{
    /// <summary>
    /// The pulses of a CDT / TZX file (Cassette > Convertir): the engine plays it on a copy of the tape of the
    /// machine (the tape inserted is not touched), level after level.
    /// </summary>
    public TapePulses CdtToPulses(byte[] image)
    {
        tTape copy = *Tape;
        copy.pbTapeImage = null; copy.blocks = null; copy.pbCSWBuffer = null; copy.pbPPIBuffer = null;
        copy.nb_blocks = 0;
        byte* data = (byte*)Rt.Malloc((nuint)image.Length);
        try
        {
            image.AsSpan().CopyTo(new Span<byte>(data, image.Length));
            uint err = Native.Engine_TapeInsert(&copy, data, (uint)image.Length);
            if (err != 0) throw new InvalidDataException($"Ce fichier n'est pas une image cassette CDT/TZX valide (code 0x{err:X4}).");
        }
        finally { Rt.Free(data); }
        try
        {
            Native.Engine_TapeRewind(&copy);
            bool startHigh = copy.bTapeLevel != 0;
            var seconds = new List<double>(1 << 16);
            double scale = 1.0 / ((double)Native.CLOCK_Z80 * (1L << Native.CYCLE_ADJUST_SHIFT));
            double limit = (copy.total_duration_ms + 60000) / 1000.0;     // safety
            double total = 0, run = 0;
            bool level = startHigh;
            while (copy.dwTapeStage != Native.TAPE_END && total < limit)
            {
                copy.iTapeCycleCount = 0;
                Native.Engine_Tape_UpdateLevel(&copy);
                double d = copy.iTapeCycleCount * scale;
                bool now = copy.bTapeLevel != 0;
                if (now != level)
                {
                    if (run > 0) seconds.Add(run);
                    else if (seconds.Count == 0) startHigh = now;     // no time at the first level
                    run = 0;
                    level = now;
                }
                if (d > 0) { run += d; total += d; }
            }
            if (run > 0) seconds.Add(run);
            return new TapePulses(seconds.ToArray(), startHigh);
        }
        finally { Native.Engine_TapeEject(&copy); }
    }
}
