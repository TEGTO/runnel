namespace Runnel.Git;

internal enum ChangeKind
{
    New,
    Modified,
    Deleted,
    Renamed,
    Conflicted,
}

// Paths are relative to the repository, with forward slashes. IsTracked: Git knows the file, so it can compare it.
// Sides is only for a conflict: what each of the two did with the file, in Git's letters.
internal sealed record ChangedFile(string Path, ChangeKind Kind, bool IsTracked = true, string? OldPath = null, string? Sides = null);

// Head is null before the first commit, Branch while no branch is checked out.
internal sealed record RepositoryStatus(string? Head, string? Branch, string? Upstream, int Ahead, int Behind, IReadOnlyList<ChangedFile> Files)
{
    // The branch follows one that is not on the remote, or not any more.
    public bool IsUpstreamGone { get; init; }
}