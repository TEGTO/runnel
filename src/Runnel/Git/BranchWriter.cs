using Runnel.Repositories;
using System.Globalization;

namespace Runnel.Git;

// How a merge, rebase or pull has ended. Stopped: with conflicts, or because Git wants something else done first.
internal enum Outcome
{
    Done,
    UpToDate,
    Stopped,
}

// What a merge or rebase would do. Ahead and Behind are commits of the current branch and of the other one; Conflicts is null when they have no history in common.
internal sealed record Preview(int Ahead, int Behind, int? Conflicts);

// Changes that were taken along to another branch and didn't fit there: the stash that still has them, where they came from, and the new files that are only in the stash.
internal sealed record Carried(string Commit, string From, IReadOnlyList<string> LeftOut);

// Everything that is done with branches. Like RepositoryWriter: only one at a time.
internal sealed class BranchWriter(GitRunner git, string root, Action<GitProgress> report)
{
    private const int MaxOutput = 64 << 20;
    private const string ExistsAlready = " already exists, no checkout";
    private static readonly string[] PullSettings = ["config", "--name-only", "--get-regexp", @"^(pull\.(rebase|ff)|branch\..*\.rebase)$"];

    public HistoryWriter History => new(git, root, this);

    public StashWriter Stashes => new(git, root, this);

    public WorktreeWriter Worktrees => new(this);

    // Starts at the current commit, and takes the changes along.
    public Task CreateHereAsync(string name) => RunAsync(["switch", "--create", name]);

    // Does not switch to it.
    public Task CreateAsync(string name, string from) => RunAsync(["branch", "--no-track", "--", name, from]);

    // One of the remote gets a branch here that follows it.
    public Task SwitchAsync(Branch branch) => RunAsync(SwitchTo(branch));

    // Null when the changes are there. They go by way of a stash only when Git can't take them along itself.
    public async Task<Carried?> SwitchWithChangesAsync(Branch branch, string? current)
    {
        var output = await git.RunAsync(root, SwitchTo(branch), MaxOutput, CancellationToken.None, report: report);
        if (output.ExitCode == 0 || !output.Error.Contains("would be overwritten", StringComparison.Ordinal) || current == null)
        {
            _ = RepositoryWriter.Checked(output);
            return null;
        }

        var commit = await SwitchWithoutChangesAsync(branch, current);
        return commit != null && await RestoreAsync(commit) == Outcome.Stopped ? new Carried(commit, current, LeftOut) : null;
    }

    // Returns the stash that has them now, if there was anything to put into one. They come back when Git can't switch.
    public async Task<string?> SwitchWithoutChangesAsync(Branch branch, string current)
    {
        var commit = await PutAsideAsync(current);
        try
        {
            await SwitchAsync(branch);
        }
        catch (GitException) when (commit != null)
        {
            _ = await RestoreAsync(commit);
            throw;
        }

        return commit;
    }

    // Null when Git found nothing, for example only changes inside of a submodule. The last stash is another one then.
    public async Task<string?> PutAsideAsync(string current)
    {
        var output = await ReadAsync(["stash", "push", "--include-untracked", "--message", Stash.MessageFor(current)]);
        return HadNothingToStash(output) ? null : (await ReadAsync(["rev-parse", "refs/stash"])).Trim();
    }

    public static bool HadNothingToStash(string output) => output.StartsWith("No local changes to save", StringComparison.Ordinal);

    // After something else has worked, so a failure here is not one of that.
    public async Task BringBackAsync(string commit)
    {
        try
        {
            HasKeptChanges |= await RestoreAsync(commit) == Outcome.Stopped;
        }
        catch (GitException)
        {
            HasKeptChanges = true;
        }
    }

    // Brings back what was put aside. With conflicts Git keeps the stash.
    public async Task<Outcome> RestoreAsync(string commit) => await MayStopAsync(["stash", "pop", NameOfStash(commit)]);

    // Changes that Git put aside itself didn't fit afterwards: they are conflicts now, and a copy is still in the stash.
    public bool HasKeptChanges { get; private set; }

    // New files that did not come back from a stash because the branch has files with their names. The stash is kept.
    public IReadOnlyList<string> LeftOut { get; private set; } = [];

    public Task RenameAsync(string name, string newName) => RunAsync(["branch", "--move", "--", name, newName]);

