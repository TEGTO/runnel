using Runnel.Git;

namespace Runnel.Repositories;

// In the order of the summary.
internal enum PullOutcome
{
    Failed,
    Pulled,
    Skipped,
    UpToDate,
}

// Text says why, or how much.
internal sealed record PullResult(string Path, PullOutcome Outcome, string Text, RepositoryState? State = null);

// Brings a repository up to date that nobody is looking at, so only where nothing can go wrong: no changes, no commits of its own.
internal static class PullAll
{
    public const int AtOnce = 4;
    private const int MaxOutput = 64 << 20;

    // Never throws. Only fetching can be cancelled.
    public static async Task<PullResult> RunAsync(GitRunner git, string root, Action<GitProgress> report, CancellationToken cancel)
    {
        try
        {
            return await PullAsync(git, root, report, cancel);
        }
        catch (OperationCanceledException)
        {
            return new PullResult(root, PullOutcome.Skipped, "stopped");
        }
        catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
        {
            return new PullResult(root, PullOutcome.Failed, ex.Message);
        }
    }

    private static async Task<PullResult> PullAsync(GitRunner git, string root, Action<GitProgress> report, CancellationToken cancel)
    {
        if (!RepositoryFiles.IsRoot(root))
        {
            return new PullResult(root, PullOutcome.Skipped, "its folder is not there");
        }

        var reader = new RepositoryReader(git, root);
        var before = await reader.ReadStatusAsync(cancel);
        if (RemoteFor(before.Upstream, [.. RepositoryFiles.ReadRemotes(root).Keys]) is not { } remote)
        {
            return new PullResult(root, PullOutcome.Skipped, "it has no remote", RepositoryState.Of(before, root));
        }

        await new RemoteClient(git, root, report, cancel).FetchAsync(remote);
        var status = await reader.ReadStatusAsync(cancel);
        var state = RepositoryState.Of(status, root);
        if (ReasonToSkip(status) is { } reason)
        {
            return new PullResult(root, PullOutcome.Skipped, reason, state);
        }

        if (status.Behind == 0)
        {
            return new PullResult(root, PullOutcome.UpToDate, string.Empty, state);
        }

        // Whatever is checked out by now: a name could belong to another branch than the one that was looked at.
        _ = RepositoryReader.Checked(await git.RunAsync(root, ["merge", "--ff-only", "@{upstream}"], MaxOutput, CancellationToken.None));
        return new PullResult(root, PullOutcome.Pulled, status.Behind == 1 ? "1 commit" : $"{status.Behind} commits", state with { Behind = 0 });
    }

    // Null when it may be pulled, or is up to date.
    public static string? ReasonToSkip(RepositoryStatus status) => status switch
    {
        { Branch: null } => "no branch is checked out",
        { Upstream: null } or { IsUpstreamGone: true } => $"{status.Branch} is not on the remote",
        { Behind: 0 } => null,
        { Ahead: > 0 } => $"{status.Branch} has commits that were not pushed",
        { Files.Count: > 0 } => "it has local changes",
        _ => null,
    };

    // The one of the branch, else "origin", else the first one.
    public static string? RemoteFor(string? upstream, IReadOnlyList<string> remotes) =>
        remotes.Where(r => upstream?.StartsWith($"{r}/", StringComparison.Ordinal) == true).MaxBy(r => r.Length) ?? remotes.FirstOrDefault(r => r == "origin") ?? (remotes.Count > 0 ? remotes[0] : null);
}