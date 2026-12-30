using Runnel.Git;

namespace Runnel.Repositories;

// Git reads no repository that belongs to another user, until its folder is on a list in the user's own configuration.
internal static class TrustedFolders
{
    private const int MaxOutput = 64 * 1024;

    public static async Task AddAsync(GitRunner git, string root)
    {
        var path = root.Replace('\\', '/');
        // How Git wants folders of other computers.
        path = path.StartsWith("//", StringComparison.Ordinal) ? $"%(prefix)/{path}" : path;
        var output = await git.RunAsync(root, ["config", "--global", "--add", "safe.directory", path], MaxOutput, CancellationToken.None);
        if (output.ExitCode != 0)
        {
            throw new GitException(output.Error.Trim());
        }
    }
}