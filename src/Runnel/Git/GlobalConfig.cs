namespace Runnel.Git;

// The user's own settings of Git, which count for all repositories.
internal static class GlobalConfig
{
    private const int MaxOutput = 64 * 1024;

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // Empty when it is not set.
    public static async Task<string> ReadAsync(GitRunner git, string name) =>
        (await git.RunAsync(Home, ["config", "--global", "--get", name], MaxOutput, CancellationToken.None)).Text.Trim();

    public static async Task WriteAsync(GitRunner git, string name, string value) =>
        _ = RepositoryReader.Checked(await git.RunAsync(Home, ["config", "--global", name, value], MaxOutput, CancellationToken.None));
}