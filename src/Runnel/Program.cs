using Runnel.App;
using Runnel.Git;
using Runnel.Logging;
using Runnel.Native;
using Runnel.People;
using Runnel.Repositories;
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

        // Started by Git, which only wants an answer.
        if (Environment.GetEnvironmentVariable(Questions.Variable) is { Length: > 0 } asker && args is [var question])
        {
            return Questions.Pass(asker, question);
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

        var found = GitExecutable.Find();
        var problem = ProblemWith(found);
        var questions = $"runnel-{Environment.ProcessId}-{Guid.NewGuid():N}";
        var git = found == null || problem != null ? null : new GitRunner(found, new Questioner(Environment.ProcessPath!.Replace('\\', '/'), Questions.Variable, questions));
        // Before the window is created: Git reads the repository in the meantime.
        var last = settings.Repository != null && RepositoryFiles.IsRoot(settings.Repository) ? settings.Repository : null;
        var root = folders.Length > 0 ? RepositoryFiles.FindRoot(folders[0]) : last;
        var worker = git == null || root == null ? null : MainWindow.Read(git, root);
        var (repositories, damage) = RepositoryBook.Load(AppPaths.RepositoriesFile);
        if (damage != null)
        {
            log.Warning(damage);
        }

        var book = new RepositoryBook(repositories, all => Try(() => JsonFile.Save(AppPaths.RepositoriesFile, RepositoryBook.Serialize(all)), log));
        var web = new Lazy<Web>(() => new Web(Web.ForPictures));
        var pictures = new PictureFinder(AppPaths.PictureDirectory, page => web.Value.Get(page));
        var updater = Updater.ForThisCopy(Version.Parse(AppInfo.Version), (address, target) =>
        {
            using var releases = new Web(Web.ForUpdates);
            return releases.Get(address, target);
        });
        // As warnings, because those are written in every build.
        var services = new WindowServices(changed => Try(() => SettingsStore.Save(AppPaths.SettingsFile, changed), log), book, git) { Log = log.Warning, QuestionAddress = questions, FindPicture = pictures.Find, IsAnimated = MainWindow.IsAnimatedInWindows, FetchUpdate = updater == null ? null : updater.Fetch, InstallUpdate = (update, restarts) => updater!.Install(update, restarts) };
        using var window = new MainWindow(settings, services);
        if (problem != null)
        {
            window.Fail("Runnel needs Git", problem);
        }
        else if (root != null)
        {
            window.Open(root, worker);
        }
        else if (folders.Length > 0)
        {
            window.OpenFolder(folders[0]);
        }
        else if (settings.Repository != null)
        {
            window.Open(settings.Repository, worker: null);
        }

        instance.Listen(paths =>
        {
            if (paths is [var path, ..])
            {
                window.OpenFolder(path);
            }

            window.BringToFront();
        });
        window.Show();
        window.LookForEditors(Editors.Find);
        MessageLoop.Run();
        return 0;
    }

    private static string? ProblemWith(GitExecutable? git) => git switch
    {
        null => "Git was not found. Install it from https://git-scm.com and start Runnel again.",
        { Version: { } version } when version < GitExecutable.Oldest => $"Git {version} is too old. Install {GitExecutable.Oldest} or newer from https://git-scm.com and start Runnel again.",
        _ => null,
    };

    private static void Try(Action save, FileLog log)
    {
        try
        {
            save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Not saved: {ex.Message}");
        }
    }
}