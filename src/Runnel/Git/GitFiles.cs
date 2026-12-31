using System.Globalization;
using System.Text;

namespace Runnel.Git;

// What Git notes in files of its own. "Own" is the folder of the worktree, "shared" the one of the repository; they are the same without worktrees.
internal static class GitFiles
{
    // Enough for several hundred entries.
    private const int MaxLogBytes = 128 * 1024;
    private const int ShortHash = 7;
    private static readonly string[] RebaseFolders = ["rebase-merge", "rebase-apply"];

    // Git empties the file before it fetches, so it stays empty when that fails.
    public static DateTimeOffset? FetchedAt(string own) => new FileInfo(Path.Combine(own, "FETCH_HEAD")) is { Exists: true, Length: > 0 } file ? file.LastWriteTime : null;

    // The last one first.
    public static IEnumerable<string> RecentBranches(string own)
    {
        const string Moved = "\tcheckout: moving from ";
        return Lines(Path.Combine(own, "logs", "HEAD"))
            .Select(l => l.IndexOf(Moved, StringComparison.Ordinal) is >= 0 and var start ? l[(start + Moved.Length)..].Split(" to ") : [])
            .SelectMany(names => names.Reverse()).Distinct(StringComparer.Ordinal);
    }

    // Without asking Git, for the list of repositories.
    public static bool IsDefault(string shared, string branch) =>
        Text(Path.Combine(shared, "refs", "remotes", "origin", "HEAD")) is { } head ? head == $"ref: refs/remotes/origin/{branch}" : branch is "main" or "master";

    // The newest one first. "<before> <commit> <name> <<address>> <time> <zone> TAB <message>"
    public static IReadOnlyList<Stash> Stashes(string shared) =>
        [.. (from line in Lines(Path.Combine(shared, "logs", "refs", "stash"))
             let tab = line.IndexOf('\t')
             where tab > 0
             let parts = line[..tab].Split(' ')
             where parts.Length > 3
             let at = DateTimeOffset.FromUnixTimeSeconds(long.TryParse(parts[^2], CultureInfo.InvariantCulture, out var time) ? time : 0)
             select Stash.Parse(parts[1], line[(tab + 1)..], at)).OrderByDescending(s => s.At)];

    // The commit of the one that was added last.
    public static string? LastStash(string shared) => Lines(Path.Combine(shared, "logs", "refs", "stash")).FirstOrDefault()?.Split(' ')[1];

    // Of all stashes.
    public static int IndexOfStash(string shared, string commit) => Lines(Path.Combine(shared, "logs", "refs", "stash")).ToList().FindIndex(l => l.Split(' ') is [_, var hash, ..] && hash == commit);

    public static Operation? ReadOperation(string own, string? current, BranchList branches)
    {
        // First, because picking the single commits of a rebase leaves the marks of a cherry-pick too.
        foreach (var folder in RebaseFolders.Select(f => Path.Combine(own, f)))
        {
            if (Text(Path.Combine(folder, "head-name")) is { } name)
            {
                var onto = Text(Path.Combine(folder, "onto")) ?? string.Empty;
                var target = branches.Local.Concat(branches.OfRemote).FirstOrDefault(b => b.Tip == onto)?.Name;
                return new Operation(OperationKind.Rebase, target ?? Short(onto), name.StartsWith("refs/heads/", StringComparison.Ordinal) ? name["refs/heads/".Length..] : "your commits");
            }
        }

        if (Text(Path.Combine(own, "CHERRY_PICK_HEAD")) is { } picked)
        {
            return new Operation(OperationKind.CherryPick, current, Short(picked));
        }

        if (Text(Path.Combine(own, "REVERT_HEAD")) is { } reverted)
        {
            return new Operation(OperationKind.Revert, current, $"the commit before {Short(reverted)}");
        }

        return Text(Path.Combine(own, "MERGE_HEAD")) is { } merged ? new Operation(OperationKind.Merge, current, NameIn(Text(Path.Combine(own, "MERGE_MSG"))) ?? Short(merged)) : null;
    }

    // "Merge branch 'name' into other"
    private static string? NameIn(string? message) => message?.Split('\n')[0].Split('\'') is [_, var name, ..] ? name : null;

    private static string Short(string hash) => hash[..Math.Min(ShortHash, hash.Length)];

    private static string? Text(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // From the end. The first one may be cut in half when the file is long.
    private static IEnumerable<string> Lines(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            _ = stream.Seek(-Math.Min(stream.Length, MaxLogBytes), SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Reverse();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}