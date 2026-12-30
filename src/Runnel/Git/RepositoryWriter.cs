using Runnel.Diff;
using System.Text;

namespace Runnel.Git;

// Without Lines all of the file is meant.
internal sealed record ChosenFile(ChangedFile File, LineChoice? Lines = null);

// Head is the commit the files were compared with.
internal sealed record CommitRequest(IReadOnlyList<ChosenFile> Files, string Message, string? Head, bool IsAmend = false, bool SkipsHooks = false, bool TakesConflicts = false);

// Another Git is changing the repository, or one has crashed while it did.
internal sealed class LockedException(string message) : GitException(message);

// Git doesn't know who commits.
internal sealed class NoIdentityException(string message) : GitException(message);

internal sealed class HookException(string message) : GitException(message);

// The file is no longer what it was when lines in it were chosen.
internal sealed class ChangedMeanwhileException(ChangedFile file) : GitException($"{file.Path} has changed since you chose lines in it.")
{
    public ChangedFile File => file;
}

// Git would commit its marks between the two sides as if they were text of the file.
internal sealed class ConflictException(IReadOnlyList<ChangedFile> files) : GitException("Some files still have conflicts.")
{
    public IReadOnlyList<ChangedFile> Files => files;
}

// Everything that changes a repository. Only one of these may run at a time.
internal sealed class RepositoryWriter(GitRunner git, string root)
{
    private const int MaxOutput = 16 << 20;
    private const string FileMode = "100644";

    private static readonly string[] Hooks = ["pre-commit", "prepare-commit-msg", "commit-msg", "pre-merge-commit"];

    public async Task CommitAsync(CommitRequest request)
    {
        var conflicts = request.TakesConflicts ? [] : request.Files.Select(f => f.File).Where(HasConflictMarks).ToList();
        if (conflicts.Count > 0)
        {
            throw new ConflictException(conflicts);
        }

        await StageAsync(request.Files, request.Head);
        // Otherwise Git makes up an address from the names of the user and the computer.
        string[] arguments = ["-c", "user.useConfigOnly=true", "commit", "--file=-", "--cleanup=whitespace", .. Options(request)];
        var output = await git.RunAsync(root, arguments, MaxOutput, CancellationToken.None, Encoding.UTF8.GetBytes(request.Message));
        if (output.ExitCode == 0)
        {
            return;
        }

        if (output.Error.Contains("empty ident name", StringComparison.Ordinal) || output.Error.Contains("Please tell me who you are", StringComparison.Ordinal))
        {
            throw new NoIdentityException(output.Error.Trim());
        }

        // Git ends with 1 for both, and says the second one where it usually lists the files.
        if (output.ExitCode == 1 && output.Text.Contains("to commit", StringComparison.Ordinal))
        {
            throw new GitException("The chosen files are the same as in the last commit.");
        }

        if (output.ExitCode == 1 && !request.SkipsHooks && await HasHooksAsync())
        {
            throw new HookException(output.Error.Trim());
        }

        _ = Checked(output);
    }

    // The branch goes back by one commit, but only if it is still at this one. Files and index stay, so its changes are there again.
    public Task UndoAsync(LastCommit commit) => RunAsync(commit.Parent == null
        ? ["update-ref", "-d", "HEAD", commit.Hash]
        : ["update-ref", "-m", "undo the last commit", "HEAD", commit.Parent, commit.Hash]);

    // Back to the last commit. What was in the folder has to be saved before.
    public async Task RestoreAsync(IReadOnlyList<ChangedFile> files)
    {
        await RunAsync(["--literal-pathspecs", "reset", "-q", "--pathspec-from-file=-", "--pathspec-file-nul"], Joined(files.SelectMany<ChangedFile, string>(f => f.OldPath == null ? [f.Path] : [f.OldPath, f.Path])));
        var known = files.Where(f => f.Kind != ChangeKind.New).Select(f => f.OldPath ?? f.Path).ToList();
        if (known.Count > 0)
        {
            await RunAsync(["checkout-index", "--force", "--index", "-z", "--stdin"], Joined(known));
        }
    }

    // Takes the chosen lines out of the file in the folder.
    public async Task DiscardLinesAsync(ChangedFile file, LineChoice lines, string? head) =>
        await ApplyAsync(Patch.Build(await ReadAgainAsync(file, lines, head), file.Path, isForFolder: true), "--reverse");

    public async Task SetIdentityAsync(string name, string address, bool isForAll)
    {
        var place = isForAll ? "--global" : "--local";
        await RunAsync(["config", place, "user.name", name]);
        await RunAsync(["config", place, "user.email", address]);
    }

    private static IEnumerable<string> Options(CommitRequest request)
    {
        if (request.IsAmend)
        {
            yield return "--amend";
            // An empty commit may get another message too.
            yield return "--allow-empty";
        }

        if (request.SkipsHooks)
        {
            yield return "--no-verify";
        }
    }

