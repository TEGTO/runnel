using System.Text;

namespace Runnel.Git;

// Everything that is done with stashes, except for bringing them back: that is needed for switching branches too.
internal sealed class StashWriter(GitRunner git, string root, BranchWriter branches)
{
    private const int MaxOutput = 16 << 20;

    // Of all changes when there are no files.
    public async Task CreateAsync(string branch, string? name, IReadOnlyList<ChangedFile>? files)
    {
        // What was staged is of no interest, but a file that is deleted there could not be named below.
        await RunAsync(["reset", "-q"]);
        // Without files Git removes the new ones by a path of its own, which would be taken literally too and match nothing.
        string[] literal = files == null ? [] : ["--literal-pathspecs"];
        string[] some = files == null ? [] : ["--pathspec-from-file=-", "--pathspec-file-nul"];
        var paths = files?.SelectMany<ChangedFile, string>(f => f.OldPath == null ? [f.Path] : [f.OldPath, f.Path]) ?? [];
        var output = await RunAsync([.. literal, "stash", "push", "--include-untracked", "--message", Stash.MessageFor(branch, name), .. some], Encoding.UTF8.GetBytes(string.Concat(paths.Select(p => p + '\0'))));
        if (BranchWriter.HadNothingToStash(output))
        {
            throw new GitException("Git found nothing that it could put aside.");
        }
    }

    // Keeps the stash. The changes are conflicts when they don't fit any more.
    public Task<Outcome> ApplyAsync(string commit) => branches.MayStopAsync(["stash", "apply", branches.NameOfStash(commit)]);

    // Git can't rename one: a copy with another message is stored first, and only then the old one goes.
    // Returns the new commit.
    public async Task<string> RenameAsync(Stash stash, string? name)
    {
        var message = stash.Renamed(name);
        var old = RepositoryWriter.Checked(await git.RunAsync(root, ["cat-file", "commit", stash.Commit], MaxOutput, CancellationToken.None, encoding: Encoding.Latin1)).Text;
        var head = old[..(old.IndexOf("\n\n", StringComparison.Ordinal) + 2)];
        var commit = (await RunAsync(["hash-object", "-t", "commit", "-w", "--stdin"], [.. Encoding.Latin1.GetBytes(head), .. Encoding.UTF8.GetBytes(message + '\n')])).Trim();
        if (commit == stash.Commit)
        {
            return commit;
        }

        // The list shows when the changes were put aside, not when they were renamed.
        await RunAsync(["stash", "store", "--message", message, commit], variables: [("GIT_COMMITTER_DATE", $"{stash.At.ToUnixTimeSeconds()} +0000")]);
        await branches.DropAsync(stash.Commit);
        return commit;
    }

    private async Task<string> RunAsync(string[] arguments, byte[]? input = null, (string, string?)[]? variables = null) =>
        RepositoryWriter.Checked(await git.RunAsync(root, arguments, MaxOutput, CancellationToken.None, input, variables: variables)).Text;
}