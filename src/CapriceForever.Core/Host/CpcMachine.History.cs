// CapriceForever.Core - The execution history of the debugger: the last instructions executed by the Z80 ("how did it
// get there?"). While the debugger is open, the engine calls RecordExecution before each instruction (hook of
// tools/patches.py in Native_CPCExecute.g.cs): its address, its bytes, the registers, kept in a ring; and counted
// by the code coverage (CpcMachine.Coverage.cs).
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>The instructions kept (the oldest are forgotten).</summary>
    public const int HistorySize = 16384;

    /// <summary>The history is kept (the debugger is open): the hook of the engine is called.</summary>
    internal static bool ExecutionHistoryActive;

    readonly ExecutionRecord[] _history = new ExecutionRecord[HistorySize];
    int _historyNext;
    int _historyCount;

    /// <summary>Keeps the history of the instructions executed (true while the debugger is open).</summary>
    public bool HistoryEnabled
    {
        get => ExecutionHistoryActive;
        set
        {
            ExecutionHistoryActive = value;
            RestartCoverageTime();
            if (!value)
                ClearHistory();
        }
    }

    /// <summary>The instructions kept, from the oldest to the last executed.</summary>
    public List<ExecutionRecord> GetHistory()
    {
        List<ExecutionRecord> list = new(_historyCount);
        int start = (_historyNext - _historyCount + HistorySize) % HistorySize;
        for (int i = 0; i < _historyCount; i++)
            list.Add(_history[(start + i) % HistorySize]);
        return list;
    }

    public void ClearHistory()
    {
        _historyNext = 0;
        _historyCount = 0;
    }

    /// <summary>Hook of the engine, before an instruction: it is kept.</summary>
    internal static void RecordExecution(tNativeCPC* cpc)
    {
        CpcMachine m = _running;
        // the image of a frame gone back (CpcMachine.Rewind.cs): not executed by the program
        if (m == null || m._rwRendering)
            return;
        tZ80Regs* r = &cpc->Z80->Regs;
        ushort pc = r->PC.UShort.l;
        uint bytes = 0;
        for (int i = 0; i < 4; i++)
        {
            ushort a = (ushort)(pc + i);
            byte* bank = (&cpc->membank_read_0)[a >> 14];
            bytes |= (uint)(bank == null ? 0xFF : bank[a & 0x3FFF]) << (8 * i);
        }
        m._history[m._historyNext] = new ExecutionRecord(pc, bytes, r->AF.UShort.l, r->BC.UShort.l, r->DE.UShort.l, r->HL.UShort.l,
            r->IX.UShort.l, r->IY.UShort.l, r->SP.UShort.l, r->IFF1 != 0, r->EI_issued == 1, cpc->timer_from_reset);
        m.CountExecution(cpc, pc, bytes);
        m._historyNext = (m._historyNext + 1) % HistorySize;
        if (m._historyCount < HistorySize)
            m._historyCount++;
    }
}