    private async Task StageAsync(IReadOnlyList<ChosenFile> files, string? head)
    {
        // First, because the comparison finds files Git doesn't have in its index only while they are still there.
        var partly = new List<(ChangedFile File, LineChoice Lines)>();
        foreach (var (file, lines) in files)
        {
            if (lines != null)
            {
                partly.Add((file, await ReadAgainAsync(file, lines, head)));
            }
        }

        await RunAsync(["reset", "-q", "--", "."]);
        var whole = files.Where(f => f.Lines == null).Select(f => f.File).ToList();
        var renamed = whole.Select(f => f.OldPath).OfType<string>().ToList();
        if (renamed.Count > 0)
        {
            await RunAsync(["update-index", "--force-remove", "-z", "--stdin"], Joined(renamed));
        }

        if (whole.Count > 0)
        {
            // Git writes a slash behind the folder of another repository, but doesn't take one.
            await RunAsync(["update-index", "--add", "--remove", "--replace", "-z", "--stdin"], Joined(whole.Select(f => f.Path.TrimEnd('/'))));
        }

        foreach (var (file, lines) in partly)
        {
            await StageLinesAsync(file, lines);
        }
    }

    private async Task StageLinesAsync(ChangedFile file, LineChoice lines)
    {
        if (file.Kind == ChangeKind.New)
        {
            var added = await git.RunAsync(root, ["hash-object", "-w", "--stdin", $"--path={file.Path}"], MaxOutput, CancellationToken.None, Encoding.Latin1.GetBytes(Patch.Content(lines)));
            await RunAsync(["update-index", "--add", "--cacheinfo", $"{FileMode},{Checked(added).Text.Trim()},{file.Path}"]);
            return;
        }

        if (file.OldPath != null)
        {
            var entry = Checked(await git.RunAsync(root, ["--literal-pathspecs", "ls-files", "--format=%(objectmode),%(objectname)", "--", file.OldPath], MaxOutput, CancellationToken.None)).Text.Trim();
            await RunAsync(["update-index", "--force-remove", "--", file.OldPath]);
            await RunAsync(["update-index", "--add", "--cacheinfo", $"{entry},{file.Path}"]);
        }

        await ApplyAsync(Patch.Build(lines, file.Path, isForFolder: false), "--cached");
    }

    // The same lines in the exact bytes of the file.
    private async Task<LineChoice> ReadAgainAsync(ChangedFile file, LineChoice lines, string? head)
    {
        var text = file.IsTracked
            ? Checked(await git.RunAsync(root, RepositoryReader.DiffArguments(file, head), RepositoryReader.MaxDiffBytes, CancellationToken.None, encoding: Encoding.Latin1)).Text
            : DiffParser.ForNewFile(await File.ReadAllTextAsync(Path.Combine(root, file.Path), Encoding.Latin1)).Text;
        return Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(text)) == lines.Diff.Text
            ? new LineChoice(DiffParser.Parse(text), Enumerable.Range(0, lines.Diff.Lines.Count).Where(i => lines.Diff.Lines[i].IsChange && !lines.Has(i)).ToHashSet())
            : throw new ChangedMeanwhileException(file);
    }

    private Task ApplyAsync(string patch, string how) => RunAsync(["apply", how, "--unidiff-zero", "--whitespace=nowarn", "-"], Encoding.Latin1.GetBytes(patch));

    private async Task<bool> HasHooksAsync()
    {
        var folder = Checked(await git.RunAsync(root, ["rev-parse", "--git-path", "hooks"], MaxOutput, CancellationToken.None)).Text.Trim();
        return Hooks.Any(h => File.Exists(Path.Combine(root, folder, h)));
    }

    private async Task RunAsync(string[] arguments, byte[]? input = null) =>
        _ = Checked(await git.RunAsync(root, arguments, MaxOutput, CancellationToken.None, input));

    // One that was edited until they are gone is a conflict for Git until it is staged.
    private bool HasConflictMarks(ChangedFile file)
    {
        var path = Path.Combine(root, file.Path);
        return file.Kind == ChangeKind.Conflicted && File.Exists(path) && File.ReadLines(path).Any(l => l.StartsWith("<<<<<<< ", StringComparison.Ordinal));
    }

    private static byte[] Joined(IEnumerable<string> paths) => Encoding.UTF8.GetBytes(string.Concat(paths.Select(p => p + '\0')));

    private static GitOutput Checked(GitOutput output) => output.ExitCode != 0 && output.Error.Contains(".lock': File exists", StringComparison.Ordinal)
        ? throw new LockedException(output.Error.Trim())
        : RepositoryReader.Checked(output);
}