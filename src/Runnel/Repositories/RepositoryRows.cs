using Runnel.Window;

namespace Runnel.Repositories;

// A heading when Repository is null, and IsClosed when nothing of it is shown. Prefix tells repositories with the same name apart.
internal sealed record RepositoryRow(string Title, Repository? Repository = null, string Prefix = "", bool IsClosed = false);

internal static class RepositoryRows
{
    private const string Pinned = "Pinned";
    private const string Recent = "Recent";
    private const string Other = "Other";
    // As in Desktop Plus: with fewer, the recent ones are in sight anyway.
    private const int ManyRepositories = 7;
    private const int MaxRecent = 3;
    private const string GitHub = "github.com/";

    public static IReadOnlyList<RepositoryRow> Build(IReadOnlyList<Repository> all, string filter, string? current, IReadOnlySet<string>? closed = null)
    {
        all = [.. all.Where(r => !r.IsWorktree)];
        var matching = NameFilter.Matching(all, filter.Trim(), r => r.Name);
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
        // As in Desktop Plus, which knows only the owners there.
        groups.AddRange(Grouped(rest.Where(r => r.Group == null && IsOnGitHub(r)), r => r.Owner![GitHub.Length..]));
        groups.Add((Other, rest.Where(r => r.Group == null && !IsOnGitHub(r))));
        // What is looked for is found in closed groups too.
        return [.. groups.SelectMany(g => Rows(g.Title, [.. g.Repositories], filter.Length == 0 && closed?.Contains(g.Title) == true))];
    }

    public static bool IsOnGitHub(Repository repository) => repository.Owner?.StartsWith(GitHub, StringComparison.OrdinalIgnoreCase) == true;

    private static IEnumerable<(string Title, IEnumerable<Repository> Repositories)> Grouped(IEnumerable<Repository> repositories, Func<Repository, string> title) =>
        repositories.GroupBy(title, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.AsEnumerable()));

    private static IEnumerable<RepositoryRow> Rows(string title, IReadOnlyList<Repository> repositories, bool isClosed)
    {
        var twice = repositories.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // The recent ones are in the order they were opened.
        IEnumerable<Repository> ordered = title == Recent ? repositories : repositories.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase);
        return repositories.Count == 0 ? [] :
        [
            new RepositoryRow(title, IsClosed: isClosed),
            .. ordered.Where(_ => !isClosed).Select(r => new RepositoryRow(r.Name, r, twice.Contains(r.Name) ? Path.GetFileName(Path.GetDirectoryName(r.Path)) + "\\" : string.Empty)),
        ];
    }
}