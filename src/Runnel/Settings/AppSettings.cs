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

// In pixels, as Windows counts them for a window that is not maximized, also while it is.
internal sealed record WindowPlace(int X, int Y, int Width, int Height, bool IsMaximized);

internal sealed record AppSettings
{
    public Theme Theme { get; init; } = Theme.Windows;

    // The one that was open last.
    public string? Repository { get; init; }

    // Of the list of changes, at 96 dpi.
    public int SidebarWidth { get; init; } = 250;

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

    public PictureSource Pictures { get; init; } = PictureSource.All;

    public DiffOptions Diff { get; init; } = new();

    // As it was when the window was last closed.
    public WindowPlace? Window { get; init; }
}