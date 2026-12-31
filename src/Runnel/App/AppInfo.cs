namespace Runnel.App;

internal static class AppInfo
{
    public const string HomePage = "https://github.com/TEGTO/runnel";

    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? string.Empty;
}