// CapriceForever.Core - A routine of the heat map of the code coverage: its start, the cycles of its instructions
// (not those of the routines it calls), the instructions of it that ran and how many times they ran.
namespace CapriceForever.Core.Host;

public readonly record struct RoutineHeat(ushort Address, long Cycles, int Instructions, long Executions);
