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

    // By name. Null for the first one that is found.
    public string? Editor { get; init; }

    // In the lists of branches, instead of the last changed first.
    public bool SortsBranchesByName { get; init; }

    public PictureSource Pictures { get; init; } = PictureSource.All;

    public DiffOptions Diff { get; init; } = new();

    // As it was when the window was last closed.
    public WindowPlace? Window { get; init; }
}