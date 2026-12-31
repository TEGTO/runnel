namespace Runnel.Git;

// Expected is for a forced push: what the remote is thought to have. It is refused when somebody else has pushed since.
internal sealed record PushRequest(string Remote, string Branch, string RemoteName, bool IsNew = false, string? Expected = null)
{
    public IReadOnlyList<string> Tags { get; init; } = [];
}

// The remote has commits that are not here.
internal sealed class RejectedException(string message) : GitException(message);

// Everything that talks to a remote. None of it touches files or the index, so it may run beside a commit.
// Without a report it is something nobody has asked for: it fails instead of asking for a password, and ends by itself when Runnel is closed.
internal sealed class RemoteClient(GitRunner git, string root, Action<GitProgress>? report, CancellationToken cancel)
{
    private const int MaxOutput = 64 << 20;

    // For Git itself, for SSH and for the credential manager of Git for Windows.
    private static readonly (string, string?)[] Silent = [("GIT_ASKPASS", string.Empty), ("SSH_ASKPASS", string.Empty), ("SSH_ASKPASS_REQUIRE", "never"), ("GCM_INTERACTIVE", "never")];

    // Branches that the remote has no more are forgotten here too.
    public Task FetchAsync(string remote) => RunAsync(["fetch", report == null ? "--quiet" : "--progress", "--prune", "--", remote]);

    public Task PushAsync(PushRequest request)
    {
        var target = $"refs/heads/{request.RemoteName}";
        return RunAsync(
        [
            "push", "--progress",
            .. request.IsNew ? ["--set-upstream"] : Array.Empty<string>(),
            .. request.Expected == null ? Array.Empty<string>() : [$"--force-with-lease={target}:{request.Expected}"],
            "--", request.Remote, $"refs/heads/{request.Branch}:{target}", .. request.Tags.Select(t => $"refs/tags/{t}"),
        ]);
    }

    public Task DeleteAsync(string remote, string name) => RunAsync(["push", "--progress", "--", remote, $":refs/heads/{name}"]);

    public Task DeleteTagAsync(string remote, string name) => RunAsync(["push", "--progress", "--", remote, $":refs/tags/{name}"]);

    // Gives it the new name on the remote as it is there now, without what was not pushed yet. In two steps: the old one goes only when the new one is there.
    public async Task RenameAsync(Branch upstream, string branch, string name)
    {
        await RunAsync(["push", "--progress", "--", upstream.Remote!, $"{upstream.Tip}:refs/heads/{name}"]);
        await DeleteAsync(upstream.Remote!, upstream.RemoteName!);
        await RunAsync(["branch", $"--set-upstream-to={upstream.Remote}/{name}", "--", branch]);
    }

    public Task AddAsync(string remote, string address) => RunAsync(["remote", "add", "--", remote, address]);

    // The number of the newest merge or pull request that is at this commit. GitLab and GitHub have a branch for each of them.
    public async Task<string?> FindRequestAsync(string remote, string commit)
    {
        var output = RepositoryReader.Checked(await git.RunAsync(root, ["ls-remote", "--", remote, "refs/merge-requests/*/head", "refs/pull/*/head"], MaxOutput, cancel, report: report));
        return output.Text.Split('\n').Where(l => l.StartsWith(commit, StringComparison.Ordinal)).Select(l => l.Split('/')[^2]).MaxBy(n => int.TryParse(n, out var number) ? number : 0);
    }

    // The folder may be there, but has to be empty. After a failure or Cancel it is as before.
    public static async Task CloneAsync(GitRunner git, string address, string folder, Action<GitProgress> report, CancellationToken cancel)
    {
        var isNew = !Directory.Exists(folder);
        var parent = Path.GetDirectoryName(folder)!;
        if (!isNew && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            throw new GitException("This folder is not empty. Git can only clone into one that is empty or doesn't exist yet.");
        }

        _ = Directory.CreateDirectory(parent);
        try
        {
            _ = RepositoryReader.Checked(await git.RunAsync(parent, ["clone", "--progress", "--recurse-submodules", "--", address, folder], MaxOutput, cancel, report: report));
        }
        catch (OperationCanceledException)
        {
            // Git was stopped and could not clean up itself.
            Clear(folder, isNew);
            throw;
        }
    }

    private static void Clear(string folder, bool isNew)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        // Git makes its objects read-only, and Windows doesn't delete those.
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            file.Attributes = FileAttributes.Normal;
        }

        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo inner)
            {
                inner.Delete(recursive: true);
            }
            else
            {
                entry.Delete();
            }
        }

        if (isNew)
        {
            Directory.Delete(folder);
        }
    }

    private async Task RunAsync(string[] arguments)
    {
        var output = await git.RunAsync(root, arguments, MaxOutput, cancel, report: report, variables: report == null ? Silent : null);
        if (output.ExitCode != 0 && output.Error.Contains("[rejected]", StringComparison.Ordinal))
        {
            throw new RejectedException(output.Error.Trim());
        }

        _ = RepositoryReader.Checked(output);
    }
}