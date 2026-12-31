using Runnel.Diff;
using Runnel.People;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Runnel.Git;

// The commit the branch points to. Parent is null for the first one of all.
internal sealed record LastCommit(string Hash, string? Parent, bool IsMerge, DateTimeOffset At, string Message, bool IsPushed)
{
    public string Summary => Message.Split('\n')[0];

    public string Description => Message[Summary.Length..].Trim('\n');
}

internal sealed partial class RepositoryReader(GitRunner git, string root)
{
    private const int MaxStatusBytes = 256 << 20;
    public const int MaxDiffBytes = 8 << 20;
    // As much as Git itself looks at to tell binary files from text.
    private const int BinaryProbe = 8000;
    // What Git compares with before the first commit.
    public const string EmptyTree = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";

    public async Task<RepositoryStatus> ReadStatusAsync(CancellationToken cancel)
    {
        var output = await git.RunAsync(root, ["--no-optional-locks", "status", "--porcelain=v2", "--branch", "--untracked-files=all", "-z"], MaxStatusBytes, cancel);
        return StatusParser.Parse(Checked(output).Text);
    }

    // Head is what the folder is compared with.
    // To is the commit that has the changes, or null for the folder.
    public async Task<FileDiff> ReadDiffAsync(ChangedFile file, string? head, CancellationToken cancel, string? to = null)
    {
        if (!file.IsTracked)
        {
            return await ReadNewFileAsync(file.Path, cancel);
        }

        var output = await git.RunAsync(root, DiffArguments(file, head, to), MaxDiffBytes, cancel);
        return output.IsCut ? TooLarge : DiffParser.Parse(Checked(output).Text) with { LineEnds = LineEndsIn(output.Error) };
    }

    public static string[] DiffArguments(ChangedFile file, string? head, string? to = null)
    {
        string[] paths = file.OldPath == null ? [file.Path] : [file.OldPath, file.Path];
        // Literal, because a path such as "a[1].txt" would be a pattern otherwise. The rest is what the settings of the user could change.
        return ["--no-optional-locks", "--literal-pathspecs", "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--unified=3", "--submodule=short", "--find-renames", "--src-prefix=a/", "--dst-prefix=b/", head ?? EmptyTree, .. to == null ? [] : new[] { to }, "--", .. paths];
    }

    // Only for a repository that has commits.
    public async Task<LastCommit> ReadLastCommitAsync(CancellationToken cancel)
    {
        var commit = git.RunAsync(root, ["log", "-1", "--no-show-signature", "--encoding=UTF-8", "--format=%H%x00%P%x00%at%x00%B", "HEAD"], MaxDiffBytes, cancel);
        // Found on no remote, also when the branch itself has none.
        var unpushed = git.RunAsync(root, ["rev-list", "--max-count=1", "HEAD", "--not", "--remotes"], MaxDiffBytes, cancel);
        _ = await Task.WhenAll(commit, unpushed);
        var parts = Checked(await commit).Text.Split('\0', 4);
        var parents = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return new LastCommit(parts[0], parents.FirstOrDefault(), parents.Length > 1, DateTimeOffset.FromUnixTimeSeconds(long.Parse(parts[2], CultureInfo.InvariantCulture)),
            parts[3].TrimEnd(), Checked(await unpushed).Text.Length == 0);
    }

    // Who commits here, or null when Git doesn't know.
    public async Task<Person?> ReadIdentityAsync(CancellationToken cancel)
    {
        var output = await git.RunAsync(root, ["var", "GIT_AUTHOR_IDENT"], MaxDiffBytes, cancel);
        // "Name <address> time zone"
        return output.ExitCode == 0 ? Person.Parse(output.Text[..(output.Text.LastIndexOf('>') + 1)]) : null;
    }

    // Git only warns about it, in words.
    private static (string From, string To)? LineEndsIn(string warnings) =>
        LineEnds().Match(warnings) is { Success: true } match ? (match.Groups[1].Value, match.Groups[2].Value) : null;

    [GeneratedRegex(@"\b(LF|CRLF) will be replaced by (LF|CRLF)\b")]
    private static partial Regex LineEnds();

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
                ? FileDiff.Only("This is a new binary file.") with { IsBinary = true }
                : DiffParser.ForNewFile(Encoding.UTF8.GetString(content));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FileDiff.Only(ex.Message);
        }
    }

    public static GitOutput Checked(GitOutput output) =>
        output.ExitCode == 0 ? output : throw new GitException($"{output.Error.Trim()} (Git ended with code {output.ExitCode})");
}