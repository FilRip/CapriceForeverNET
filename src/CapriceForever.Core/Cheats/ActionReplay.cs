// CapriceForever.Core - Search of the Action Replay (TFormActionReplay of the original): finds the address of a
// counter (lives, energy, time...) by comparing the memory written by the Z80 between two moments of the game.
// Reset takes a picture of the 64 KB; each filter keeps only the addresses whose byte is now equal, different,
// lower or higher than its previous value (or than a fixed value). The 4 banks of 16 KB can be left out.
using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Cheats;

public enum ActionReplayFilter { Equal, Different, Lower, Higher }

/// <summary>An address still matching: its value before the last filter and now.</summary>
public readonly record struct ActionReplayMatch(int Address, byte Before, byte Now);

public sealed class ActionReplaySearch
{
    public const int MemorySize = 0x10000;

    readonly byte[] _beforePrevious = new byte[MemorySize];
    readonly byte[] _previous = new byte[MemorySize];
    readonly bool[] _match = new bool[MemorySize];
    readonly bool[] _banks = { true, true, true, true };

    /// <summary>Number of addresses still matching.</summary>
    public int Count { get; private set; }

    /// <summary>Bank of 16 KB (0: &amp;0000-&amp;3FFF ... 3: &amp;C000-&amp;FFFF) searched or left out.</summary>
    public bool IsBankUsed(int bank) => _banks[bank & 3];

    /// <summary>Leaves out (or takes again at the next reset) a bank: its addresses no longer match.</summary>
    public void SetBank(int bank, bool used)
    {
        _banks[bank & 3] = used;
        if (!used) Array.Fill(_match, false, (bank & 3) * 0x4000, 0x4000);
        Recount();
    }

    /// <summary>New search: every address of the banks used matches, with its value now.</summary>
    public void Reset(ReadOnlySpan<byte> memory)
    {
        for (int i = 0; i < MemorySize; i++)
        {
            _previous[i] = _beforePrevious[i] = memory[i];
            _match[i] = _banks[i >> 14];
        }
        Recount();
    }

    /// <summary>
    /// Keeps the addresses whose byte now compares with its previous value (or with <paramref name="fixedValue"/>).
    /// </summary>
    public void Filter(ReadOnlySpan<byte> memory, ActionReplayFilter filter, byte? fixedValue = null)
    {
        for (int i = 0; i < MemorySize; i++)
        {
            if (!_match[i]) continue;
            byte now = memory[i];
            byte reference = fixedValue ?? _previous[i];
            bool keep = filter switch
            {
                ActionReplayFilter.Equal => now == reference,
                ActionReplayFilter.Different => now != reference,
                ActionReplayFilter.Lower => now < reference,
                _ => now > reference,
            };
            if (keep)
            {
                _beforePrevious[i] = _previous[i];
                _previous[i] = now;
            }
            else _match[i] = false;
        }
        Recount();
    }

    /// <summary>The addresses still matching (at most <paramref name="max"/>).</summary>
    public List<ActionReplayMatch> Results(int max = int.MaxValue)
    {
        var list = new List<ActionReplayMatch>(Math.Min(Count, Math.Min(max, 4096)));
        for (int i = 0; i < MemorySize && list.Count < max; i++)
            if (_match[i]) list.Add(new ActionReplayMatch(i, _beforePrevious[i], _previous[i]));
        return list;
    }

    void Recount()
    {
        int n = 0;
        foreach (bool m in _match) if (m) n++;
        Count = n;
    }
}