    public Task DeleteAsync(string name) => RunAsync(["branch", "--delete", "--force", "--", name]);

    // With a message it is a tag of its own that says who made it.
    public Task CreateTagAsync(string name, string commit, string message) => RunAsync(message.Length == 0 ? ["tag", "--no-sign", "--", name, commit] : ["tag", "--annotate", "--message", message, "--", name, commit]);

    public Task DeleteTagAsync(string name) => RunAsync(["tag", "--delete", "--", name]);

    public async Task<Outcome> MergeAsync(string branch) => await MayStopAsync(["merge", "--no-edit", "--progress", branch]);

    // Git puts the changes aside by itself, and brings them back when the rebase has ended or was aborted.
    public async Task<Outcome> RebaseAsync(string branch) => await MayStopAsync(["rebase", "--autostash", branch]);

    // After a fetch. Git's own pull, so the settings of the user count; from this repository, so nothing is fetched twice.
    public async Task<Outcome> PullAsync(string branch, string upstream)
    {
        var settings = await git.RunAsync(root, PullSettings, MaxOutput, CancellationToken.None);
        var isSet = settings.Text.Split('\n').Any(s => s.StartsWith("pull.", StringComparison.Ordinal) || s == $"branch.{branch}.rebase");
        return await MayStopAsync(["pull", "--no-edit", isSet ? "--autostash" : "--no-rebase", ".", $"refs/remotes/{upstream}"]);
    }

    // A rebase may stop again at a later commit.
    public async Task<Outcome> ContinueAsync(Operation operation, IReadOnlyDictionary<string, Resolution> resolved)
    {
        foreach (var (path, resolution) in resolved)
        {
            await ResolveAsync(path, resolution);
        }

        if (operation.Kind != OperationKind.Stash)
        {
            // Git doesn't make a commit of nothing by itself, and would stop again.
            var isEmpty = operation.Kind is OperationKind.CherryPick or OperationKind.Revert && (await git.RunAsync(root, ["diff", "--cached", "--quiet"], MaxOutput, CancellationToken.None)).ExitCode == 0;
            return await MayStopAsync([operation.Name, isEmpty ? "--skip" : "--continue"]);
        }

        if (resolved.Count > 0)
        {
            // Changes that were put aside were not staged by anybody.
            await RunAsync(["reset", "-q", "--", "."]);
        }

        return Outcome.Done;
    }

    public async Task DropAsync(string commit) => await RunAsync(["stash", "drop", NameOfStash(commit)]);

    // For a stash, back to where the changes came from.
    public async Task AbortAsync(Operation operation, Carried? carried)
    {
        if (operation.Kind != OperationKind.Stash)
        {
            await RunAsync([operation.Name, "--abort"]);
        }
        else if (carried != null)
        {
            // Before anything is thrown away: the changes must still be there.
            _ = NameOfStash(carried.Commit);
            // Files that were new are not part of the commit the folder goes back to, and would be in the way of their own return.
            var added = await git.RunAsync(root, ["ls-tree", "-r", "-z", "--name-only", $"{carried.Commit}^3"], MaxOutput, CancellationToken.None);
            await RunAsync(["reset", "-q", "--hard"]);
            foreach (var path in added.ExitCode == 0 ? added.Text.Split('\0', StringSplitOptions.RemoveEmptyEntries) : [])
            {
                File.Delete(Path.Combine(root, path));
            }

            await RunAsync(["switch", "--no-guess", carried.From]);
            _ = await RestoreAsync(carried.Commit);
        }
    }

    // How many commits would be found nowhere else once the branch is gone, also not on the remote if that one goes too.
    public async Task<int> CountOnlyInAsync(Branch branch, bool isGoneFromRemote)
    {
        string[] own = branch.IsRemote ? [] : [$"--exclude={branch.Name}"];
        string[] remote = isGoneFromRemote || branch.IsRemote ? [$"--exclude={branch.Upstream ?? branch.Name}"] : [];
        return int.Parse(await ReadAsync(["rev-list", "--count", branch.Tip, "--not", .. own, "--branches", .. remote, "--remotes", "--tags"]), CultureInfo.InvariantCulture);
    }

