using Runnel.Diff;
using Runnel.Native;
using Runnel.People;
using Runnel.Syntax;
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
    // Nothing larger is shown.
    public const int MaxDiffBytes = 70_000_000;
    // Nor is this without being asked for.
    public const int AskBytes = 4_375_000;
    private const int MaxCodeBytes = 1 << 20;
    private const int MaxPictureBytes = 32 << 20;
    // Larger ones are shrunk, because no window is that wide.
    private const int MaxPictureSide = 1200;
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
    public async Task<FileDiff> ReadDiffAsync(ChangedFile file, string? head, CancellationToken cancel, string? to = null, bool hidesWhitespace = false, bool isForced = false)
    {
        var max = isForced ? MaxDiffBytes : AskBytes;
        if (!file.IsTracked)
        {
            return await ReadNewFileAsync(file.Path, max, cancel);
        }

        var output = await git.RunAsync(root, DiffArguments(file, head, to, hidesWhitespace), max, cancel);
        if (output.IsCut)
        {
            return TooLarge(max);
        }

        var diff = DiffParser.Parse(Checked(output).Text) with { LineEnds = LineEndsIn(output.Error) };
        if (!hidesWhitespace)
        {
            return diff;
        }

        // Git says nothing at all about a file in which only whitespace has changed. Lines are chosen for a commit by their place, and here some are missing.
        return diff with { HasChoice = false, HidesWhitespace = true, Note = output.Text.Length == 0 ? "Only whitespace changes found" : diff.Note };
    }

    public static string[] DiffArguments(ChangedFile file, string? head, string? to = null, bool hidesWhitespace = false)
    {
        string[] paths = file.OldPath == null ? [file.Path] : [file.OldPath, file.Path];
        // Literal, because a path such as "a[1].txt" would be a pattern otherwise. The rest is what the settings of the user could change.
        return ["--no-optional-locks", "--literal-pathspecs", "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--unified=3", "--submodule=short", "--find-renames", "--src-prefix=a/", "--dst-prefix=b/", .. hidesWhitespace ? new[] { "--ignore-all-space" } : [], head ?? EmptyTree, .. to == null ? [] : new[] { to }, "--", .. paths];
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

    private static FileDiff TooLarge(int max) => max < MaxDiffBytes
        ? FileDiff.Only("The diff is too large to be displayed by default.\nYou can try to show it anyway, but performance may be negatively impacted.") with { IsHeldBack = true }
        : FileDiff.Only("The diff is too large to be displayed.");

    // What the diff itself doesn't have: the rest of the file and what is in it, the pictures, or how large they are. Null when there is nothing to add.
    // Never fails: the diff is there already.
    public async Task<FileContents?> ReadContentsAsync(ChangedFile file, FileDiff diff, string? from, CancellationToken cancel, string? to = null)
    {
        if (diff.IsSubmodule || (diff.Lines.Count == 0 && !diff.IsBinary))
        {
            return null;
        }

        var isPicture = diff.IsBinary && PictureDecoder.CanRead(file.Path);
        var max = MaxCodeBytes;
        if (diff.IsBinary)
        {
            max = isPicture ? MaxPictureBytes : 0;
        }

        List<string> names = file.IsTracked ? [$"{from ?? EmptyTree}:{file.OldPath ?? file.Path}"] : [];
        if (to != null)
        {
            names.Add($"{to}:{file.Path}");
        }

        var stored = await ReadObjectsAsync(names, max, cancel);
        var (oldSize, old) = file.IsTracked ? stored[0] : default;
        var (newSize, now) = to != null ? stored[^1] : await ReadFromFolderAsync(file.Path, max, cancel);
        if (!diff.IsBinary)
        {
            var language = Languages.Of(file.Path);
            return new FileContents { Old = Colors(old), New = Colors(now) };

            CodeColors? Colors(byte[]? content) => content == null ? null : Scanner.Read(Encoding.UTF8.GetString(content), language);
        }

        return new FileContents { OldSize = oldSize, NewSize = newSize, OldPicture = PictureIn(old), NewPicture = PictureIn(now) };

        static Picture? PictureIn(byte[]? content) => content == null ? null : PictureDecoder.DecodeWhole(content, MaxPictureSide);
    }

    private async Task<(long? Size, byte[]? Content)> ReadFromFolderAsync(string path, int max, CancellationToken cancel)
    {
        try
        {
            var file = new FileInfo(Path.Combine(root, path));
            if (!file.Exists)
            {
                return default;
            }

            return (file.Length, file.Length <= max ? await File.ReadAllBytesAsync(file.FullName, cancel) : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    // One process for all of them. Without their contents when one is larger than that.
    private async Task<(long? Size, byte[]? Content)[]> ReadObjectsAsync(IReadOnlyList<string> names, int max, CancellationToken cancel)
    {
        if (names.Count == 0)
        {
            return [];
        }

        // One letter is one byte, whatever the file is.
        var output = await git.RunAsync(root, ["--no-optional-locks", "cat-file", max == 0 ? "--batch-check" : "--batch"], names.Count * (max + 200), cancel, Encoding.UTF8.GetBytes(string.Concat(names.Select(n => $"{n}\n"))), Encoding.Latin1);
        if (output.IsCut)
        {
            return await ReadObjectsAsync(names, 0, cancel);
        }

        var (found, at) = (new (long? Size, byte[]? Content)[names.Count], 0);
        for (var i = 0; i < names.Count; i++)
        {
            // "hash blob size", or that it is missing.
            var end = output.Text.IndexOf('\n', at);
            if (end < 0)
            {
                break;
            }

            var header = output.Text[at..end];
            at = end + 1;
            if (header.Split(' ') is [_, "blob", var number] && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var size))
            {
                found[i] = (size, max == 0 ? null : Encoding.Latin1.GetBytes(output.Text, at, size));
                at += max == 0 ? 0 : size + 1;
            }
        }

        return found;
    }

    // Read directly: asking Git would cost a process for the same content.
    private async Task<FileDiff> ReadNewFileAsync(string path, int max, CancellationToken cancel)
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

        if (file.Length > max)
        {
            return TooLarge(file.Length > MaxDiffBytes ? MaxDiffBytes : max);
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