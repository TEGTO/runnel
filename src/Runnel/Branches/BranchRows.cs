using Runnel.Git;
using Runnel.Window;

namespace Runnel.Branches;

// A heading when Branch is null.
internal sealed record BranchRow(string Title, Branch? Branch = null);

internal static class BranchRows
{
    public static IReadOnlyList<BranchRow> Build(BranchList branches, string filter, bool isByName)
    {
        var matching = NameFilter.Matching(branches.All, filter.Trim(), b => b.Name);
        var recent = branches.Recent.Select(n => matching.Find(b => !b.IsRemote && b.Name == n)).OfType<Branch>().ToList();
        var main = matching.Find(b => b.Name == branches.Default?.Name);
        var others = matching.Where(b => b != main && !recent.Contains(b));
        return
        [
            .. Rows("Default branch", main == null ? [] : [main]),
            .. Rows("Recent branches", recent),
            .. Rows("Other branches", isByName ? others.OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase) : others.OrderByDescending(b => b.At).ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)),
        ];
    }

    private static IEnumerable<BranchRow> Rows(string title, IEnumerable<Branch> branches)
    {
        var rows = branches.Select(b => new BranchRow(b.Name, b)).ToList();
        return rows.Count == 0 ? [] : [new BranchRow(title), .. rows];
    }
}