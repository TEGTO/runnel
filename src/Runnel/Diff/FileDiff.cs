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
internal readonly record struct DiffLine(DiffLineKind Kind, int OldNumber, int NewNumber, int Start, int Length)
{
    public bool IsChange => Kind is DiffLineKind.Added or DiffLineKind.Deleted;
}

// Note says in words what lines can't show, such as a binary file.
internal sealed record FileDiff(string Text, IReadOnlyList<DiffLine> Lines, string? Note = null)
{
    // Whether single lines can be committed or discarded.
    public bool HasChoice { get; init; }

    public bool IsBinary { get; init; }

    // Not a file, but a commit of another repository.
    public bool IsSubmodule { get; init; }

    // Can be shown, but only when asked for, because it takes long.
    public bool IsHeldBack { get; init; }

    // Of what is kept outside of the repository.
    public (long? Old, long? New) Sizes { get; init; }

    // Set when Git will write the file with other line endings than it has now, such as ("LF", "CRLF").
    public (string From, string To)? LineEnds { get; init; }

    public static FileDiff Only(string note) => new(string.Empty, [], note);

    public ReadOnlySpan<char> TextOf(DiffLine line) => Text.AsSpan(line.Start, line.Length);
}