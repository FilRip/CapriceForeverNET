using System;

namespace CapriceForever.Core.Debug;

public sealed class Z80AssemblerException : Exception
{
    public Z80AssemblerException(string message) : base(message)
    {
    }
}
