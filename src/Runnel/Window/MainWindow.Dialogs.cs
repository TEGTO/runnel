using Runnel.Git;
using Runnel.Native;
using Runnel.Repositories;
using Runnel.Settings;
using System.Drawing;

namespace Runnel.Window;

internal sealed partial class MainWindow
{
    private static string Version => typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? string.Empty;

    private const string HomePage = "https://github.com/TEGTO/runnel";

    private IReadOnlyList<(PointF[][] Icon, string Text, Action Click)> StartCards =>
    [
        (Icons.Clone, "Clone a repository from the Internet…", AskToClone),
        (Icons.Plus, "Create a New Repository on your local drive…", () => AskToCreate()),
        (Icons.Folder, "Add an Existing Repository from your local drive…", () => AskToAdd()),
        (Icons.Folders, "Add all repositories in a folder…", AskToAddAll),
    ];

    private Dialog Ask(string title, IReadOnlyList<DialogField> fields, string answer, Action<Dialog> submit, int width = 400, bool isDangerous = false)
    {
        Dialog dialog = null!;
        OpenPopup(() => dialog = new Dialog(_host, title, fields, answer, () => submit(dialog), width, isDangerous));
        return dialog;
    }

    private bool Skips(Prompts prompt) => (_settings.Skipped & prompt) != 0;

    // At the end of a command that asks first.
    private string Dots(Prompts prompt) => Skips(prompt) ? string.Empty : "…";

    // A question the user may not want to see again, unless it is none of the prompts.
    private void Confirm(Prompts prompt, string title, IReadOnlyList<DialogField> fields, string answer, Action go, int width = 400, int answerWidth = 120, PointF[][]? icon = null)
    {
        if (Skips(prompt))
        {
            go();
            return;
        }

        var never = new TickField("Do not show this message again") { IsAside = true };
        var dialog = Ask(title, prompt == Prompts.None ? fields : [.. fields, never], answer, _ =>
        {
            ClosePopup();
            if (never.IsOn)
            {
                SaveSettings(_settings with { Skipped = _settings.Skipped | prompt });
            }

            go();
        }, width, isDangerous: true);
        (dialog.AnswerWidth, dialog.AnswerIcon) = (answerWidth, icon);
    }

    // What the name becomes, when it can't stay as it was typed.
    private static TextLines Corrected(TextField name, Func<string, string> allowed, string what) =>
        new(() => allowed(name.Value) is { Length: > 0 } possible && possible != name.Value.Trim() ? $"Will be {what} {possible}" : string.Empty) { IsRemark = true };

    // Explorer copies paths in quotes.
    private static string PathIn(TextField field) => field.Value.Trim().Trim('"');

    private void AskToAdd(string folder = "")
    {
        var path = new TextField("Local path", folder, "repository path", () => Shell.AskForFolder(Handle, "Add local repository"));
        Dialog dialog = null!;
        dialog = Ask("Add local repository", [path], "Add repository", _ =>
            Look(root =>
            {
                ClosePopup();
                Open(root, Read(root));
            }));
        dialog.IsReady = () => path.Value.Length > 0 && dialog.Error == null;
        dialog.Changed = () => Look(_ => { });
        if (folder.Length > 0)
        {
            dialog.Changed();
        }

        // In the background, because a drive may take long to answer. By then something else may have been typed.
        void Look(Action<string> found)
        {
            var typed = PathIn(path);
            _ = Task.Run(() =>
            {
                var isThere = Path.IsPathFullyQualified(typed) && Directory.Exists(typed);
                var root = isThere ? RepositoryFiles.FindRoot(typed) : null;
                var isBare = isThere && RepositoryFiles.IsBare(typed);
                Post(() =>
                {
                    if (_popup != dialog || PathIn(path) != typed || typed.Length == 0)
                    {
                        return;
                    }

                    if (root != null)
                    {
                        found(root);
                    }
                    else if (isBare)
                    {
                        dialog.Fail("This directory appears to be a bare repository. Bare repositories are not supported.");
                    }
                    else
                    {
                        dialog.Fail("This directory does not appear to be a Git repository.", isThere ? ("Create a repository here instead", () => AskToCreate(typed)) : null);
                    }
                });
            });
        }
    }

    private void AskToCreate(string? target = null)
    {
        // One that is there already.
        string? existing = null;
        var parent = target ?? _path;
        parent = parent == null ? null : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(parent));
        var name = new TextField("Name", target == null ? string.Empty : Path.GetFileName(Path.TrimEndingDirectorySeparator(target)), "repository name");
        var folder = new TextField("Local path", parent ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Git"), "repository path", () => Shell.AskForFolder(Handle, "Create a new repository"));
        var correction = Corrected(name, NewRepository.NameFor, "created as");
        var preview = new TextLines(() => IsReady() ? "The repository will be created at" : string.Empty);
        var place = new TextLines(() => IsReady() ? Target() : string.Empty, isPath: true);
        var description = new TextField("Description", string.Empty);
        var readme = new TickField("Initialize this repository with a README");
        Dialog dialog = null!;
        dialog = Ask("Create a new repository", [name, correction, folder, description, readme, preview, place], "Create repository", _ =>
        {
            var (git, target) = (_services.Git!, Target());
            if (RepositoryFiles.IsRoot(target))
            {
                Refuse(target);
                return;
            }

            dialog.Wait();
            var (about, hasReadme) = (description.Value.Trim(), readme.IsOn);
            Do(() => NewRepository.CreateAsync(git, target, about, hasReadme), error =>
            {
                if (_popup == dialog && error != null)
                {
                    dialog.Fail(error);
                }
                else if (error == null)
                {
                    ClosePopup();
                    Open(target, Read(target));
                }
            });
        });
        dialog.IsReady = IsReady;
        dialog.Changed = Check;
        Check();

        bool IsReady() => _services.Git != null && IsComplete() && existing != Target();

        void Refuse(string target)
        {
            existing = target;
            dialog.Fail("There is a repository in this folder already.", ("Add it instead", () => AskToAdd(target)));
        }

        void Check()
        {
            if (!IsComplete())
            {
                return;
            }

            var typed = Target();
            _ = Task.Run(() =>
            {
                if (RepositoryFiles.IsRoot(typed))
                {
                    Post(() =>
                    {
                        if (_popup == dialog && IsComplete() && Target() == typed)
                        {
                            Refuse(typed);
                        }
                    });
                }
            });
        }

        bool IsComplete() => NewRepository.NameFor(name.Value).Length > 0 && Path.IsPathFullyQualified(PathIn(folder));

        string Target() => Path.Combine(PathIn(folder), NewRepository.NameFor(name.Value));
    }

