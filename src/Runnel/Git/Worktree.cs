using Runnel.Repositories;

namespace Runnel.Git;

// One folder of a repository. Branch is null while a commit is checked out there, which is Head then. The main one is the folder that has the repository in it.
internal sealed record Worktree(string Path, string? Branch, string? Head, bool IsMain = false, bool IsMissing = false)
{
    public string Name => System.IO.Path.GetFileName(Path);

    public bool IsAt(string? path) => string.Equals(Path, path, StringComparison.OrdinalIgnoreCase);

    // From Git's files, the main one first. Shared is the folder that all of them have in common.
    public static IReadOnlyList<Worktree> ReadAll(string shared)
    {
        try
        {
            var linked = new DirectoryInfo(System.IO.Path.Combine(shared, "worktrees"));
            var main = System.IO.Path.GetFileName(shared) == ".git" ? System.IO.Path.GetDirectoryName(shared) : null;
            return
            [
                .. main == null ? [] : new[] { Read(main, shared, isMain: true) },
                .. (linked.Exists ? linked.EnumerateDirectories() : []).Where(f => File.Exists(System.IO.Path.Combine(f.FullName, "gitdir")))
                    .Select(f => Read(FolderOf(f.FullName), f.FullName, isMain: false)).OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase),
            ];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // One is being added or removed right now.
            return [];
        }
    }

    // The path of its ".git" file, which Git may note relative to its own folder.
    private static string FolderOf(string own) => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(System.IO.Path.Combine(own, File.ReadAllText(System.IO.Path.Combine(own, "gitdir")).Trim())))!;

    private static Worktree Read(string path, string own, bool isMain)
    {
        const string OnBranch = "ref: refs/heads/";
        var head = File.ReadAllText(System.IO.Path.Combine(own, "HEAD")).Trim();
        var branch = head.StartsWith(OnBranch, StringComparison.Ordinal) ? head[OnBranch.Length..] : BranchBeingRebased(own);
        return new Worktree(path, branch, head, isMain, !RepositoryFiles.IsRoot(path));
    }

    // Git doesn't let another worktree have it in the meantime.
    private static string? BranchBeingRebased(string own)
    {
        const string Prefix = "refs/heads/";
        var file = System.IO.Path.Combine(own, "rebase-merge", "head-name");
        return File.Exists(file) && File.ReadAllText(file).Trim() is { } name && name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : null;
    }
}