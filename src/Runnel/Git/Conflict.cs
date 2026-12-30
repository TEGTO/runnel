using System.Text;

namespace Runnel.Git;

internal enum Resolution
{
    // As it lies in the folder now.
    AsItIs,
    Ours,
    Theirs,
}

// One file of a stopped operation. Marks is how many conflicts are still in its text. IsManual: Git left no marks in it, so nobody can see from the file whether it is done.
// The sides are "A" for added, "U" for changed and "D" for deleted.
internal sealed record Conflict(string Path, int Marks, bool IsManual, char Ours, char Theirs)
{
    private const int BinaryProbe = 8000;
    private const int MaxOutput = 16 << 20;

    public static async Task<IReadOnlyList<Conflict>> ReadAllAsync(GitRunner git, string root, IReadOnlyList<ChangedFile> files, CancellationToken cancel)
    {
        var conflicted = files.Where(f => f.Sides != null).ToList();
        if (conflicted.Count == 0)
        {
            return [];
        }

        // Files that are never merged as text are marked so: "path NUL merge NUL unset NUL".
        var input = Encoding.UTF8.GetBytes(string.Concat(conflicted.Select(f => f.Path + '\0')));
        var attributes = RepositoryReader.Checked(await git.RunAsync(root, ["check-attr", "-z", "--stdin", "merge"], MaxOutput, cancel, input)).Text.Split('\0');
        var unmerged = Enumerable.Range(0, attributes.Length / 3).Where(i => attributes[(i * 3) + 2] is "unset" or "binary").Select(i => attributes[i * 3]).ToHashSet(StringComparer.Ordinal);
        return [.. conflicted.Select(f => Read(root, f, unmerged.Contains(f.Path)))];
    }

    private static Conflict Read(string root, ChangedFile file, bool isNeverMerged)
    {
        var full = System.IO.Path.Combine(root, file.Path);
        var (ours, theirs) = (file.Sides![0], file.Sides[1]);
        try
        {
            return isNeverMerged || file.Sides is not ("UU" or "AA") || !File.Exists(full) || IsBinary(full)
                ? new Conflict(file.Path, 0, IsManual: true, ours, theirs)
                : new Conflict(file.Path, File.ReadLines(full).Count(l => l.StartsWith("<<<<<<< ", StringComparison.Ordinal)), IsManual: false, ours, theirs);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another program has it open: not done, as far as anybody can tell.
            return new Conflict(file.Path, 1, IsManual: false, ours, theirs);
        }
    }

    private static bool IsBinary(string file)
    {
        using var stream = File.OpenRead(file);
        var start = new byte[BinaryProbe];
        return start.AsSpan(0, stream.ReadAtLeast(start, BinaryProbe, throwOnEndOfStream: false)).Contains((byte)0);
    }
}