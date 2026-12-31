using Runnel.Git;

namespace Runnel.Repositories;

// One in the list. Owner is where its remote is kept, such as "gitlab.com/team"; Group is what the user sorted it under. OpenedAt is in UTC ticks.
// Summary and Description are what was typed for the next commit.
internal sealed record Repository(string Path, string? Owner = null, string? Group = null, bool IsPinned = false, long OpenedAt = 0, string Summary = "", string Description = "")
{
    // Made here and not pushed yet.
    public IReadOnlyList<string> NewTags { get; init; } = [];

    // Opened from the list of worktrees. Not in the list of repositories, where its repository is already.
    public bool IsWorktree { get; init; }

    // Instead of the one in the options. See Editors.Named.
    public string? Editor { get; init; }

    // For the next commit, a line for each.
    public string CoAuthors { get; init; } = string.Empty;

    public Halfway? Halfway { get; init; }

    public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
}