namespace Runnel.Diff;

internal enum DiffLineKind : byte
{
    Block,
    Unchanged,
    Added,
    Deleted,
    Remark,
}

// Points into the text of its diff instead of holding a copy. A line number of 0 means it isn't in that version.
internal readonly record struct DiffLine(DiffLineKind Kind, int OldNumber, int NewNumber, int Start, int Length);

// Note says in words what lines can't show, such as a binary file.
internal sealed record FileDiff(string Text, IReadOnlyList<DiffLine> Lines, string? Note = null)
{
    public static FileDiff Only(string note) => new(string.Empty, [], note);

    public ReadOnlySpan<char> TextOf(DiffLine line) => Text.AsSpan(line.Start, line.Length);
}