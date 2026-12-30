namespace Runnel.Repositories;

// What can be read from a repository's files without starting Git.
internal static class RepositoryFiles
{
    private const int MaxDepth = 5;

    // The folder that has the repository in it, for a folder anywhere inside. Null outside of any, and for a bare one, which has no files to show.
    public static string? FindRoot(string folder)
    {
        // For one that is gone, the search would end at a repository around it.
        if (!Path.Exists(folder) || IsBare(folder))
        {
            return null;
        }

        for (var current = new DirectoryInfo(folder); current != null; current = current.Parent)
        {
            if (IsRoot(current.FullName))
            {
                return Path.TrimEndingDirectorySeparator(current.FullName);
            }
        }

        return null;
    }

    // A file in worktrees and submodules.
    public static bool IsRoot(string folder) => Path.Exists(Path.Combine(folder, ".git"));

    public static bool IsBare(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) != ".git" && File.Exists(Path.Combine(folder, "HEAD"))
        && Directory.Exists(Path.Combine(folder, "objects")) && Directory.Exists(Path.Combine(folder, "refs"));

    // Does not look inside of repositories.
    public static IEnumerable<string> FindAll(string folder, CancellationToken cancel) => FindAll(new DirectoryInfo(folder), MaxDepth, cancel);

    // The address of "origin", or of the only remote there is.
    public static RemoteAddress? ReadRemote(string root)
    {
        var remotes = ReadRemotes(root);
        var address = remotes.GetValueOrDefault("origin") ?? (remotes.Count == 1 ? remotes.Values.Single() : null);
        return address == null ? null : RemoteAddress.Parse(address);
    }

    // Their addresses by name, in the order of the file.
    public static Dictionary<string, string> ReadRemotes(string root)
    {
        try
        {
            return GitFolders(root) is var (_, shared) ? RemotesIn(File.ReadLines(Path.Combine(shared, "config"))) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // Where Git keeps what belongs to this folder alone, and what all worktrees share. The same without worktrees.
    public static (string Own, string Shared)? GitFolders(string root)
    {
        var git = Path.Combine(root, ".git");
        if (Directory.Exists(git))
        {
            return (git, git);
        }

        // "gitdir: <folder>", which for a worktree has a file that leads to the folder all worktrees share.
        const string Prefix = "gitdir: ";
        var link = File.Exists(git) ? File.ReadAllText(git).Trim() : string.Empty;
        if (!link.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var own = Path.GetFullPath(Path.Combine(root, link[Prefix.Length..]));
        var shared = Path.Combine(own, "commondir");
        return (own, File.Exists(shared) ? Path.GetFullPath(Path.Combine(own, File.ReadAllText(shared).Trim())) : own);
    }

    private static IEnumerable<string> FindAll(DirectoryInfo folder, int depth, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (IsRoot(folder.FullName))
        {
            return [folder.FullName];
        }

        // Links could lead in circles.
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden };
        return depth == 0 ? [] : folder.EnumerateDirectories("*", options).Where(f => f.Name != "node_modules").SelectMany(f => FindAll(f, depth - 1, cancel));
    }

    private static Dictionary<string, string> RemotesIn(IEnumerable<string> config)
    {
        var addresses = new Dictionary<string, string>(StringComparer.Ordinal);
        string? remote = null;
        foreach (var line in config.Select(l => l.Trim()))
        {
            if (line.StartsWith('['))
            {
                remote = line.StartsWith("[remote \"", StringComparison.Ordinal) && line.EndsWith("\"]", StringComparison.Ordinal) ? line[9..^2] : null;
            }
            else if (remote != null && line.Split('=', 2, StringSplitOptions.TrimEntries) is ["url", var url])
            {
                _ = addresses.TryAdd(remote, url);
            }
        }

        return addresses;
    }
}