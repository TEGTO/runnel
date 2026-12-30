using Runnel.Git;

namespace Runnel.Repositories;

internal static class NewRepository
{
    // What Windows allows in the name of a folder.
    public static string NameFor(string typed) => string.Concat(typed.Trim().Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0 ? c : '-')).TrimEnd('.');

    private const int MaxOutput = 64 * 1024;

    // Throws GitException or IOException. The folder may exist, but not be a repository.
    public static async Task CreateAsync(GitRunner git, string folder, string description, bool hasReadme)
    {
        _ = Directory.CreateDirectory(folder);
        var branch = await git.RunAsync(folder, ["config", "init.defaultBranch"], MaxOutput, CancellationToken.None);
        await RunAsync(["init", "--initial-branch", branch.Text.Trim() is { Length: > 0 } name ? name : "main"]);
        if (description.Length > 0)
        {
            await File.WriteAllTextAsync(Path.Combine(folder, ".git", "description"), description);
        }

        List<string> files = [".gitattributes"];
        await WriteAsync(files[0], "# Auto detect text files and perform LF normalization\n* text=auto\n");
        if (hasReadme)
        {
            files.Add("README.md");
            await WriteAsync(files[1], $"# {Path.GetFileName(folder)}\n{(description.Length > 0 ? $"{description}\n" : string.Empty)}");
        }

        await RunAsync(["add", "--", .. files]);
        await RunAsync(["commit", "--message", "Initial commit"]);

        // Never over one that is there already.
        async Task WriteAsync(string name, string text)
        {
            var file = Path.Combine(folder, name);
            if (!File.Exists(file))
            {
                await File.WriteAllTextAsync(file, text);
            }
        }

        async Task RunAsync(string[] arguments)
        {
            var output = await git.RunAsync(folder, arguments, MaxOutput, CancellationToken.None);
            if (output.ExitCode != 0)
            {
                throw new GitException(output.Error.Trim());
            }
        }
    }
}