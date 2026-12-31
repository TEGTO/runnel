namespace Runnel.Git;

internal sealed class WorktreeWriter(BranchWriter branches)
{
    // For a branch that is there already, or for a new one that starts at the current commit.
    public Task AddAsync(string path, string name, Branch? existing) => branches.RunAsync(existing switch
    {
        null => ["worktree", "add", "--no-track", "-b", name, "--", path],
        { IsRemote: true } => ["worktree", "add", "--track", "-b", existing.RemoteName!, "--", path, existing.Name],
        _ => ["worktree", "add", "--", path, existing.Name],
    });

    // Git refuses when there are changes in it, unless it is forced. Also for one whose folder is gone.
    public Task RemoveAsync(string path, bool isForced) => branches.RunAsync(["worktree", "remove", .. isForced ? ["--force"] : Array.Empty<string>(), "--", path]);
}