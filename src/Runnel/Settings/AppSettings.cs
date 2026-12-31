using Runnel.App;
using Runnel.Diff;

namespace Runnel.Settings;

internal enum Theme
{
    Windows,
    Dark,
    Light,
}

// Where pictures of authors are looked up: on the host of the repository and at Gravatar, only on the host, or nowhere.
internal enum PictureSource
{
    All,
    Host,
    None,
}

// Questions that can be switched off.
[Flags]
internal enum Prompts
{
    None = 0,
    RemoveRepository = 1,
    Discard = 2,
    DiscardForGood = 4,
    DropStash = 8,
    ForcePush = 16,
    DeleteWorktree = 32,
    CommitHidden = 64,
    All = 127,
}

// What becomes of changes when another branch is checked out.
internal enum ChangesOnSwitch
{
    Ask,
    Bring,
    Leave,
}

// Where the list of repositories has the name of the current branch.
internal enum BranchNames
{
    Always,
    Never,
    NotDefault,
}

// In pixels, as Windows counts them for a window that is not maximized, also while it is.
internal sealed record WindowPlace(int X, int Y, int Width, int Height, bool IsMaximized);

internal sealed record AppSettings
{
    public Theme Theme { get; init; } = Theme.Windows;

    // The one that was open last.
    public string? Repository { get; init; }

    // Of the list of changes, at 96 dpi.
    public int SidebarWidth { get; init; } = 250;

    // Of the files of a commit or a stash.
    public int FilesWidth { get; init; } = 250;

    // Changed files as folders instead of a list.
    public bool IsTree { get; init; }

    // The history as a graph instead of a list, and in it all branches instead of the current one.
    public bool IsGraph { get; init; }

    public bool ShowsAllBranches { get; init; }

    // The shortest time between two fetches in the background, and the longest.
    public const int MinFetchMinutes = 5;
    public const int MaxFetchMinutes = 24 * 60;

    // Between two fetches of the open repository in the background. 0 for none.
    public int FetchMinutes { get; init; } = 60;

    public Terminal Terminal { get; init; } = Terminal.PowerShell;

    // How a branch is updated from the default branch, instead of a merge.
    public bool UpdatesByRebase { get; init; }

    // See Editors.Named. Null for the first one that is found.
    public string? Editor { get; init; }

    // In the lists of branches, instead of the last changed first.
    public bool SortsBranchesByName { get; init; }

    // The button for them in the toolbar, also when there is only one.
    public bool AlwaysShowsWorktrees { get; init; } = true;

    // In the list of repositories. 0 for none.
    public int RecentRepositories { get; init; } = 3;

    public BranchNames BranchNames { get; init; } = BranchNames.Always;

    // Instead of a dot.
    public bool CountsChanges { get; init; }

    // New versions of Runnel are fetched and installed.
    public bool UpdatesItself { get; init; } = true;

    public PictureSource Pictures { get; init; } = PictureSource.All;

    // Those that the user doesn't want to see any more.
    public Prompts Skipped { get; init; }

    public ChangesOnSwitch OnSwitch { get; init; }

    public bool WarnsOfLongSummary { get; init; } = true;

    public DiffOptions Diff { get; init; } = new();

    // As it was when the window was last closed.
    public WindowPlace? Window { get; init; }
}