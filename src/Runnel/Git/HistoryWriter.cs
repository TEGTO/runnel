using Runnel.Repositories;
using System.Text;

namespace Runnel.Git;

// Something that moved a branch, with all that is needed to take it back. Before and After are where it pointed; After is null while it has stopped with conflicts.
internal sealed record Rewrite(string? Branch, string Before, string? After = null, Outcome Outcome = Outcome.Done)
{
    // Only the branch was moved, and the files in the folder stayed as they were.
    public bool KeepsFiles { get; init; }

    // The branch that was checked out before.
    public string? From { get; init; }

    // Branch was created for it.
    public bool IsNew { get; init; }

    // The changes that were in the way.
    public string? Stash { get; init; }
}

// Everything that rewrites the history or copies commits. Whatever fails leaves the repository as it was.
internal sealed class HistoryWriter(GitRunner git, string root, BranchWriter branches)
{
    private const int MaxOutput = 64 << 20;
    private const string HeadsPrefix = "refs/heads/";

    private static readonly string[] Marks = ["MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "rebase-merge", "rebase-apply", "sequencer"];

    // Commits the oldest first. The target is checked out afterwards. StartOf is where a new one starts.
    public async Task<Rewrite> CherryPickAsync(IReadOnlyList<string> commits, Branch target, string current, string? startOf, bool stashes)
    {
        CheckIdle();
        var start = new Rewrite(target.IsRemote ? target.RemoteName : target.Name, string.Empty) { From = current, IsNew = startOf != null, Stash = stashes ? await branches.PutAsideAsync(current) : null };
        if (startOf != null)
        {
            await OrGoBackAsync(start with { From = null, IsNew = false }, () => branches.CreateAsync(target.Name, startOf));
        }

        await OrGoBackAsync(start, () => branches.SwitchAsync(target));
        // "-m 1" is for merges, and Git ignores it for the others. One whose changes are there already becomes an empty commit instead of an error.
        return await RunAsync(start with { Before = await ReadHeadAsync() }, "cherry-pick", ["--keep-redundant-commits", "-m", "1", .. commits]);
    }

    // Commits the newest first.
    public async Task<Rewrite> RevertAsync(IReadOnlyList<string> commits, string? current, bool stashes)
    {
        CheckIdle();
        var start = new Rewrite(current, await ReadHeadAsync()) { Stash = stashes && current != null ? await branches.PutAsideAsync(current) : null };
        return await RunAsync(start, "revert", ["--no-edit", "-m", "1", .. commits]);
    }

    // The commits after it go; their changes stay in the folder.
    public async Task<Rewrite> ResetAsync(string commit, string? current)
    {
        CheckIdle();
        var before = await ReadHeadAsync();
        await branches.RunAsync(["reset", "-q", "--mixed", commit]);
        return new Rewrite(current, before, await ReadHeadAsync()) { KeepsFiles = true };
    }

    // The commits after it go together with their changes. Changes that are not committed stay, or Git refuses.
    public async Task<Rewrite> ResetFilesAsync(string commit, string? current)
    {
        CheckIdle();
        var before = await ReadHeadAsync();
        await branches.RunAsync(["reset", "-q", "--keep", commit]);
        return new Rewrite(current, before, await ReadHeadAsync());
    }

    // The plan was made for the commits as the user has seen them.
    public async Task<Rewrite> ReplayAsync(RebasePlan plan, string? message, string? current, bool stashes)
    {
        CheckIdle();
        if (plan.IsEmpty)
        {
            var head = await ReadHeadAsync();
            return new Rewrite(current, head, head, Outcome.UpToDate);
        }

        var lines = (await ReadAsync(["rev-list", "--parents", $"--max-count={plan.Rows.Count}", "HEAD"])).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ')).ToList();
        if (!lines.Select(l => l[0]).SequenceEqual(plan.Rows) || lines.Exists(l => l.Length > 2))
        {
            throw new GitException("The branch has changed meanwhile. Nothing was done.");
        }

        var start = new Rewrite(current, plan.Rows[0]);
        var text = message == null ? null : await StoreAsync(message);
        var todo = await StoreAsync(plan.Write(text));
        var from = plan.Base ?? lines[^1].ElementAtOrDefault(1) ?? "--root";
        // Git gives its editor a file with what it would do. Here the "editor" writes the plan over it.
        string[] settings = ["-c", $"sequence.editor=git cat-file blob {todo} >", "-c", "rebase.missingCommitsCheck=ignore"];
        return await RunAsync(start, "rebase", ["--interactive", stashes ? "--autostash" : "--no-autostash", "--empty=keep", "--no-autosquash", "--no-update-refs", from], settings);
    }

    // After its conflicts were resolved.
    public async Task<Rewrite> FinishAsync(Rewrite rewrite)
    {
        rewrite = rewrite with { After = await ReadHeadAsync(), Outcome = Outcome.Done };
        if (rewrite is not { From: null, Stash: { } stash })
        {
            return rewrite;
        }

        // Those of another branch stay in the stash until somebody goes back there.
        await branches.BringBackAsync(stash);
        return rewrite with { Stash = null };
    }

    // Only while nothing else has moved the branch.
    public async Task UndoAsync(Rewrite rewrite)
    {
        CheckIdle();
        var head = await git.RunAsync(root, ["symbolic-ref", "-q", "HEAD"], MaxOutput, CancellationToken.None);
        var branch = head.ExitCode == 0 ? head.Text.Trim()[HeadsPrefix.Length..] : null;
        if (await ReadHeadAsync() != rewrite.After || branch != rewrite.Branch)
        {
            throw new GitException("Something else has changed the branch since then, so this can't be undone any more.");
        }

        if (rewrite.KeepsFiles)
        {
            await branches.RunAsync(["update-ref", "-m", "undo", "HEAD", rewrite.Before, rewrite.After!]);
            await branches.RunAsync(["reset", "-q"]);
        }
        else
        {
            await branches.RunAsync(["reset", "-q", "--keep", rewrite.Before]);
        }

        await GoBackAsync(rewrite);
    }

    // Unless it was another one, begun in a terminal: then nothing is known about where to go.
    public async Task AbortedAsync(Rewrite rewrite)
    {
        if (await ReadHeadAsync() == rewrite.Before)
        {
            await GoBackAsync(rewrite);
        }
    }

    // To where it was started, after it was aborted or undone.
    public async Task GoBackAsync(Rewrite rewrite)
    {
        if (rewrite.From is { } from)
        {
            await branches.RunAsync(["switch", "--no-guess", from]);
            // Commits may have been made on it since, or the branch it began at was moved.
            if (rewrite.IsNew && await branches.CountOnlyInAsync(new Branch(rewrite.Branch!, $"refs/heads/{rewrite.Branch}", default), isGoneFromRemote: false) == 0)
            {
                await branches.DeleteAsync(rewrite.Branch!);
            }
        }

        if (rewrite.Stash is { } stash)
        {
            await branches.BringBackAsync(stash);
        }
    }

    private async Task<Rewrite> RunAsync(Rewrite start, string name, string[] arguments, string[]? settings = null)
    {
        var outcome = Outcome.Done;
        await OrGoBackAsync(start, async () =>
        {
            try
            {
                outcome = await branches.MayStopAsync([.. settings ?? [], name, .. arguments]);
            }
            catch (GitException)
            {
                // It may have stopped halfway without conflicts. If it hasn't even begun, there is nothing to abort, and Git says so.
                _ = await git.RunAsync(root, [name, "--abort"], MaxOutput, CancellationToken.None);
                throw;
            }
        });
        return outcome == Outcome.Stopped ? start with { Outcome = outcome } : await FinishAsync(start);
    }

    private async Task OrGoBackAsync(Rewrite start, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (GitException)
        {
            await GoBackAsync(start);
            throw;
        }
    }

    // Aborting after a failure must never hit something that a terminal has begun.
    private void CheckIdle()
    {
        if (RepositoryFiles.GitFolders(root) is var (own, _) && Marks.Any(m => Path.Exists(Path.Combine(own, m))))
        {
            throw new GitException("Another operation is not finished in this repository. Finish or abort it first.");
        }
    }

    private async Task<string> StoreAsync(string text) => RepositoryWriter.Checked(await git.RunAsync(root, ["hash-object", "-w", "--stdin"], MaxOutput, CancellationToken.None, Encoding.UTF8.GetBytes(text))).Text.Trim();

    private async Task<string> ReadHeadAsync() => (await ReadAsync(["rev-parse", "HEAD"])).Trim();

    private async Task<string> ReadAsync(string[] arguments) => RepositoryWriter.Checked(await git.RunAsync(root, arguments, MaxOutput, CancellationToken.None)).Text;
}