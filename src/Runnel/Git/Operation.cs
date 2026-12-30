namespace Runnel.Git;

internal enum OperationKind
{
    Merge,
    Rebase,
    CherryPick,
    Revert,

    // Changes that were put aside and don't fit any more. Git keeps no note of this one.
    Stash,
}

// One that has stopped halfway. Ours and Theirs name the two sides the way Git means them: in a rebase, "ours" is what the commits are put on.
internal sealed record Operation(OperationKind Kind, string? Ours, string? Theirs)
{
    public string Name => Kind switch
    {
        OperationKind.CherryPick => "cherry-pick",
        OperationKind.Stash => "stash",
        _ => Kind.ToString().ToLowerInvariant(),
    };
}