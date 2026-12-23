namespace CapriceForever.Core.Debug;

/// <summary>
/// What the user wrote at an address of the debugger: a label (name of a routine, of a variable) and a comment (one
/// or more lines), with the bytes found there when it was written (to recognise the same program later).
/// </summary>
public sealed class DebugAnnotation
{
    public string Label;
    public string Comment;
    public byte[] Fingerprint;

    public bool IsEmpty => string.IsNullOrEmpty(Label) && string.IsNullOrEmpty(Comment);
}
