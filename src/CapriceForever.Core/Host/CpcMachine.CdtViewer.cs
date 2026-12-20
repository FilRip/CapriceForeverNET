// CapriceForever.Core - Content of a CDT / TZX tape (TFormCDTViewer of the original, Cassette > Voir le contenu):
// the blocks of the image (type, file name of the AMSDOS header, time offset, duration), the detail of a block
// (its fields, its data, the AMSDOS header record), the block played, a block chosen as the next one played, and
// the change of the timings of the turbo (&11), pure tone (&12) and direct recording (&15) blocks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    public static string CdtShortLabel(int id) => id switch
    {
        0x10 => Lang.T("CdtViewer.STDDATA"),
        0x11 => Lang.T("CdtViewer.TURBODATA"),
        0x12 => Lang.T("CdtViewer.PURETONE"),
        0x13 => Lang.T("CdtViewer.PULSES"),
        0x14 => Lang.T("CdtViewer.PUREDATA"),
        0x15 => Lang.T("CdtViewer.DIRECTREC"),
        0x18 => Lang.T("CdtViewer.CSWREC"),
        0x19 => Lang.T("CdtViewer.GENDATA"),
        0x20 => Lang.T("CdtViewer.PAUSE"),
        0x21 => Lang.T("CdtViewer.GROUP"),
        0x22 => Lang.T("CdtViewer.GROUPEND"),
        0x2B => Lang.T("CdtViewer.LEVEL"),
        0x30 => Lang.T("CdtViewer.TEXT"),
        0x31 => Lang.T("CdtViewer.MESSAGE"),
        0x32 => Lang.T("CdtViewer.ARCHIVEINFO"),
        0x33 => Lang.T("CdtViewer.HARDWARE"),
        _ => Lang.F("CdtViewer.BLOCKID", id),
    };

    public static string CdtFullLabel(int id) => id switch
    {
        0x10 => Lang.T("CdtViewer.STANDARDSPEEDDATA"),
        0x11 => Lang.T("CdtViewer.TURBOSPEEDDATA"),
        0x12 => Lang.T("CdtViewer.PURETONE"),
        0x13 => Lang.T("CdtViewer.SEQUENCEPULSESDIFFERENTLENGTHS"),
        0x14 => Lang.T("CdtViewer.PUREDATABLOCK"),
        0x15 => Lang.T("CdtViewer.DIRECTRECORDING"),
        0x18 => Lang.T("CdtViewer.CSWRECORDING"),
        0x19 => Lang.T("CdtViewer.GENERALIZEDDATA"),
        0x20 => Lang.T("CdtViewer.PAUSE"),
        0x21 => Lang.T("CdtViewer.GROUPSTART"),
        0x22 => Lang.T("CdtViewer.GROUPEND"),
        0x2B => Lang.T("CdtViewer.SIGNALLEVEL"),
        0x30 => Lang.T("CdtViewer.DESCRIPTION"),
        0x31 => Lang.T("CdtViewer.MESSAGE"),
        0x32 => Lang.T("CdtViewer.ARCHIVEINFORMATION"),
        0x33 => Lang.T("CdtViewer.HARDWARETYPE"),
        _ => Lang.F("CdtViewer.UNKNOWNBLOCK", id),
    };

    /// <summary>Colour of a type of block in the list (those of the original).</summary>
    public static int CdtColour(int id) => id switch
    {
        0x10 => 0xCACEFF,
        0x11 => 0xBDFFD6,
        0x12 => 0x5AF7CE,
        0x13 => 0x5AF3F7,
        0x14 => 0xC6F75A,
        0x15 => 0x00C54B,
        0x18 => 0xE0A878,
        0x19 => 0xE3DCC8,
        0x20 => 0xFFFFBD,
        0x21 => 0xF7B25A,
        0x22 => 0xF7B25A,
        0x2B => 0xA0CCA0,
        0x30 => 0xFFFFFF,
        0x31 => 0xF6DDFD,
        0x32 => 0xFF8080,
        0x33 => 0xFFFF80,
        _ => 0xFFFFFF,
    };

    static string Ascii(byte* p, int n)
    {
        StringBuilder sb = new(n);
        for (int i = 0; i < n; i++)
        {
            byte c = p[i];
            if (c == 0)
                break;
            sb.Append(c >= 32 && c < 127 ? (char)c : '.');
        }
        return sb.ToString();
    }

    static string Duration(uint ms) => ms / 60000 == 0 && ms / 1000 % 60 == 0 && ms < 1000 ? $"{ms} ms" : $"{ms / 60000:00} mn {ms / 1000 % 60:00} s";

    /// <summary>The tape and its blocks (OnCDTEvent).</summary>
    public CdtTapeInfo GetCdtInfo()
    {
        tTape* t = Tape;
        List<CdtBlockInfo> blocks = [];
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
                            tTapeBlockType11* bt = (tTapeBlockType11*)d;
                            int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                            if (IsTapeHeaderRecord(&bt->FirstData, length))
                            {
                                tTapeHeaderRecord* h = (tTapeHeaderRecord*)(&bt->FirstData + 1);
                                label += Lang.F("CdtViewer.FileBlock", Ascii((byte*)h->Filename, 16), h->BlockNumber);
                            }
                            break;
                        }
                    case 0x21:
                        label += Ascii(&((tTapeBlockType21*)d)->FirstNameChar, ((tTapeBlockType21*)d)->NameLength);
                        break;
                    case 0x30:
                        label += Ascii(&((tTapeBlockType30*)d)->FirstTextChar, ((tTapeBlockType30*)d)->TextLength);
                        break;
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
        if (length < 259 || d[0] != 0x2C)
            return false;
        byte* name = d + 1;
        byte last = (byte)'0';
        int i;
        for (i = 0; i < 16; i++)
        {
            byte c = name[i];
            if (c == 0)
            {
            }
            else if (c < ' ' || c > 'z' || last == 0)
                break;
            last = c;
        }
        if (i < 16 && last != 0)
            return false;
        ushort crc = (ushort)(Native.CRC_CCITT(d + 1, 256) ^ 0xFFFF);
        return crc == (ushort)(d[257] << 8 | d[258]);
    }

    static List<string> HeaderRecord(byte* d)
    {
        tTapeHeaderRecord* h = (tTapeHeaderRecord*)d;
        string type = (h->FileType & 1) != 0 ? Lang.T("CdtViewer.Protected") : "";
        type += ((h->FileType >> 1) & 7) switch
        {
            0 => "BASIC",
            1 => Lang.T("CdtViewer.Binary"),
            2 => Lang.T("CdtViewer.ScreenImage"),
            3 => "ASCII",
            _ => Lang.T("CdtViewer.Unassigned")
        };
        type += Lang.F("CdtViewer.Version", (h->FileType >> 4) & 15);
        ushort crc = (ushort)(Native.CRC_CCITT(d, 256) ^ 0xFFFF);
        return
        [
            Lang.T("CdtViewer.SystemFields"), "=================",
            Lang.F("CdtViewer.FileName", Ascii((byte*)h->Filename, 16)),
            Lang.F("CdtViewer.BlockNumber", h->BlockNumber, h->BlockNumber),
            Lang.F("CdtViewer.FileType", type),
            Lang.F("CdtViewer.DataLength", h->DataLength, h->DataLength),
            Lang.F("CdtViewer.DataAddress", h->DataLocation),
            Lang.F("CdtViewer.FirstBlock", h->FirstBlock, h->FirstBlock),
            Lang.F("CdtViewer.LastBlock", h->LastBlock, h->LastBlock),
            "",
            Lang.T("CdtViewer.UserFields"), "=======================",
            Lang.F("CdtViewer.LogicalLength", h->LogicalLength, h->LogicalLength),
            Lang.F("CdtViewer.ExecutionAddress", h->EntryAddress),
            "",
            Lang.F("CdtViewer.ComputedCRC", crc),
        ];
    }

    static string[] ArchiveLabels => new string[] {
        Lang.T("CdtViewer.FullTitle"), Lang.T("CdtViewer.Publisher"), Lang.T("CdtViewer.AuthorS"), Lang.T("CdtViewer.YearPublication"), Lang.T("CdtViewer.Language"), Lang.T("CdtViewer.TypeGameUtility"), Lang.T("CdtViewer.Price"),
        Lang.T("CdtViewer.ProtectionLoader"), Lang.T("CdtViewer.Origin"),
    };
    static string[] HardwareTypes => new string[] {
        Lang.T("CdtViewer.Computers"), Lang.T("CdtViewer.ExternalStorage"), Lang.T("CdtViewer.ROMRAMExpansions"), Lang.T("CdtViewer.Sound"), Lang.T("Main.Gamepads"), Lang.T("CdtViewer.Mice"), Lang.T("CdtViewer.OtherControllers"), Lang.T("CdtViewer.SerialPorts"),
        Lang.T("CdtViewer.ParallelPorts"), Lang.T("CdtViewer.Printers"), Lang.T("CdtViewer.Modems"), Lang.T("CdtViewer.Digitizers"), Lang.T("CdtViewer.Network"), Lang.T("CdtViewer.Keyboards"), Lang.T("CdtViewer.DConverters"), Lang.T("CdtViewer.EPROMProgrammers"), Lang.T("CdtViewer.Graphics"),
    };
    static string[] Computers => new string[] {
        "ZX Spectrum 16k", "ZX Spectrum 48k, Plus", "ZX Spectrum 48k ISSUE 1", "ZX Spectrum 128k (Sinclair)", Lang.T("CdtViewer.ZXSpectrum128k2Grey"),
        "ZX Spectrum 128k +2A, +3", "Timex Sinclair TC-2048", "Timex Sinclair TS-2068", "Pentagon 128", "Sam Coupe", "Didaktik M",
        "Didaktik Gama", "ZX-81 1k", Lang.T("CdtViewer.ZX8116kMore"), Lang.T("CdtViewer.ZXSpectrum128kSpanish"), Lang.T("CdtViewer.ZXSpectrumArabic"), "TK 90-X", "TK 95", "Byte",
        "Elwro", "ZS Scorpion", "Amstrad CPC 464", "Amstrad CPC 664", "Amstrad CPC 6128", "Amstrad CPC 464+", "Amstrad CPC 6128+",
        "Jupiter ACE", "Enterprise", "Commodore 64", "Commodore 128", "Inves Spectrum+", "Profi", "GrandRomMax", "Kay 1024",
        "Ice Felix HC 91", "Ice Felix HC 2000", "Amaterske RADIO Mistrum", "Quorum 128", "MicroART ATM", "MicroART ATM Turbo 2",
        "Chrome", "ZX Badaloc", "TS-1500", "Lambda", "TK-65", "ZX-97",
    };
    static string[] HardwareValues => new string[] {
        Lang.T("CdtViewer.TapeRUNSThisMachineWithThisHardware"),
        Lang.T("CdtViewer.TapeUSESThisHardwareFeaturesMachine"),
        Lang.T("CdtViewer.TapeRUNSButDoesNOTUSEThisHardwareNor"),
        Lang.T("CdtViewer.TapeDoesNOTRUNThisMachineWithThis"),
    };

    /// <summary>Detail of a block (ShowBlockTypeXX).</summary>
    public CdtBlockDetail GetCdtBlock(int index)
    {
        tTape* t = Tape;
        if (t->blocks == null || index < 0 || index >= t->nb_blocks)
            return null;
        tTapeBlock* b = &t->blocks[index];
        byte* d = b->pbImageData + 1;
        int id = b->block_id;
        List<string> info =
        [
            Lang.F("CdtViewer.Type", id),
            Lang.F("CdtViewer.Position", Duration(b->time_offset_ms)),
            Lang.F("CdtViewer.Duration", (b->duration_ms < 1000 ? $"{b->duration_ms} ms" : Duration(b->duration_ms))),
            "",
        ];
        byte[] data = null;
        List<string> header = null;
        (string, int)[] param = null;
        static byte[] Copy(byte* p, int n)
        {
            byte[] a = new byte[Math.Max(0, n)];
            for (int i = 0; i < a.Length; i++)
                a[i] = p[i];
            return a;
        }
        string Size() => Lang.F("CdtViewer.BlockSizeBytes", b->length, b->length);

        switch (id)
        {
            case 0x10:
                {
                    tTapeBlockType10* bt = (tTapeBlockType10*)d;
                    info.Add(Lang.F("CdtViewer.PauseAfterBlockMs", bt->PauseLength));
                    info.Add(Lang.F("CdtViewer.DataLengthBytes", bt->DataLength, bt->DataLength));
                    info.Add("");
                    info.Add(Size());
                    data = Copy(&bt->FirstData, bt->DataLength);
                    break;
                }
            case 0x11:
                {
                    tTapeBlockType11* bt = (tTapeBlockType11*)d;
                    int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                    info.Add(Lang.F("CdtViewer.PILOTPulseCycles2", bt->PilotPulseLength));
                    info.Add(Lang.F("CdtViewer.1stSYNCPulseCycles", bt->SyncFirstPulseLength));
                    info.Add(Lang.F("CdtViewer.2ndSYNCPulseCycles", bt->SyncSecondPulseLength));
                    info.Add(Lang.F("CdtViewer.Pulse0BitCycles", bt->ZeroBitPulseLength));
                    info.Add(Lang.F("CdtViewer.Pulse1BitCycles", bt->OneBitPulseLength));
                    info.Add(Lang.F("CdtViewer.PILOTTonePulses2", bt->PilotToneLength));
                    info.Add(Lang.F("CdtViewer.BitsUsedLastByte", bt->UsedBitsLastByte));
                    info.Add(Lang.F("CdtViewer.PauseAfterBlockMs", bt->PauseLength));
                    info.Add(Lang.F("CdtViewer.DataLengthBytes2", length, length));
                    info.Add("");
                    info.Add(Size());
                    data = Copy(&bt->FirstData, length);
                    if (IsTapeHeaderRecord(&bt->FirstData, length))
                        header = HeaderRecord(&bt->FirstData + 1);
                    param =
                    [
                    (Lang.T("CdtViewer.PILOTPulseCycles"), (int)bt->PilotPulseLength), (Lang.T("CdtViewer.1stSYNCPulse"), (int)bt->SyncFirstPulseLength),
                    (Lang.T("CdtViewer.2ndSYNCPulse"), (int)bt->SyncSecondPulseLength), (Lang.T("CdtViewer.Pulse0Bit"), (int)bt->ZeroBitPulseLength),
                    (Lang.T("CdtViewer.Pulse1Bit"), (int)bt->OneBitPulseLength), (Lang.T("CdtViewer.PILOTTonePulses"), (int)bt->PilotToneLength),
                ];
                    break;
                }
            case 0x12:
                {
                    tTapeBlockType12* bt = (tTapeBlockType12*)d;
                    info.Add(Lang.F("CdtViewer.PulseLengthCycles2", bt->PulseLength));
                    info.Add(Lang.F("CdtViewer.NumberPulses3", bt->NumberPulses, bt->NumberPulses));
                    info.Add("");
                    info.Add(Size());
                    param = [(Lang.T("CdtViewer.PulseLengthCycles"), (int)bt->PulseLength), (Lang.T("CdtViewer.NumberPulses2"), (int)bt->NumberPulses)];
                    break;
                }
            case 0x13:
                {
                    tTapeBlockType13* bt = (tTapeBlockType13*)d;
                    info.Add(Lang.F("CdtViewer.NumberPulses", bt->NumberPulses));
                    ushort* p = &bt->FirstPulseLength;
                    for (int i = 0; i < bt->NumberPulses; i++)
                        info.Add(Lang.F("CdtViewer.PulseCycles", i + 1, p[i]));
                    info.Add("");
                    info.Add(Size());
                    break;
                }
            case 0x14:
                {
                    tTapeBlockType14* bt = (tTapeBlockType14*)d;
                    int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                    info.Add(Lang.F("CdtViewer.Pulse0BitCycles", bt->ZeroBitPulseLength));
                    info.Add(Lang.F("CdtViewer.Pulse1BitCycles", bt->OneBitPulseLength));
                    info.Add(Lang.F("CdtViewer.BitsUsedLastByte", bt->UsedBitsLastByte));
                    info.Add(Lang.F("CdtViewer.PauseAfterBlockMs", bt->PauseLength));
                    info.Add(Lang.F("CdtViewer.DataLengthBytes2", length, length));
                    info.Add("");
                    info.Add(Size());
                    data = Copy(&bt->FirstData, length);
                    break;
                }
            case 0x15:
                {
                    tTapeBlockType15* bt = (tTapeBlockType15*)d;
                    int length = bt->DataLengthLSB | bt->DataLengthMSB << 16;
                    info.Add(Lang.F("CdtViewer.CyclesPerSample", bt->TStatesPerSampleNumber));
                    info.Add(Lang.F("CdtViewer.PauseAfterBlockMs", bt->PauseLength));
                    info.Add(Lang.F("CdtViewer.BitsUsedLastByte", bt->UsedBitsLastByte));
                    info.Add(Lang.F("CdtViewer.DataLengthBytes2", length, length));
                    info.Add("");
                    info.Add(Size());
                    data = Copy(&bt->FirstData, length);
                    param = [(Lang.T("CdtViewer.CyclesPerSample2"), (int)bt->TStatesPerSampleNumber)];
                    break;
                }
            case 0x19:
                {
                    tTapeBlockType19* bt = (tTapeBlockType19*)d;
                    int pilotTable = bt->PilotSyncNumberSymbolsInTable == 0 && bt->PilotSyncNumberSymbols != 0 ? 256 : bt->PilotSyncNumberSymbolsInTable;
                    int dataTable = bt->DataNumberSymbolsInTable == 0 && bt->DataNumberSymbols != 0 ? 256 : bt->DataNumberSymbolsInTable;
                    int bits = 1;
                    while ((1 << bits) < bt->DataNumberSymbolsInTable)
                        bits++;
                    long stream = ((long)bits * bt->DataNumberSymbols + 7) / 8;
                    info.Add(Lang.T("CdtViewer.PilotSync"));
                    info.Add(Lang.F("CdtViewer.NumberSymbols", bt->PilotSyncNumberSymbols));
                    info.Add(Lang.F("CdtViewer.MaxPulsesPerSymbol", bt->PilotSyncMaxPulsesPerSymbol));
                    info.Add(Lang.F("CdtViewer.SymbolsTable", pilotTable));
                    info.Add("");
                    info.Add(Lang.T("CdtViewer.Data2"));
                    info.Add(Lang.F("CdtViewer.NumberSymbols", bt->DataNumberSymbols));
                    info.Add(Lang.F("CdtViewer.MaxPulsesPerSymbol", bt->DataMaxPulsesPerSymbol));
                    info.Add(Lang.F("CdtViewer.SymbolsTable", dataTable));
                    info.Add(Lang.F("CdtViewer.BitsPerData", bits));
                    info.Add(Lang.F("CdtViewer.StreamLength", stream));
                    info.Add("");
                    info.Add(Lang.F("CdtViewer.PauseAfterBlockMs", bt->PauseLength));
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
                info.Add(Lang.F("CdtViewer.PauseDurationMs", ((tTapeBlockType20*)d)->PauseLength));
                info.Add("");
                info.Add(Size());
                break;
            case 0x21:
                info.Add(Lang.F("CdtViewer.Name", Ascii(&((tTapeBlockType21*)d)->FirstNameChar, ((tTapeBlockType21*)d)->NameLength)));
                info.Add("");
                info.Add(Size());
                break;
            case 0x22:
                break;
            case 0x2B:
                {
                    byte level = ((tTapeBlockType2B*)d)->SignalLevel;
                    info.Add(Lang.F("CdtViewer.SignalLevel", level, (level != 0 ? Lang.T("CdtViewer.High") : Lang.T("CdtViewer.Low"))));
                    info.Add("");
                    info.Add(Size());
                    break;
                }
            case 0x30:
                info.Add(Lang.F("CdtViewer.Text2", Ascii(&((tTapeBlockType30*)d)->FirstTextChar, ((tTapeBlockType30*)d)->TextLength)));
                info.Add("");
                info.Add(Size());
                break;
            case 0x31:
                {
                    tTapeBlockType31* bt = (tTapeBlockType31*)d;
                    info.Add(Lang.F("CdtViewer.DisplayTimeSeconds", bt->DisplayDuration));
                    info.Add($"Message = {Ascii(&bt->FirstMessageChar, bt->MessageLength)}");
                    info.Add("");
                    info.Add(Size());
                    break;
                }
            case 0x32:
                {
                    tTapeBlockType32* bt = (tTapeBlockType32*)d;
                    byte* p = &bt->FirstTextID;
                    for (int i = 0; i < bt->NumberOfTextStrings; i++)
                    {
                        byte textId = p[0], len = p[1];
                        info.Add((textId == 0xFF ? Lang.T("CdtViewer.CommentS") : textId < ArchiveLabels.Length ? ArchiveLabels[textId] : Lang.F("CdtViewer.Text", textId)) + " :");
                        info.Add("> " + Ascii(p + 2, len));
                        p += len + 2;
                    }
                    info.Add("");
                    info.Add(Size());
                    break;
                }
            case 0x33:
                {
                    tTapeBlockType33* bt = (tTapeBlockType33*)d;
                    byte* p = &bt->FirstHardwareType;
                    for (int i = 0; i < bt->NumberOfMachines; i++, p += 3)
                    {
                        string type = p[0] < HardwareTypes.Length ? HardwareTypes[p[0]] : Lang.F("CdtViewer.Type2", p[0]);
                        string what = p[0] == 0 && p[1] < Computers.Length ? Computers[p[1]] : $"n° &{p[1]:X2}";
                        info.Add($"[{type}] {what} :");
                        info.Add(p[2] < HardwareValues.Length ? HardwareValues[p[2]] : Lang.F("CdtViewer.Value", p[2]));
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
        if (t->blocks == null || index < 0 || index >= t->nb_blocks)
            return;
        t->pbTapeBlock = t->blocks[index].pbImageData;
        t->current_block = (uint)index;
        t->bTapeLevel = Native.TAPE_LEVEL_LOW;
        t->iTapeCycleCount = Native.TAPE_PLAY_START_PAUSE;
        if (Native.Engine_TapeGetNextBlock(t) != 0)
            t->timer_from_play_ms = t->blocks[t->current_block].time_offset_ms;
        else
            t->timer_from_play_ms = t->total_duration_ms;
        t->timer_play_ms = 0;
    }

    /// <summary>New timings of a block &amp;11, &amp;12 or &amp;15 (PanelButtonParamApplyClick), in the image in memory.</summary>
    public bool SetCdtParams(int index, int[] values)
    {
        tTape* t = Tape;
        if (t->blocks == null || index < 0 || index >= t->nb_blocks)
            return false;
        tTapeBlock* b = &t->blocks[index];
        byte* d = b->pbImageData + 1;
        foreach (int v in values)
            if (v < 0 || v > 0xFFFF)
                return false;
        switch (b->block_id)
        {
            case 0x11 when values.Length == 6:
                {
                    tTapeBlockType11* bt = (tTapeBlockType11*)d;
                    bt->PilotPulseLength = (ushort)values[0];
                    bt->SyncFirstPulseLength = (ushort)values[1];
                    bt->SyncSecondPulseLength = (ushort)values[2];
                    bt->ZeroBitPulseLength = (ushort)values[3];
                    bt->OneBitPulseLength = (ushort)values[4];
                    bt->PilotToneLength = (ushort)values[5];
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
        copy.pbTapeImage = null;
        copy.blocks = null;
        copy.pbCSWBuffer = null;
        copy.pbPPIBuffer = null;
        copy.nb_blocks = 0;
        byte* data = (byte*)Rt.Malloc((nuint)image.Length);
        try
        {
            image.AsSpan().CopyTo(new Span<byte>(data, image.Length));
            uint err = Native.Engine_TapeInsert(&copy, data, (uint)image.Length);
            if (err != 0)
                throw new InvalidDataException(Lang.F("CdtViewer.ThisFileNotValidCDTTZXTapeImageCode", err));
        }
        finally
        {
            Rt.Free(data);
        }
        try
        {
            Native.Engine_TapeRewind(&copy);
            bool startHigh = copy.bTapeLevel != 0;
            List<double> seconds = new(1 << 16);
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
                    if (run > 0)
                        seconds.Add(run);
                    else if (seconds.Count == 0)
                        startHigh = now;     // no time at the first level
                    run = 0;
                    level = now;
                }
                if (d > 0)
                {
                    run += d;
                    total += d;
                }
            }
            if (run > 0)
                seconds.Add(run);
            return new TapePulses(seconds.ToArray(), startHigh);
        }
        finally
        {
            Native.Engine_TapeEject(&copy);
        }
    }
}
