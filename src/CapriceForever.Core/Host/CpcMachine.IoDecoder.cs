// CapriceForever.Core - Input/output decoder (TFormINOUTEditor of the original, Outils > Éditeur d'entrées/sorties):
// what an IN or an OUT does on the CPC. The circuits are chosen by the address lines which are at 0 (A15-A14:
// Gate Array, A14: CRTC, A13: upper ROM, A12: printer, A11: PPI, A10+A7: FDC...); the explanation uses the
// current state of the circuits (pen selected by the Gate Array, register of the CRTC, of the PSG...).
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    static string[] CrtcRegisterNames => new string[] {
        Lang.T("IoDecoder.HorizontalTotal"), Lang.T("IoDecoder.HorizontalDisplayed"), Lang.T("IoDecoder.HSyncPosition"), Lang.T("IoDecoder.SyncWidths"),
        Lang.T("IoDecoder.VerticalTotal"), Lang.T("IoDecoder.VerticalAdjust"), Lang.T("IoDecoder.VerticalDisplayed"), Lang.T("IoDecoder.VSyncPosition"),
        Lang.T("IoDecoder.InterlaceSkew"), Lang.T("IoDecoder.LastCharacterLine"), Lang.T("IoDecoder.CursorStart"), Lang.T("IoDecoder.CursorEnd"),
        Lang.T("IoDecoder.StartAddressHigh"), Lang.T("IoDecoder.StartAddressLow"), Lang.T("IoDecoder.CursorHigh"), Lang.T("IoDecoder.CursorLow"),
        Lang.T("IoDecoder.LightPenHigh"), Lang.T("IoDecoder.LightPenLow"),
    };

    static string CrtcName(uint r) => r < CrtcRegisterNames.Length ? $"({CrtcRegisterNames[r]})" : r == 31 ? Lang.T("IoDecoder.Status") : Lang.T("IoDecoder.Unknown");

    /// <summary>
    /// Value read on a port (as IN would read it). Null for the data register of the FDC and that of the HD20, whose
    /// reading would change the state of the controller.
    /// </summary>
    public byte? ReadPort(ushort port)
    {
        if ((port & 0x0581) == 0x0101)
            return null;          // FDC data (A10 = 0, A7 = 0, A8 = 1, A0 = 1)
        if (_hd20 != null && port == 0xFBE0)
            return null;          // HD20 data: the next byte of the sector, or the status
        tLittleEndianRegister r = default;
        r.UShort.l = port;
        return Native.Engine_Z80_IN_Handler(NativeCPC, r);
    }

    /// <summary>The instruction at PC if it is an IN or an OUT (PanelButtonPeekPCClick).</summary>
    public IoInstruction IoAtPc()
    {
        Z80State z = GetZ80State();
        ushort pc = z.PC;
        byte a = (byte)(z.AF >> 8);
        byte op = PeekZ80(pc);
        byte n = PeekZ80((ushort)(pc + 1));
        switch (op)
        {
            case 0xD3:
                return new(pc, true, true, (ushort)(a << 8 | n), a, $"out (#{n:X2}),a");
            case 0xDB:
                {
                    ushort port = (ushort)(a << 8 | n);
                    return new(pc, true, false, port, ReadPort(port) ?? 0, $"in a,(#{n:X2})");
                }
            case 0xED:
                {
                    ushort bc = z.BC;
                    byte hl = PeekZ80(z.HL);
                    string[] regs = ["b", "c", "d", "e", "h", "l", "f", "a"];
                    if ((n & 0xC7) == 0x40)                               // IN r,(C)
                        return new(pc, true, false, bc, ReadPort(bc) ?? 0, $"in {regs[(n >> 3) & 7]},(c)");
                    if ((n & 0xC7) == 0x41)                               // OUT (C),r
                    {
                        int r = (n >> 3) & 7;
                        byte v = r switch
                        {
                            0 => (byte)(z.BC >> 8),
                            1 => (byte)z.BC,
                            2 => (byte)(z.DE >> 8),
                            3 => (byte)z.DE,
                            4 => (byte)(z.HL >> 8),
                            5 => (byte)z.HL,
                            6 => 0,
                            _ => a,
                        };
                        return new(pc, true, true, bc, v, r == 6 ? "out (c),0" : $"out (c),{regs[r]}");
                    }
                    switch (n)
                    {
                        case 0xA2:
                        case 0xAA:
                        case 0xB2:
                        case 0xBA:
                            return new(pc, true, false, bc, ReadPort(bc) ?? 0, n switch
                            {
                                0xA2 => "ini",
                                0xAA => "ind",
                                0xB2 => "inir",
                                _ => "indr"
                            });
                        case 0xA3:
                        case 0xAB:
                        case 0xB3:
                        case 0xBB:
                            return new(pc, true, true, bc, hl, n switch
                            {
                                0xA3 => "outi",
                                0xAB => "outd",
                                0xB3 => "otir",
                                _ => "otdr"
                            });
                    }
                    break;
                }
        }
        return new(pc, false, true, 0xFFFF, 0xFF, Disassemble(pc).Text);
    }

    /// <summary>What an OUT (or an IN) of <paramref name="value"/> on <paramref name="port"/> does (UpdateOperations).</summary>
    public List<string> DecodeIo(ushort port, byte value, bool output)
    {
        List<string> lines = [];
        tNativeCPC* cpc = NativeCPC;
        void Block(params string[] l)
        {
            lines.AddRange(l);
            lines.Add("");
        }

        // A15 = 0, A14 = 1: Gate Array (written only)
        if ((port & 0xC000) == 0x4000 && output)
        {
            switch ((value >> 6) & 3)
            {
                case 0:
                    Block(Lang.F("IoDecoder.GateArrayPenSelected", ((value & 0x10) != 0 ? Lang.T("IoDecoder.16Border") : $"{value & 0x0F}")));
                    break;
                case 1:
                    Block(Lang.F("IoDecoder.GateArrayPenHardwareColourINK", cpc->GateArray->pen, value & 0x1F, HardwareToFirmware[value & 0x1F]));
                    break;
                case 2:
                    Block(Lang.F("IoDecoder.GateArrayLowerROM", ((value & 0x04) != 0 ? Lang.T("IoDecoder.Disabled") : Lang.T("IoDecoder.Enabled"))),
                          Lang.F("IoDecoder.GateArrayUpperROM", ((value & 0x08) != 0 ? Lang.T("IoDecoder.Disabled") : Lang.T("IoDecoder.Enabled"))),
                          Lang.F("IoDecoder.GateArrayInterruptCounterReset", ((value & 0x10) != 0 ? 1 : 0)),
                          Lang.F("IoDecoder.GateArrayMode", value & 3));
                    break;
                case 3:
                    Block(Lang.F("IoDecoder.GateArrayRAMBank", (value >> 3) & 7), Lang.F("IoDecoder.GateArrayRAMConfiguration", value & 7, 0xC0 | value & 0x3F));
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
                    0 => Lang.F("IoDecoder.CRTCRegisterRSelected", value, (value <= 31 ? CrtcName(value) : Lang.T("IoDecoder.Unknown"))),
                    1 => $"CRTC : R{sel} {CrtcName(sel)} = {value} (&{value:X2})",
                    _ => Lang.T("IoDecoder.CRTCWriteWithoutEffectReadFunction"),
                });
            else
                Block(fn switch
                {
                    3 => Lang.F("IoDecoder.CRTCReadR", sel, CrtcName(sel), (sel < 18 ? cpc->CRTC->registers[sel] : 0)),
                    2 => Lang.T("IoDecoder.CRTCStatusRead"),
                    _ => Lang.T("IoDecoder.CRTCReadWithoutEffectWriteFunction"),
                });
        }

        // A13 = 0: upper ROM
        if ((port & 0x2000) == 0)
            Block(output ? Lang.F("IoDecoder.UpperROMROMSelected", value) : Lang.T("IoDecoder.UpperROMReadWithoutEffect"));

        // A12 = 0: printer
        if ((port & 0x1000) == 0)
            Block(output ? Lang.F("IoDecoder.PrinterDataStrobe", value & 0x7F, ((value & 0x80) != 0 ? Lang.T("IoDecoder.Active") : Lang.T("Hardware.Inactive"))) : Lang.T("IoDecoder.PrinterReadWithoutEffect"));

        // A11 = 0: PPI 8255
        if ((port & 0x0800) == 0)
            DecodePpi(lines, port, value, output);

        // A10 = 0 and A7 = 0: floppy disc controller
        if ((port & 0x0480) == 0)
            DecodeFdc(lines, port, value, output);

        // 4 MB extension: bank of 512 KB
        if (cpc->Use4MMemoryExtension != 0 && ((port >> 8) & 0xF8) == 0x78 && (value & 0xC0) == 0xC0 && output)
            Block(Lang.F("IoDecoder.Memory512KBBlockNo", 7 - ((port >> 8) & 7)));

        if (cpc->UseXMass != 0 && (port & 0xFFF8) == 0xFD08)
        {
            string reg = (port & 7) switch
            {
                0 => Lang.T("IoDecoder.Data"),
                1 => output ? Lang.T("IoDecoder.Functions") : Lang.T("IoDecoder.Error"),
                7 => output ? Lang.T("Hardware.Command2") : Lang.T("IoDecoder.State"),
                int r => Lang.F("IoDecoder.Register", r),
            };
            Block(Lang.F("IoDecoder.XMass", (output ? Lang.T("Hardware.Write") : Lang.T("Hardware.Read")), reg, value));
        }
        if (_hd20 != null && Hd20Drive.HandlesPort(port))
        {
            string reg = port switch
            {
                0xFBE0 => Lang.T("IoDecoder.Data"),
                0xFBE1 => Lang.T("IoDecoder.Hd20Phase"),
                0xFBE2 => output ? Lang.T("IoDecoder.Hd20Select") : Lang.T("IoDecoder.Hd20Present"),
                _ => Lang.T("IoDecoder.Hd20Reset"),
            };
            Block(Lang.F("IoDecoder.Hd20", output ? Lang.T("Hardware.Write") : Lang.T("Hardware.Read"), reg, value));
        }
        if (cpc->UseAlbireo != 0 && (port & 0xFE80) == 0xFE80)
            Block((port & 1) == 0
                ? Lang.F("IoDecoder.AlbireoData", (output ? Lang.T("Hardware.Write") : Lang.T("Hardware.Read")), value)
                : output ? Lang.F("IoDecoder.AlbireoCommand", value) : Lang.F("IoDecoder.AlbireoStatusRead", value));

        if (port == 0xFEE8)
            Block(Lang.T("IoDecoder.Multiface2ROMRAMPresentPage"));
        else if (port == 0xFEEA)
            Block(Lang.T("IoDecoder.Multiface2ROMRAMHiddenPageOUT"));

        if (lines.Count == 0)
            lines.Add(Lang.T("IoDecoder.NoChipSelectedThisPort"));
        else
            lines.RemoveAt(lines.Count - 1);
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
                            ? Lang.F("IoDecoder.PSGRegisterSelected", value)
                            : Lang.F("IoDecoder.PSGRegisterIfFunctionPSGWrite", psg->reg_select, value, value));
                    else
                        lines.Add(Lang.T("IoDecoder.PPIPortInput"));
                    break;
                case 1:
                    lines.Add(Lang.T("IoDecoder.PPIPortBShouldInput"));
                    break;
                case 2:
                    lines.Add((ppi->control & 1) == 0 ? Lang.F("IoDecoder.PPIKeyboardLine", value & 0x0F) : Lang.T("IoDecoder.PPILowerHalfPortCAsInput"));
                    if ((ppi->control & 0x08) == 0)
                    {
                        lines.Add(Lang.F("IoDecoder.PPITapeMotor", ((value & 0x10) != 0 ? 1 : 0)));
                        lines.Add(Lang.F("IoDecoder.PPITapeOutput", ((value & 0x20) != 0 ? 1 : 0)));
                        lines.Add(Lang.T("IoDecoder.PPIFunctionPSG") + ((value >> 6) & 3) switch
                        {
                            0 => Lang.T("Hardware.Inactive"),
                            1 => Lang.T("Hardware.Read"),
                            2 => Lang.T("Hardware.Write"),
                            _ => Lang.T("Hardware.RegisterSelect")
                        });
                    }
                    else
                        lines.Add(Lang.T("IoDecoder.PPIUpperHalfPortCAsInput"));
                    break;
                case 3:
                    if ((value & 0x80) != 0)
                    {
                        lines.Add(Lang.F("IoDecoder.PPIGroupModeGroupBMode", (value >> 5) & 3, (value >> 2) & 1));
                        lines.Add(Lang.F("IoDecoder.PPIPortAs", ((value & 0x10) != 0 ? Lang.T("Hardware.Input2") : Lang.T("Hardware.Output"))));
                        lines.Add(Lang.F("IoDecoder.PPIPortBAs", ((value & 0x02) != 0 ? Lang.T("Hardware.Input2") : Lang.T("Hardware.Output"))));
                        lines.Add(Lang.F("IoDecoder.PPIPortCHighAs", ((value & 0x08) != 0 ? Lang.T("Hardware.Input2") : Lang.T("Hardware.Output"))));
                        lines.Add(Lang.F("IoDecoder.PPIPortCLowAs", ((value & 0x01) != 0 ? Lang.T("Hardware.Input2") : Lang.T("Hardware.Output"))));
                    }
                    else
                        lines.Add(Lang.F("IoDecoder.PPIBitPortC", (value >> 1) & 7, value & 1));
                    break;
            }
        }
        else
        {
            switch (fn)
            {
                case 0:
                    lines.Add(Lang.F("IoDecoder.PPIPort", value));
                    if ((ppi->control & 0x10) != 0 && (psg->control & 0xC0) == 0x40 && psg->reg_select == 14
                        && (psg->RegisterAY.Index[7] & 0x40) == 0)
                        lines.Add(Lang.F("IoDecoder.PPILineKeyboardMatrix", cpc->keyboard_line & 0x0F, value));
                    break;
                case 1:
                    lines.Add(Lang.F("IoDecoder.PPIPortB", value));
                    if ((ppi->control & 2) != 0)
                    {
                        lines.Add(Lang.F("IoDecoder.PPITapePrinterBusyEXP", (value >> 7) & 1, (value >> 6) & 1, (value >> 5) & 1));
                        lines.Add(Lang.F("IoDecoder.PPI50HzBrandVSYNC", (value >> 4) & 1, (value >> 1) & 7, value & 1));
                    }
                    else
                        lines.Add(Lang.T("IoDecoder.PPIPortBShouldInput2"));
                    break;
                case 2:
                    lines.Add(Lang.F("IoDecoder.PPIPortC", value));
                    if ((ppi->control & 9) != 0)
                        lines.Add(Lang.T("IoDecoder.PPIPortCShouldOutput"));
                    break;
                default:
                    lines.Add(Lang.T("IoDecoder.PPIReadForbiddenControlRegister"));
                    break;
            }
        }
        lines.Add("");
    }

    static void DecodeFdc(List<string> lines, ushort port, byte value, bool output)
    {
        if ((port & 0x0100) == 0)
            lines.Add(output ? Lang.F("IoDecoder.FDCDriveMotor", value & 1) : Lang.T("IoDecoder.FDCReadWithoutEffectMotor"));
        else if ((port & 1) == 0)
            lines.Add(output ? Lang.T("IoDecoder.FDCWriteForbiddenStatusRegister") : Lang.F("IoDecoder.FDCStatusRegisterMSR", value));
        else
            lines.Add(output ? Lang.F("IoDecoder.FDCDataWrite", value) : Lang.T("IoDecoder.FDCDataReadNotDoneHereWouldChange"));
        lines.Add("");
    }
}
