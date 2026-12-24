// CapriceForever.Core - The text of the execution history (window "Historique d'exécution" of the debugger): one
// line by instruction, from the oldest to the last executed, then the next one (the PC). Each line: its place before
// the stop (-1: the last instruction executed), the cycles since the reset, the address, the bytes, the instruction
// (disassembled from its bytes as they were when it ran), the registers before it, the name of the address or of the
// operand (labels, firmware). An interrupt taken (IFF1 cleared by something else than DI) is shown by a line.
using System;
using System.Collections.Generic;
using System.Text;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

public static class ExecutionHistoryText
{
    /// <summary>The text; <paramref name="name"/>: the name of an address (null: none).</summary>
    public static string Format(List<ExecutionRecord> records, ushort pc, bool iff1, Func<ushort, string> name)
    {
        StringBuilder sb = new();
        sb.AppendLine(Lang.F("Debugger.HistoryHeader", records.Count));
        sb.AppendLine();
        sb.AppendLine($"{"",7}  {Lang.T("Debugger.HistoryCycles"),12}  {Lang.T("Debugger.HistoryAddress"),-7}{Lang.T("Debugger.HistoryBytes"),-13}{Lang.T("Debugger.HistoryInstruction"),-20}AF   BC   DE   HL   IX   IY   SP");
        Dictionary<uint, CpcMachine.DasmLine> cache = [];
        for (int i = 0; i < records.Count; i++)
        {
            ExecutionRecord r = records[i];
            if (i > 0 && Interrupted(records[i - 1], r.Iff1))
                sb.AppendLine($"{"",9}{Lang.F("Debugger.HistoryInterrupt", r.Pc)}");
            CpcMachine.DasmLine line = Disassemble(r, cache);
            string bytes = line.Bytes.Length > 0 ? line.Bytes : $"{(byte)r.Bytes:X2}";
            sb.Append($"{i - records.Count,7}  {r.Cycles,12}  &{r.Pc:X4}  {bytes,-12} {line.Text,-20}");
            sb.Append($"{r.AF:X4} {r.BC:X4} {r.DE:X4} {r.HL:X4} {r.IX:X4} {r.IY:X4} {r.SP:X4}");
            string names = Names(r.Pc, line.Text, name);
            if (names != null)
                sb.Append("  ; ").Append(names);
            sb.AppendLine();
        }
        if (records.Count > 0 && Interrupted(records[^1], iff1))
            sb.AppendLine($"{"",9}{Lang.F("Debugger.HistoryInterrupt", pc)}");
        sb.Append($"{"▶",7}  {"",12}  &{pc:X4}  {Lang.T("Debugger.HistoryNext")}");
        string next = name?.Invoke(pc);
        if (next != null)
            sb.Append("  ; ").Append(next);
        sb.AppendLine();
        return sb.ToString();
    }

    /// <summary>
    /// An interrupt was taken after the instruction <paramref name="previous"/>: the interrupts were allowed after it
    /// (IFF1 before it, or an EI just before it) and not any more at the next one (IFF1 cleared by the interrupt), the
    /// instruction not being a DI.
    /// </summary>
    static bool Interrupted(ExecutionRecord previous, bool iff1Next) =>
        (previous.Iff1 || previous.EiPending) && !iff1Next && (byte)previous.Bytes != 0xF3;

    /// <summary>The instruction from its bytes (the same bytes at the same address: disassembled once).</summary>
    static CpcMachine.DasmLine Disassemble(ExecutionRecord r, Dictionary<uint, CpcMachine.DasmLine> cache)
    {
        uint key = r.Bytes ^ ((uint)r.Pc * 2654435761u);
        if (cache.TryGetValue(key, out CpcMachine.DasmLine line) && line.Address == r.Pc)
            return line;
        List<CpcMachine.DasmLine> lines = BinaryDisassembler.Disassemble(r.Code, r.Pc);
        line = lines.Count > 0 ? lines[0] : new CpcMachine.DasmLine(r.Pc, 1, $"{(byte)r.Bytes:X2}", $"db   #{(byte)r.Bytes:X2}");
        cache[key] = line;
        return line;
    }

    /// <summary>The name of the address of the instruction, then the one of its operand ("label: CALL TXT_OUTPUT").</summary>
    static string Names(ushort pc, string text, Func<ushort, string> name)
    {
        if (name == null)
            return null;
        string here = name(pc);
        string operand = CrossReferences.OperandAddress(text) is ushort a ? name(a) : null;
        if (here != null && operand != null)
            return $"{here}: → {operand}";
        return here != null ? here + ":" : operand != null ? "→ " + operand : null;
    }
}
