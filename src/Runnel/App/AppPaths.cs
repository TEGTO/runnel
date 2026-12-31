namespace Runnel.App;

internal static class AppPaths
{
    // Keeps tests and measurements out of the user's own settings and away from a running window.
    private static readonly string? Home = Environment.GetEnvironmentVariable("RUNNEL_HOME");

    public static string LogDirectory { get; } = Path.Combine(DataIn(Environment.SpecialFolder.LocalApplicationData), "logs");

    public static string PictureDirectory { get; } = Path.Combine(DataIn(Environment.SpecialFolder.LocalApplicationData), "pictures");

    public static string SettingsFile { get; } = Path.Combine(DataIn(Environment.SpecialFolder.ApplicationData), "settings.json");

    public static string RepositoriesFile { get; } = Path.Combine(DataIn(Environment.SpecialFolder.ApplicationData), "repositories.json");

    // Shared by every copy that should hand its folders to the same window.
    public static string InstanceName { get; } = "Runnel.Instance" + Home?.Replace('\\', '/');

    private static string DataIn(Environment.SpecialFolder folder) => Home ?? Path.Combine(Environment.GetFolderPath(folder), "runnel");
}