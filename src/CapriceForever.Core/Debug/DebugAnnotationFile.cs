using System;

namespace CapriceForever.Core.Debug;

/// <summary>A file of annotations saved (folder Debugger): its name, its date, its number of annotations.</summary>
public sealed record DebugAnnotationFile(string Path, string Name, DateTime Saved, int Count)
{
    public override string ToString() => $"{Name}  ({Count}, {Saved:g})";
}