    private void AskToAddAll()
    {
        if (Shell.AskForFolder(Handle, "Search for repositories in") is { } folder)
        {
            AskToAddAll(folder);
        }
    }

    public void AskToAddAll(string folder)
    {
        var found = new TickList("Searching…");
        Ask("Add all repositories in a folder", [new TextLines(folder, isPath: true), found], "Add repositories", _ =>
        {
            var paths = found.Chosen;
            ClosePopup();
            Do(() => AddAllAsync(paths), _ => { });
        }, width: 560);
        _searching?.Cancel();
        _searching?.Dispose();
        _searching = new CancellationTokenSource();
        var cancel = _searching.Token;
        _ = Task.Run(() =>
        {
            var paths = RepositoryFiles.FindAll(folder, cancel).Order(StringComparer.OrdinalIgnoreCase).ToList();
            Post(() =>
            {
                var isNew = paths.Where(p => _services.Book.Find(p) == null).ToList();
                found.Show(isNew, paths.Count == 0 ? "There is no repository in this folder" : "All of them are in the list already");
                Redraw();
            });
        }, cancel);
    }

    private Task AddAllAsync(IReadOnlyList<string> paths)
    {
        var repositories = paths.Select(p => new Repository(p, RepositoryFiles.ReadRemote(p)?.Owner)).ToList();
        Post(() =>
        {
            _services.Book.Add(repositories);
            if (_path == null && repositories.Count > 0)
            {
                Open(repositories[0].Path, Read(repositories[0].Path));
            }

            Redraw();
        });
        return Task.CompletedTask;
    }

    private void AskToRemove(string path)
    {
        if (Skips(Prompts.RemoveRepository))
        {
            Remove(path);
            return;
        }

        var name = Path.GetFileName(path);
        var recycle = new TickField("Also move this repository to Recycle Bin");
        IReadOnlyList<DialogField> fields = Directory.Exists(path) ? [recycle] : [];
        Ask("Remove repository", [new TextLines($"Are you sure you want to remove the repository \"{name}\" from Runnel?"), new TextLines("The repository will be removed from Runnel:", isQuiet: true), new TextLines(path, isPath: true, isQuiet: true), .. fields], "Remove", dialog =>
        {
            if (!recycle.IsOn)
            {
                ClosePopup();
                Remove(path);
                return;
            }

            if (_syncs.ContainsKey(path))
            {
                dialog.Fail("Git is still working in this repository. Try again when it has finished.");
                return;
            }

            dialog.Wait();
            // Git running in it would keep the folder from being moved.
            var worker = string.Equals(path, _path, StringComparison.OrdinalIgnoreCase) ? _worker : null;
            worker?.Dispose();
            if (worker != null)
            {
                // Windows shows its progress with this window still answering, which would then use it again.
                _worker = null;
            }

            Do(() => Task.WhenAll(worker?.Stopped ?? Task.CompletedTask, _writingIn == path ? _writing : Task.CompletedTask, _quiet.GetValueOrDefault(path) ?? Task.CompletedTask), _ =>
            {
                if (Shell.Recycle(Handle, path))
                {
                    ClosePopup();
                    Remove(path);
                    return;
                }

                if (worker != null)
                {
                    Open(path, Read(path));
                }

                dialog.Fail("The folder could not be moved to the Recycle Bin. It is still in the list.");
            });
        }, width: 450, isDangerous: true).AnswerIcon = Icons.Trash;
    }

    private void AskForGroup(Repository repository)
    {
        var group = new TextField("Group name", string.Empty);
        Ask($"New group for \"{repository.Name}\"", [group], "Create group", _ =>
        {
            _services.Book.Replace(repository.Path, repository with { Group = group.Value.Trim() });
            ClosePopup();
            OpenRepositoryList();
        }).IsReady = () => group.Value.Trim().Length > 0;
    }

    private void ShowAbout()
    {
        var notices = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");
        var dialog = Ask(string.Empty, [new AboutField(Version, () => _services.OpenPage($"{HomePage}/releases/tag/v{Version}"),
        [
            ("Runnel on GitHub", () => _services.OpenPage(HomePage)),
            ("License and Open Source Notices", () =>
            {
                if (File.Exists(notices))
                {
                    OpenFile(notices);
                }
                else
                {
                    _services.OpenPage($"{HomePage}/blob/main/THIRD-PARTY-NOTICES.txt");
                }
            }),
        ])], "Close", _ => ClosePopup(), width: 450);
        (dialog.HasHeader, dialog.HasCancel) = (false, false);
    }

    // In the background; the end is reported on the window's thread, with what went wrong or null.
    private void Do(Func<Task> work, Action<string?> done) => _ = Task.Run(async () =>
    {
        string? error = null;
        try
        {
            await work();
        }
        catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
        }

        Post(() => done(error));
    });
}