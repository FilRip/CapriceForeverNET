using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Host;

public sealed class BasicSnapshot
{
    public bool Basic10 { get; init; }
    public int ProgramStart { get; init; }
    public int ProgramEnd { get; init; }
    public int VariablesStart { get; init; }
    public int ArraysStart { get; init; }
    public int FreeStart { get; init; }
    public int FreeEnd { get; init; }
    public int Himem { get; init; }
    /// <summary>Line being run (null: direct mode, no program running).</summary>
    public int? CurrentLine { get; init; }
    /// <summary>Address of the line being run (its length field).</summary>
    public int CurrentLineAddress { get; init; }
    public int FreeBytes => Math.Max(0, FreeEnd - FreeStart);
    public int ProgramBytes => Math.Max(0, ProgramEnd - ProgramStart);
    public List<BasicVariable> Variables { get; } = [];
    public List<BasicArray> Arrays { get; } = [];
    public string Error { get; set; }
}
