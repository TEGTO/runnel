using System.Text;

namespace Runnel.Git;

// The .gitignore at the top of a repository.
internal static class IgnoreFile
{
    public const string Name = ".gitignore";

    public static string PatternForFile(string path) => $"/{Escaped(path)}";

    public static string PatternForFolder(string folder) => $"/{Escaped(folder)}/";

    public static string PatternForExtension(string extension) => $"*{Escaped(extension)}";

    // Everything that is there stays byte for byte.
    public static void Add(string root, IEnumerable<string> patterns)
    {
        using var file = new FileStream(Path.Combine(root, Name), FileMode.OpenOrCreate, FileAccess.ReadWrite);
        var content = new byte[file.Length];
        file.ReadExactly(content);
        var lineEnd = content.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
        var start = content is [.., not (byte)'\n'] ? lineEnd : string.Empty;
        file.Write(Encoding.UTF8.GetBytes(start + string.Concat(patterns.Select(p => p + lineEnd))));
    }

    // A backslash in front of what would be a pattern otherwise. A space counts only at the end, where Git ignores it without one.
    private static string Escaped(string path)
    {
        var escaped = string.Concat(path.Select(c => c is '*' or '?' or '[' or '\\' ? $"\\{c}" : $"{c}"));
        return escaped.EndsWith(' ') ? $"{escaped[..^1]}\\ " : escaped;
    }
}