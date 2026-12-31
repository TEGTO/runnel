namespace Runnel.Git;

// Settings of Git. Without a repository those of the user, which count for all of them.
internal static class GitConfig
{
    private const int MaxOutput = 64 * 1024;
    // There was nothing to take away.
    private const int NotSet = 5;

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // Empty when it is not set there.
    public static async Task<string> ReadAsync(GitRunner git, string? root, string name) => (await RunAsync(git, root, "--get", name)).Text.Trim();

    public static async Task WriteAsync(GitRunner git, string? root, string name, string value) => _ = RepositoryReader.Checked(await RunAsync(git, root, name, value));

    public static async Task RemoveAsync(GitRunner git, string root, string name)
    {
        var output = await RunAsync(git, root, "--unset-all", name);
        _ = output.ExitCode == NotSet ? output : RepositoryReader.Checked(output);
    }

    private static Task<GitOutput> RunAsync(GitRunner git, string? root, params string[] what) =>
        git.RunAsync(root ?? Home, ["config", root == null ? "--global" : "--local", .. what], MaxOutput, CancellationToken.None);
}