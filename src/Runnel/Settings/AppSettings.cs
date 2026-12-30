namespace Runnel.Settings;

internal enum Theme
{
    Windows,
    Dark,
    Light,
}

// In pixels, as Windows counts them for a window that is not maximized, also while it is.
internal sealed record WindowPlace(int X, int Y, int Width, int Height, bool IsMaximized);

internal sealed record AppSettings
{
    public Theme Theme { get; init; } = Theme.Windows;

    // The one that was open last.
    public string? Repository { get; init; }

    // As it was when the window was last closed.
    public WindowPlace? Window { get; init; }
}