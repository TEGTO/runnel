using Runnel.Diff;
using System.Text;

namespace Runnel.Git;

internal sealed class RepositoryReader(GitRunner git, string root)
{
    private const int MaxStatusBytes = 256 << 20;
    public const int MaxDiffBytes = 8 << 20;
    // As much as Git itself looks at to tell binary files from text.
    private const int BinaryProbe = 8000;
    // What Git compares with before the first commit.
    private const string EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";

    // The folder that has the repository in it, for a folder anywhere inside. Null outside of any.
    public static string? FindRoot(string folder)
    {
        for (var current = new DirectoryInfo(folder); current != null; current = current.Parent)
        {
            // A file in worktrees and submodules.
            if (Path.Exists(Path.Combine(current.FullName, ".git")))
            {
                return current.FullName;
            }
        }

        return null;
    }

    public async Task<RepositoryStatus> ReadStatusAsync(CancellationToken cancel)
    {
        var output = await git.RunAsync(root, ["--no-optional-locks", "status", "--porcelain=v2", "--branch", "--untracked-files=all", "-z"], MaxStatusBytes, cancel);
        return StatusParser.Parse(Checked(output).Text);
    }

    // Head is what the folder is compared with.
    public async Task<FileDiff> ReadDiffAsync(ChangedFile file, string? head, CancellationToken cancel)
    {
        if (!file.IsTracked)
        {
            return await ReadNewFileAsync(file.Path, cancel);
        }

        string[] paths = file.OldPath == null ? [file.Path] : [file.OldPath, file.Path];
        // Literal, because a path such as "a[1].txt" would be a pattern otherwise.
        string[] arguments = ["--no-optional-locks", "--literal-pathspecs", "diff", "--no-ext-diff", "--no-color", "--find-renames", "--src-prefix=a/", "--dst-prefix=b/", head ?? EmptyTree, "--", .. paths];
        var output = await git.RunAsync(root, arguments, MaxDiffBytes, cancel);
        return output.IsCut ? TooLarge : DiffParser.Parse(Checked(output).Text);
    }

    private static FileDiff TooLarge => FileDiff.Only("The changes are too large to show.");

    // Read directly: asking Git would cost a process for the same content.
    private async Task<FileDiff> ReadNewFileAsync(string path, CancellationToken cancel)
    {
        var file = new FileInfo(Path.Combine(root, path));
        if (!file.Exists)
        {
            return FileDiff.Only(Directory.Exists(file.FullName) ? "This folder is a Git repository of its own." : "The file is no longer there.");
        }

        if (file.LinkTarget != null)
        {
            return FileDiff.Only($"A link to {file.LinkTarget}");
        }

        if (file.Length > MaxDiffBytes)
        {
            return TooLarge;
        }

        try
        {
            var content = await File.ReadAllBytesAsync(file.FullName, cancel);
            return content.AsSpan(0, Math.Min(content.Length, BinaryProbe)).Contains((byte)0)
                ? FileDiff.Only("This is a new binary file.")
                : DiffParser.ForNewFile(Encoding.UTF8.GetString(content));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FileDiff.Only(ex.Message);
        }
    }

    private static GitOutput Checked(GitOutput output) =>
        output.ExitCode == 0 ? output : throw new GitException($"{output.Error.Trim()} (Git ended with code {output.ExitCode})");
}