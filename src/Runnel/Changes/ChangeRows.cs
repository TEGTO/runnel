using Runnel.Git;
using Runnel.Window;

namespace Runnel.Changes;

// One line of the list. Its files are Count ones from First on, which is one for a file and all below it for a folder. Name is what is shown.
internal sealed record ChangeRow(string Key, string Name, int Depth, int First, int Count, ChangedFile? File = null)
{
    public string Folder => Key[1..];
}

// The changed files as they are listed: those the filter lets through, one below the other or as a tree.
internal sealed class ChangeRows
{
    public static readonly ChangeRows None = new([], []);

    private readonly List<ChangeRow> _rows;

    private ChangeRows(IReadOnlyList<ChangedFile> files, List<ChangeRow> rows) => (Files, _rows) = (files, rows);

    // In the order of the rows, also those in closed folders.
    public IReadOnlyList<ChangedFile> Files { get; }

    public IReadOnlyList<ChangeRow> Rows => _rows;

    // Closed has the folders whose files are not shown; null for a plain list.
    public static ChangeRows Build(IReadOnlyList<ChangedFile> files, string filter, IReadOnlySet<string>? closed)
    {
        var wanted = filter.Trim().Replace('\\', '/');
        // Those with the text itself come first, then those with only its letters in this order.
        List<ChangedFile> shown = wanted.Length == 0 ? [.. files] : [.. files.Where(f => IsAny(f, HasText) || IsAny(f, HasLetters)).OrderBy(f => !IsAny(f, HasText))];
        if (closed == null)
        {
            return new(shown, [.. shown.Select((f, i) => new ChangeRow(f.Path, f.Path, 0, i, 1, f))]);
        }

        shown.Sort((a, b) => Compare(a.Path, b.Path));
        var rows = new List<ChangeRow>();
        Add(0, shown.Count, 0, 0);
        return new(shown, rows);

        static bool IsAny(ChangedFile file, Func<string, bool> isMatch) => isMatch(file.Path) || (file.OldPath != null && isMatch(file.OldPath));

        bool HasText(string path) => path.Contains(wanted, StringComparison.CurrentCultureIgnoreCase);

        bool HasLetters(string path) => NameFilter.HasLetters(path, wanted);

        // Start is where the names begin in the paths.
        void Add(int first, int end, int depth, int start)
        {
            var i = first;
            while (i < end)
            {
                var path = shown[i].Path.TrimEnd('/');
                var slash = path.IndexOf('/', start);
                if (slash < 0)
                {
                    rows.Add(new ChangeRow(shown[i].Path, path[start..], depth, i, 1, shown[i]));
                    i++;
                    continue;
                }

                var next = EndOf(i, end, path[..(slash + 1)]);
                // A folder with nothing but one other folder in it shares a row with it.
                while (path.IndexOf('/', slash + 1) is > 0 and var deeper && EndOf(i, next, path[..(deeper + 1)]) == next)
                {
                    slash = deeper;
                }

                rows.Add(new ChangeRow(KeyOf(path[..slash]), path[start..slash], depth, i, next - i));
                if (wanted.Length > 0 || !closed.Contains(path[..slash]))
                {
                    Add(i, next, depth + 1, slash + 1);
                }

                i = next;
            }
        }

        int EndOf(int from, int end, string folder)
        {
            while (from < end && shown[from].Path.StartsWith(folder, StringComparison.Ordinal))
            {
                from++;
            }

            return from;
        }
    }

    // -1 when it isn't there.
    public int IndexOf(string? key) => _rows.FindIndex(r => r.Key == key);

    public IEnumerable<ChangedFile> FilesOf(ChangeRow row) => Files.Skip(row.First).Take(row.Count);

    // No path has this letter, so a folder is never taken for a file.
    private static string KeyOf(string folder) => $"\0{folder}";

    // Folders before files.
    private static int Compare(string a, string b)
    {
        var x = a.AsSpan().TrimEnd('/');
        var y = b.AsSpan().TrimEnd('/');
        while (true)
        {
            var (i, j) = (x.IndexOf('/'), y.IndexOf('/'));
            if (i < 0 != j < 0)
            {
                return i < 0 ? 1 : -1;
            }

            var left = i < 0 ? x : x[..i];
            var right = i < 0 ? y : y[..j];
            var order = left.CompareTo(right, StringComparison.OrdinalIgnoreCase);
            order = order == 0 ? left.CompareTo(right, StringComparison.Ordinal) : order;
            if (order != 0 || i < 0)
            {
                return order;
            }

            x = x[(i + 1)..];
            y = y[(j + 1)..];
        }
    }
}