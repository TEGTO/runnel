using Microsoft.Win32;
using Runnel.Settings;

namespace Runnel.Window;

// Behind the text of a diff line, and behind its line numbers.
internal readonly record struct LineColors(uint Background, uint Gutter);

// The colours of Desktop Plus, as 0xAARRGGBB like the frame's pixels.
internal sealed record Palette(bool IsDark, uint Background, uint Text, uint SecondaryText, uint Line, uint Hover, uint Thumb, uint DiffGutter, LineColors Added, LineColors Deleted, LineColors Block)
{
    // The title bar is dark in both themes.
    public const uint TitleBar = 0xFF24292E;
    public const uint TitleBarLine = 0xFF000000;
    public const uint TitleBarHover = 0xFF2F363D;
    public const uint TitleBarText = 0xFFD1D5DA;
    public const uint CloseHover = 0xFFC42B1C; // as in other Windows title bars
    public const uint White = 0xFFFFFFFF;
    public const uint Accent = 0xFF0366D6;
    public const uint New = 0xFF28A745;
    public const uint Modified = 0xFFDBAB09;
    public const uint Removed = 0xFFD73A49;
    public const uint Renamed = Accent;
    public const uint Conflicted = 0xFFF66A0A;

    public static Palette Dark { get; } = new(true, 0xFF24292E, 0xFFF6F8FA, 0xFF959DA5, 0xFF141414, 0xFF2F363D, 0xFF586069, 0xFF1D2125,
        new(0xFF113A1B, 0xFF0B2611), new(0xFF450C0F, 0xFF2F090A), new(0xFF1D2125, 0xFF171A1D));

    public static Palette Light { get; } = new(false, White, 0xFF24292E, 0xFF6A737D, 0xFFE1E4E8, 0xFFF6F8FA, 0xFFC4C9CE, White,
        new(0xFFE6FFED, 0xFFCDFFD8), new(0xFFFFEEF0, 0xFFFFDCE0), new(0xFFF1F8FF, 0xFFDBEDFF));

    public static Palette For(Theme theme) => theme switch
    {
        Theme.Dark => Dark,
        Theme.Light => Light,
        Theme.Windows or _ => WindowsUsesDarkApps() ? Dark : Light,
    };

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }
}