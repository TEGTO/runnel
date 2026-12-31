using Runnel.Git;
using Runnel.Window;

namespace Runnel.Remotes;

internal enum SyncAction
{
    PublishRepository,
    PublishBranch,
    Fetch,
    Pull,
    Push,
    ForcePush,
    ResetAndPull,
}

// What the last button of the toolbar offers. Action is null when nothing can be done; Others are behind its arrow.
internal sealed record SyncStep(SyncAction? Action, string Title, string Description, IReadOnlyList<SyncAction> Others)
{
    // RewrittenFrom is where the remote was when the branch was rewritten here, FailedAt when a fetch in the background got no answer since the last good one.
    public static SyncStep For(RepositoryStatus status, BranchList branches, string? rewrittenFrom, DateTimeOffset now, int newTags = 0, DateTimeOffset? failedAt = null)
    {
        var fetched = branches.FetchedAt is { } at ? $"Last fetched {Ago.Text(at, now)}" : "Never fetched";
        // Git notes the time of a failed one too.
        fetched = failedAt is { } failure ? $"Fetch failed {Ago.Text(failure, now)}" : fetched;
        if (branches.Remote is not { } remote)
        {
            return new SyncStep(SyncAction.PublishRepository, "Publish repository", "Publish this repository to a remote", []);
        }

        if (status.Head == null)
        {
            return new SyncStep(SyncAction.Fetch, $"Fetch {remote}", fetched, []);
        }

        if (status.Branch == null)
        {
            return new SyncStep(null, "Publish branch", branches.Operation?.Kind == OperationKind.Rebase ? "Rebase in progress" : "Cannot publish detached HEAD", []);
        }

        if (branches.Find(status.Branch) is not { Upstream: not null } branch || branches.UpstreamOf(branch) is not { } upstream)
        {
            var isGone = branches.Find(status.Branch)?.Upstream != null;
            return new SyncStep(SyncAction.PublishBranch, "Publish branch", isGone ? $"It was deleted on {remote}" : $"Publish this branch to {HostOf(branches)}", [SyncAction.Fetch]);
        }

        return (status.Ahead, status.Behind) switch
        {
            (0, 0) when newTags == 0 => new SyncStep(SyncAction.Fetch, $"Fetch {remote}", fetched, []),
            ( > 0, > 0) when rewrittenFrom == upstream.Tip => new SyncStep(SyncAction.ForcePush, $"Force push {remote}", fetched, [SyncAction.Fetch, SyncAction.Pull, SyncAction.ResetAndPull]),
            // After a reset to an older commit.
            (0, > 0) when rewrittenFrom == upstream.Tip => new SyncStep(SyncAction.ForcePush, $"Force push {remote}", fetched, [SyncAction.Fetch, SyncAction.Pull]),
            ( > 0, > 0) => new SyncStep(SyncAction.Pull, $"Pull {remote}", fetched, [SyncAction.Fetch, SyncAction.ForcePush, SyncAction.ResetAndPull]),
            (_, > 0) => new SyncStep(SyncAction.Pull, $"Pull {remote}", fetched, [SyncAction.Fetch]),
            _ => new SyncStep(SyncAction.Push, $"Push {remote}", fetched, [SyncAction.Fetch]),
        };
    }

    private static string HostOf(BranchList branches) => HostPages.For(branches.RemoteUrl)?.HostName ?? "the remote";
}