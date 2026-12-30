namespace Runnel.Repositories;

// A heading when Repository is null. Prefix tells repositories with the same name apart.
internal sealed record RepositoryRow(string Title, Repository? Repository = null, string Prefix = "");

internal static class RepositoryRows
{
    private const string Pinned = "Pinned";
    private const string Recent = "Recent";
    private const string Other = "Other";
    // As in Desktop Plus: with fewer, the recent ones are in sight anyway.
    private const int ManyRepositories = 7;
    private const int MaxRecent = 3;

    public static IReadOnlyList<RepositoryRow> Build(IReadOnlyList<Repository> all, string filter, string? current)
    {
        var matching = Matching(all, filter.Trim());
        var groups = new List<(string Title, IEnumerable<Repository> Repositories)>
        {
            (Pinned, matching.Where(r => r.IsPinned)),
        };
        if (all.Count > ManyRepositories && filter.Length == 0)
        {
            groups.Add((Recent, matching.Where(r => r.OpenedAt > 0 && r.Path != current).OrderByDescending(r => r.OpenedAt).Take(MaxRecent)));
        }

        var rest = matching.Where(r => !r.IsPinned).ToList();
        groups.AddRange(Grouped(rest.Where(r => r.Group != null), r => r.Group!));
        groups.AddRange(Grouped(rest.Where(r => r.Group == null && r.Owner != null), r => r.Owner!));
        groups.Add((Other, rest.Where(r => r.Group == null && r.Owner == null)));
        return [.. groups.SelectMany(g => Rows(g.Title, [.. g.Repositories]))];
    }

    // Names that contain the text; only if there are none, those that have its letters in this order.
    private static List<Repository> Matching(IReadOnlyList<Repository> all, string filter)
    {
        var containing = all.Where(r => r.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        return containing.Count > 0 ? containing : [.. all.Where(r => HasLetters(r.Name, filter))];
    }

    private static bool HasLetters(string name, string letters)
    {
        var next = 0;
        foreach (var letter in name)
        {
            if (next < letters.Length && char.ToUpperInvariant(letter) == char.ToUpperInvariant(letters[next]))
            {
                next++;
            }
        }

        return next == letters.Length;
    }

    private static IEnumerable<(string Title, IEnumerable<Repository> Repositories)> Grouped(IEnumerable<Repository> repositories, Func<Repository, string> title) =>
        repositories.GroupBy(title, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.AsEnumerable()));

    private static IEnumerable<RepositoryRow> Rows(string title, IReadOnlyList<Repository> repositories)
    {
        var twice = repositories.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // The recent ones are in the order they were opened.
        IEnumerable<Repository> ordered = title == Recent ? repositories : repositories.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase);
        return repositories.Count == 0 ? [] :
        [
            new RepositoryRow(title),
            .. ordered.Select(r => new RepositoryRow(r.Name, r, twice.Contains(r.Name) ? Path.GetFileName(Path.GetDirectoryName(r.Path)) + "\\" : string.Empty)),
        ];
    }
}