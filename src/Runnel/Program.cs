using Runnel.App;
using Runnel.Git;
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
        string[] folders = [.. args.Select(Path.GetFullPath)];
        using var instance = SingleInstance.Claim(AppPaths.InstanceName, folders, AnswerTime);
        if (instance == null)
        {
            return 0;
        }

        var (settings, warning) = SettingsStore.Load(AppPaths.SettingsFile);
        if (warning != null)
        {
            log.Warning(warning);
        }

        var git = GitExecutable.Find();
        var problem = ProblemWith(git);
        // Before the window is created: Git reads the repository in the meantime.
        var folder = folders.FirstOrDefault() ?? settings.Repository;
        var opened = folder == null ? null : Read(folder);
        using var window = new MainWindow(settings, changed => Save(changed, log));
        if (folder != null)
        {
            window.Open(RepositoryReader.FindRoot(folder) ?? folder, opened);
        }

        if (problem != null)
        {
            window.Fail(problem);
        }

        instance.Listen(paths =>
        {
            if (paths is [var path, ..])
            {
                window.Open(RepositoryReader.FindRoot(path) ?? path, Read(path));
            }

            window.BringToFront();
        });
        window.Show();
        MessageLoop.Run();
        return 0;

        RepositoryWorker? Read(string path)
        {
            if (git == null || problem != null || RepositoryReader.FindRoot(path) is not { } root)
            {
                return null;
            }

            var worker = new RepositoryWorker(new RepositoryReader(new GitRunner(git), root));
            worker.Refresh();
            return worker;
        }
    }

    private static string? ProblemWith(GitExecutable? git) => git switch
    {
        null => "Git was not found. Install it from https://git-scm.com and start Runnel again.",
        { Version: { } version } when version < GitExecutable.Oldest => $"Git {version} is too old. Runnel needs {GitExecutable.Oldest} or newer, from https://git-scm.com",
        _ => null,
    };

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