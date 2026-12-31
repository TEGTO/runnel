namespace Runnel.App;

internal static class AppPaths
{
    // Keeps tests and measurements out of the user's own settings and away from a running window.
    private static readonly string? Home = Environment.GetEnvironmentVariable("RUNNEL_HOME");

    private static readonly string Data = Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "runnel");
    // Not "runnel": that is where the installer puts the program, and every update empties it.
    private static readonly string LocalData = Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "runnel-data");

    public static string LogDirectory { get; } = Path.Combine(LocalData, "logs");

    public static string PictureDirectory { get; } = Path.Combine(LocalData, "pictures");

    public static string SettingsFile { get; } = Path.Combine(Data, "settings.json");

    public static string RepositoriesFile { get; } = Path.Combine(Data, "repositories.json");

    // Shared by every copy that should hand its folders to the same window.
    public static string InstanceName { get; } = "Runnel.Instance" + Home?.Replace('\\', '/');
}