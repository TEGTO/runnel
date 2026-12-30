using Microsoft.Win32;
using Runnel.Settings;

namespace Runnel.Window;

// The colours of Desktop Plus, as 0xAARRGGBB like the frame's pixels.
internal sealed record Palette(bool IsDark, uint Background, uint Text, uint SecondaryText)
{
    // The title bar is dark in both themes.
    public const uint TitleBar = 0xFF24292E;
    public const uint TitleBarLine = 0xFF000000;
    public const uint TitleBarHover = 0xFF2F363D;
    public const uint TitleBarText = 0xFFD1D5DA;
    public const uint CloseHover = 0xFFC42B1C; // as in other Windows title bars
    public const uint White = 0xFFFFFFFF;

    public static Palette Dark { get; } = new(true, 0xFF24292E, 0xFFF6F8FA, 0xFF959DA5);

    public static Palette Light { get; } = new(false, White, 0xFF24292E, 0xFF6A737D);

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