using System.Globalization;

namespace Runnel.Git;

// Reads `git status --porcelain=v2 --branch -z`: entries end with NUL, so any file name is possible.
internal static class StatusParser
{
    // How many fields stand before the path, which may contain spaces itself.
    private const int FieldsOfChanged = 8;
    private const int FieldsOfRenamed = 9;
    private const int FieldsOfConflicted = 10;

    public static RepositoryStatus Parse(string output)
    {
        string? head = null, branch = null, upstream = null;
        int ahead = 0, behind = 0;
        var isCompared = false;
        var files = new Dictionary<string, ChangedFile>(StringComparer.Ordinal);
        var rest = output.AsSpan();
        while (Next(ref rest) is { Length: > 1 } entry)
        {
            switch (entry[0])
            {
                case '#':
                    ReadHeader(entry[2..]);
                    break;
                case '1':
                    Add(Changed(PathAfter(entry, FieldsOfChanged), entry[2], entry[3]));
                    break;
                case '2':
                    Add(Renamed(PathAfter(entry, FieldsOfRenamed), Next(ref rest).ToString(), entry[2], entry[3]));
                    break;
                case 'u':
                    Add(new ChangedFile(PathAfter(entry, FieldsOfConflicted), ChangeKind.Conflicted, Sides: entry[2..4].ToString()));
                    break;
                case '?':
                    Add(new ChangedFile(entry[2..].ToString(), ChangeKind.New, IsTracked: false));
                    break;
                default:
                    break;
            }
        }

        return new RepositoryStatus(head, branch, upstream, ahead, behind, [.. files.Values.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)]) { IsUpstreamGone = upstream != null && !isCompared };

        void Add(ChangedFile? file)
        {
            if (file != null)
            {
                // Removed from the index but still on disk: Git reports it as deleted and as untracked.
                files[file.Path] = files.TryGetValue(file.Path, out var known) && known.Kind == ChangeKind.Deleted
                    ? new ChangedFile(file.Path, ChangeKind.Modified)
                    : file;
            }
        }

        void ReadHeader(ReadOnlySpan<char> header)
        {
            var space = header.IndexOf(' ');
            var value = header[(space + 1)..];
            switch (header[..space])
            {
                case "branch.oid":
                    head = value is "(initial)" ? null : value.ToString();
                    break;
                case "branch.head":
                    branch = value is "(detached)" ? null : value.ToString();
                    break;
                case "branch.upstream":
                    upstream = value.ToString();
                    break;
                case "branch.ab":
                    isCompared = true;
                    var middle = value.IndexOf(' ');
                    ahead = int.Parse(value[1..middle], CultureInfo.InvariantCulture);
                    behind = int.Parse(value[(middle + 2)..], CultureInfo.InvariantCulture);
                    break;
                default:
                    break;
            }
        }
    }

    // X is what changed between the last commit and the index, Y between the index and the folder. Runnel shows both as one.
    private static ChangedFile? Changed(string path, char x, char y) => (x, y) switch
    {
        ('A', 'D') => null,
        (_, 'D') or ('D', _) => new ChangedFile(path, ChangeKind.Deleted),
        ('A', _) or (_, 'A') => new ChangedFile(path, ChangeKind.New),
        _ => new ChangedFile(path, ChangeKind.Modified),
    };

    private static ChangedFile Renamed(string path, string oldPath, char x, char y) => (x, y) switch
    {
        (_, 'D') => new ChangedFile(oldPath, ChangeKind.Deleted),
        ('C', _) or (_, 'C') => new ChangedFile(path, ChangeKind.New),
        _ => new ChangedFile(path, ChangeKind.Renamed, OldPath: oldPath),
    };

    private static ReadOnlySpan<char> Next(ref ReadOnlySpan<char> rest)
    {
        var end = rest.IndexOf('\0');
        var entry = end < 0 ? rest : rest[..end];
        rest = end < 0 ? [] : rest[(end + 1)..];
        return entry;
    }

    private static string PathAfter(ReadOnlySpan<char> entry, int fields)
    {
        for (var i = 0; i < fields; i++)
        {
            entry = entry[(entry.IndexOf(' ') + 1)..];
        }

        return entry.ToString();
    }
}