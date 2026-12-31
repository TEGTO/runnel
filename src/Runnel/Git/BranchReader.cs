using Runnel.Repositories;
using System.Globalization;

namespace Runnel.Git;

// All branches with one process; the rest is read from the files of the repository.
internal sealed class BranchReader(GitRunner git, string root)
{
    private const int MaxOutput = 64 << 20;
    private const int MaxRecent = 5;
    private const string LocalPrefix = "refs/heads/";
    private const string RemotePrefix = "refs/remotes/";
    private const string TagPrefix = "refs/tags/";
    private const string HeadOfRemote = "HEAD";

    private static readonly string[] UsualDefaults = ["main", "master"];

    public async Task<BranchList> ReadAsync(string? current, CancellationToken cancel)
    {
        // A line feed can't be part of a name.
        var output = await git.RunAsync(root, ["for-each-ref", "--format=%(refname)%00%(objectname)%00%(committerdate:unix)%00%(upstream)%00%(upstream:remotename)%00%(upstream:remoteref)%00%(symref)%00%(*objectname)", "refs/heads", "refs/remotes", "refs/tags"], MaxOutput, cancel);
        var list = Parse(RepositoryReader.Checked(output).Text, RepositoryFiles.ReadRemotes(root), current);
        return RepositoryFiles.GitFolders(root) is not var (own, shared) ? list : list with
        {
            Recent = [.. GitFiles.RecentBranches(own).Where(n => list.Find(n) != null && n != list.Default?.Name).Take(MaxRecent)],
            FetchedAt = GitFiles.FetchedAt(own),
            Operation = GitFiles.ReadOperation(own, current, list),
            Stashes = GitFiles.Stashes(shared),
            Root = root,
            Worktrees = Worktree.ReadAll(shared),
        };
    }

    public static BranchList Parse(string output, IReadOnlyDictionary<string, string> remotes, string? current)
    {
        var entries = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\0')).ToList();
        var local = entries.Where(e => e[0].StartsWith(LocalPrefix, StringComparison.Ordinal)).Select(LocalBranch).ToList();
        var remote = local.Find(b => b.Name == current)?.Remote is { } own && remotes.ContainsKey(own) ? own : remotes.Keys.FirstOrDefault(r => r == "origin") ?? remotes.Keys.FirstOrDefault();
        var prefix = $"{RemotePrefix}{remote}/";
        var ofRemote = remote == null ? [] : entries.Where(e => e[0].StartsWith(prefix, StringComparison.Ordinal) && e[6].Length == 0)
            .Select(e => new Branch(e[0][RemotePrefix.Length..], e[1], Time(e[2]), IsRemote: true, Remote: remote, RemoteName: e[0][prefix.Length..])).ToList();
        var named = entries.Find(e => e[0] == prefix + HeadOfRemote)?[6];
        string?[] candidates = [named?.StartsWith(prefix, StringComparison.Ordinal) == true ? named[prefix.Length..] : null, .. UsualDefaults];
        var fallback = candidates.OfType<string>().Select(n => local.Find(b => b.Name == n) ?? ofRemote.Find(b => b.RemoteName == n)).FirstOrDefault(b => b != null);
        return new BranchList(local, ofRemote, remote, fallback, []) 
        {
            RemoteUrl = remote == null ? null : remotes[remote],
            Tags = entries.Where(e => e[0].StartsWith(TagPrefix, StringComparison.Ordinal)).Select(e => e[0][TagPrefix.Length..]).ToHashSet(StringComparer.Ordinal),
            // The second one is of a tag with a message.
            Tagged = entries.Where(e => e[0].StartsWith(TagPrefix, StringComparison.Ordinal)).Select(e => e[7].Length > 0 ? e[7] : e[1]).ToHashSet(StringComparer.Ordinal),
            Fingerprint = entries.Aggregate(0, (hash, e) => HashCode.Combine(hash, e[0], e[1])),
        };
    }

    private static Branch LocalBranch(string[] entry)
    {
        // "." is this repository: a branch that follows another one here is not on any remote.
        var isPublished = entry[3].StartsWith(RemotePrefix, StringComparison.Ordinal) && entry[4] != ".";
        return new Branch(entry[0][LocalPrefix.Length..], entry[1], Time(entry[2]), Upstream: isPublished ? entry[3][RemotePrefix.Length..] : null,
            Remote: isPublished ? entry[4] : null, RemoteName: isPublished ? entry[5][LocalPrefix.Length..] : null);
    }

    private static DateTimeOffset Time(string seconds) => DateTimeOffset.FromUnixTimeSeconds(long.TryParse(seconds, CultureInfo.InvariantCulture, out var time) ? time : 0);
}