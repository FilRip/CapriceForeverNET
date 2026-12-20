// CapriceForever.Core - Search of the Action Replay (TFormActionReplay of the original): finds the address of a
// counter (lives, energy, time...) by comparing the memory written by the Z80 between two moments of the game.
// Reset takes a picture of the 64 KB; each filter keeps only the addresses whose byte is now equal, different,
// lower or higher than its previous value (or than a fixed value). The 4 banks of 16 KB can be left out.

namespace CapriceForever.Core.Cheats;

public enum ActionReplayFilter
{
    Equal,
    Different,
    Lower,
    Higher
}