    public async Task<Preview> PreviewAsync(string branch, bool needsConflicts, CancellationToken cancel)
    {
        var counting = git.RunAsync(root, ["rev-list", "--left-right", "--count", $"HEAD...{branch}"], MaxOutput, cancel);
        var merged = needsConflicts ? await git.RunAsync(root, ["merge-tree", "--write-tree", "--name-only", "--no-messages", "-z", "HEAD", branch], MaxOutput, cancel) : null;
        var counts = RepositoryReader.Checked(await counting).Text.Split('\t');
        // The first entry is the tree with the result.
        int? conflicts = merged?.ExitCode switch
        {
            null or 0 => 0,
            1 => merged.Text.Split('\0', StringSplitOptions.RemoveEmptyEntries).Length - 1,
            _ => null,
        };
        return new Preview(int.Parse(counts[0], CultureInfo.InvariantCulture), int.Parse(counts[1], CultureInfo.InvariantCulture), conflicts);
    }

    // Files of the last commit whose names differ only in case, of which Windows can hold one.
    public async Task<IReadOnlyList<string>> FindTwinsAsync()
    {
        var names = (await ReadAsync(["ls-tree", "-r", "-z", "--name-only", "HEAD"])).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var seen = new HashSet<string>(names.Length, StringComparer.OrdinalIgnoreCase);
        return [.. names.Where(n => !seen.Add(n))];
    }

    private static string[] SwitchTo(Branch branch) => branch.IsRemote ? ["switch", "--progress", "--create", branch.RemoteName!, "--track", branch.Name] : ["switch", "--progress", "--no-guess", branch.Name];

    // Git takes only the number of a stash, which is another one whenever something was added.
    public string NameOfStash(string commit) => RepositoryFiles.GitFolders(root) is var (_, shared) && GitFiles.IndexOfStash(shared, commit) is >= 0 and var index ? $"stash@{{{index}}}" : throw new GitException("The stash with these changes is no longer there.");

    private async Task ResolveAsync(string path, Resolution resolution)
    {
        if (resolution != Resolution.AsItIs)
        {
            // One side may not have the file, and Git then has nothing to put there.
            var side = resolution == Resolution.Ours ? 2 : 3;
            var entries = await ReadAsync(["--literal-pathspecs", "ls-files", "--unmerged", "-z", "--", path]);
            if (!entries.Split('\0').Any(e => e.Contains($" {side}\t", StringComparison.Ordinal)))
            {
                await RunAsync(["--literal-pathspecs", "rm", "-q", "-f", "--", path]);
                return;
            }

            await RunAsync(["--literal-pathspecs", "checkout", resolution == Resolution.Ours ? "--ours" : "--theirs", "--", path]);
        }

        await RunAsync(["--literal-pathspecs", "add", "--all", "--force", "--", path]);
    }

    // Conflicts are an answer and not a failure. Everything else that ends with an error is one.
    public async Task<Outcome> MayStopAsync(string[] arguments)
    {
        var output = await git.RunAsync(root, arguments, MaxOutput, CancellationToken.None, report: report);
        HasKeptChanges |= output.Error.Contains("safe in the stash", StringComparison.Ordinal);
        // Everything else is in the folder then.
        LeftOut = output.Error.Contains("could not restore untracked files", StringComparison.Ordinal)
            ? [.. output.Error.Split('\n').Select(l => l.TrimEnd()).Where(l => l.EndsWith(ExistsAlready, StringComparison.Ordinal)).Select(l => l[..^ExistsAlready.Length])]
            : [];
        if (output.ExitCode != 0 && output.Text.Contains("CONFLICT (", StringComparison.Ordinal))
        {
            return Outcome.Stopped;
        }

        if (LeftOut.Count > 0)
        {
            return Outcome.Done;
        }

        var text = RepositoryWriter.Checked(output).Text;
        return text.Contains("up to date.", StringComparison.Ordinal) ? Outcome.UpToDate : Outcome.Done;
    }

    private async Task<string> ReadAsync(string[] arguments) => RepositoryWriter.Checked(await git.RunAsync(root, arguments, MaxOutput, CancellationToken.None)).Text;

    public async Task RunAsync(string[] arguments) => _ = RepositoryWriter.Checked(await git.RunAsync(root, arguments, MaxOutput, CancellationToken.None, report: report));
}