using System.Diagnostics;

namespace Runnel.Git;

// SearchPath is what Git gets as PATH.
internal sealed record GitExecutable(string FilePath, string SearchPath)
{
    public static readonly Version Oldest = new(2, 38);

    private static readonly string[] UsualFolders =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Git\cmd"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Git\cmd"),
    ];

    // From the file itself: asking Git would cost a process. Null when the file doesn't say.
    public Version? Version => System.Version.TryParse(FileVersionInfo.GetVersionInfo(FilePath).FileVersion, out var version) ? version : null;

    public static GitExecutable? Find() => FindIn(Environment.GetEnvironmentVariable("PATH") ?? string.Empty, UsualFolders);

    public static GitExecutable? FindIn(string searchPath, IEnumerable<string> usualFolders)
    {
        foreach (var folder in searchPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Concat(usualFolders))
        {
            var found = Path.Combine(folder, "git.exe");
            if (File.Exists(found))
            {
                return Behind(found, folder, searchPath);
            }
        }

        return null;
    }

    // Git for Windows puts a launcher on the PATH that starts the real Git as a second process, about 35 ms more for every command.
    // What the launcher does besides is to let Git find its own tools.
    private static GitExecutable Behind(string found, string folder, string searchPath)
    {
        var root = Path.GetFullPath(Path.Combine(folder, ".."));
        var tools = Path.Combine(root, @"mingw64\bin");
        var real = Path.Combine(tools, "git.exe");
        return File.Exists(real)
            ? new GitExecutable(real, string.Join(Path.PathSeparator, tools, Path.Combine(root, @"usr\bin"), searchPath))
            : new GitExecutable(found, searchPath);
    }
}