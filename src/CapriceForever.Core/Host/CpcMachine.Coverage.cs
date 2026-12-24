// CapriceForever.Core - The code coverage of the debugger: each byte where an instruction started is marked, with the
// times it ran and its cycles (the time until the next instruction, interrupts included), by page of the memory
// (RAM bank, ROM: the same address can be RAM or ROM). Kept with the execution history (CpcMachine.History.cs:
// while the debugger is open); the disassembler knows then what is code, and the heat map shows where the time goes.
using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    readonly Dictionary<nint, CoveragePage> _coverage = [];
    readonly nint[] _coverageBase = new nint[4];
    readonly CoveragePage[] _coveragePage = new CoveragePage[4];
    CoveragePage _lastPage;
    int _lastOffset;
    ulong _lastTime;

    /// <summary>The cycles counted by the coverage (all the instructions).</summary>
    public long CoverageCycles { get; private set; }

    /// <summary>The coverage forgotten (Réinitialiser).</summary>
    public void ResetCoverage()
    {
        _coverage.Clear();
        Array.Clear(_coverageBase);
        Array.Clear(_coveragePage);
        _lastPage = null;
        CoverageCycles = 0;
    }

    /// <summary>The next instruction starts a new count of time (the history was stopped).</summary>
    void RestartCoverageTime() => _lastPage = null;

    /// <summary>Hook of the engine (from RecordExecution): the instruction at <paramref name="pc"/> is about to run.</summary>
    void CountExecution(tNativeCPC* cpc, ushort pc, uint bytes)
    {
        int slot = pc >> 14;
        byte* bank = (&cpc->membank_read_0)[slot];
        ulong now = cpc->timer_from_reset;
        if (_lastPage != null && now >= _lastTime)
        {
            long spent = (long)(now - _lastTime);
            _lastPage.Cycles[_lastOffset] += spent;
            CoverageCycles += spent;
        }
        if (bank == null)
        {
            _lastPage = null;
            return;
        }
        CoveragePage page = _coveragePage[slot];
        if (page == null || _coverageBase[slot] != (nint)bank)
        {
            page = Page((nint)bank);
            _coveragePage[slot] = page;
            _coverageBase[slot] = (nint)bank;
        }
        int offset = pc & 0x3FFF;
        page.Count[offset]++;
        _lastPage = page;
        _lastOffset = offset;
        _lastTime = now;
        // a routine: the address of a CALL (even not taken), of a RST
        byte op = (byte)bytes;
        ushort target;
        if (op == 0xCD || (op & 0xC7) == 0xC4)
            target = (ushort)(bytes >> 8);
        else if ((op & 0xC7) == 0xC7)
            target = (ushort)(op & 0x38);
        else
            return;
        byte* targetBank = (&cpc->membank_read_0)[target >> 14];
        if (targetBank != null)
            Page((nint)targetBank).Entry[target & 0x3FFF] = true;
    }

    CoveragePage Page(nint bank)
    {
        if (!_coverage.TryGetValue(bank, out CoveragePage page))
            _coverage[bank] = page = new CoveragePage();
        return page;
    }

    /// <summary>The page of the memory shown by the debugger at an address (block: as <see cref="PeekBlock"/>).</summary>
    byte* PageOf(int block, ushort address)
    {
        if (BlockShowsRomAt(block, address))
            return block == LowerRomBlock ? NativeCPC->pbROMlo : NativeCPC->memmap_ROM[UpperRomOfBlock(block)];
        if (block <= 0)
            return (&NativeCPC->membank_read_0)[address >> 14];
        long a = (long)block * 0x10000 + (address & 0xC000);
        return a < (long)NativeCPC->ram_size * 1024 ? NativeCPC->pbRAM + a : null;
    }

    /// <summary>An instruction started at this address (in the memory shown by the debugger) and ran.</summary>
    public bool ExecutedAt(int block, ushort address) => CoverageAt(block, address).Count > 0;

    /// <summary>The times an instruction started at this address ran, its cycles; a routine starts there (called).</summary>
    public (int Count, long Cycles, bool Entry) CoverageAt(int block, ushort address)
    {
        byte* bank = PageOf(block, address);
        if (bank == null || !_coverage.TryGetValue((nint)bank, out CoveragePage page))
            return (0, 0, false);
        int i = address & 0x3FFF;
        return (page.Count[i], page.Cycles[i], page.Entry[i]);
    }

    /// <summary>
    /// The heat map of the memory shown (block): the routines that took the most time. Each instruction that ran goes
    /// to the routine before it (an address called by a CALL or a RST, or named: <paramref name="named"/>), at most
    /// &amp;800 bytes before, otherwise it is its own routine.
    /// </summary>
    public List<RoutineHeat> CoverageRoutines(int block, Func<ushort, bool> named)
    {
        int[] count = new int[0x10000];
        long[] cycles = new long[0x10000];
        bool[] entry = new bool[0x10000];
        for (int p = 0; p < 4; p++)
        {
            ushort start = (ushort)(p * 0x4000);
            byte* bank = PageOf(block, start);
            if (bank == null || !_coverage.TryGetValue((nint)bank, out CoveragePage page))
                continue;
            Array.Copy(page.Count, 0, count, start, CoveragePage.Size);
            Array.Copy(page.Cycles, 0, cycles, start, CoveragePage.Size);
            Array.Copy(page.Entry, 0, entry, start, CoveragePage.Size);
        }
        Dictionary<ushort, (long Cycles, int Instructions, long Executions)> routines = [];
        int routine = -1;
        for (int a = 0; a < 0x10000; a++)
        {
            if (entry[a] || (count[a] > 0 && named?.Invoke((ushort)a) == true))
                routine = a;
            if (count[a] == 0)
                continue;
            if (routine < 0 || a - routine > 0x800)
                routine = a;
            routines.TryGetValue((ushort)routine, out (long Cycles, int Instructions, long Executions) r);
            routines[(ushort)routine] = (r.Cycles + cycles[a], r.Instructions + 1, r.Executions + count[a]);
        }
        List<RoutineHeat> list = [];
        foreach (KeyValuePair<ushort, (long Cycles, int Instructions, long Executions)> r in routines)
            list.Add(new RoutineHeat(r.Key, r.Value.Cycles, r.Value.Instructions, r.Value.Executions));
        list.Sort((x, y) => y.Cycles.CompareTo(x.Cycles));
        return list;
    }

    /// <summary>For the tests: the instructions marked in the memory shown.</summary>
    public int CoverageInstructions(int block)
    {
        int n = 0;
        for (int a = 0; a < 0x10000; a++)
            if (ExecutedAt(block, (ushort)a))
                n++;
        return n;
    }
}
