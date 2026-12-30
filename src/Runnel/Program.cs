using Runnel.App;
using Runnel.Logging;
using Runnel.Settings;
using Runnel.Window;

namespace Runnel;

internal static class Program
{
    // How long another copy gets to take over the folders.
    private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(5);

    [STAThread]
    private static int Main(string[] args)
    {
        // First: the installer waits until this copy has ended.
        if (InstallerHooks.IsHook(args))
        {
            return 0;
        }

#if DEBUG
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Information, DateTime.Now);
#else
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Warning, DateTime.Now);
#endif
        using var instance = SingleInstance.Claim(AppPaths.InstanceName, [.. args.Select(Path.GetFullPath)], AnswerTime);
        if (instance == null)
        {
            return 0;
        }

        var (settings, warning) = SettingsStore.Load(AppPaths.SettingsFile);
        if (warning != null)
        {
            log.Warning(warning);
        }

        using var window = new MainWindow(settings, changed => Save(changed, log));
        instance.Listen(_ => window.BringToFront());
        window.Show();
        MessageLoop.Run();
        return 0;
    }

    private static void Save(AppSettings settings, FileLog log)
    {
        try
        {
            SettingsStore.Save(AppPaths.SettingsFile, settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Settings were not saved: {ex.Message}");
        }
    }
}