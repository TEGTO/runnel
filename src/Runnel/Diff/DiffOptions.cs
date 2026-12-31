namespace Runnel.Diff;

// How changes are shown, for all files.
internal sealed record DiffOptions
{
    // Old and new beside each other.
    public bool IsSplit { get; init; }

    public bool HidesWhitespace { get; init; }

    public bool WrapsLines { get; init; } = true;
}