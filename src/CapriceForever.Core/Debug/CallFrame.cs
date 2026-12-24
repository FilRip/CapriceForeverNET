// CapriceForever.Core - A call found in the stack (CallStack): where its return address is kept, the instruction that
// made the call, the routine called.
namespace CapriceForever.Core.Debug;

public readonly record struct CallFrame(ushort StackAddress, ushort ReturnAddress, ushort CallSite, ushort Target, string Instruction);
