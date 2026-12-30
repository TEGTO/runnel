using Runnel.Changes;
using Runnel.Git;
using Runnel.Native;
using Runnel.Repositories;
using Windows.Win32;

namespace Runnel.Window;

// The open repository and the list of all of them.
internal sealed partial class MainWindow
{
    private const int MaxKnownStates = 50;

    private readonly ChangesView _changes;
    // By path. What a repository looked like when it was last open.
    private readonly Dictionary<string, ChangesState> _known = new(StringComparer.OrdinalIgnoreCase);
    private RepositoryWorker? _worker;
    private string? _path;
    private bool _isMissing;
    private Problem? _problem;
    private CancellationTokenSource? _searching;

    // For tests: what is on screen.
    public ChangesView Changes => _changes;

    public string? Problem => _problem?.Title;

    private string? BranchName => _changes.Status switch
    {
        null => null,
        { Branch: { } branch } => branch,
        { Head: { } head } => head[..Math.Min(7, head.Length)],
        _ => null,
    };

    // The worker may be reading already; null when the folder isn't there.
    public void Open(string path, RepositoryWorker? worker)
    {
        // The window says already what to do about it.
        if (_services.Git == null)
        {
            return;
        }

        if (_path != null && _changes.State is { } state)
        {
            if (_known.Count >= MaxKnownStates)
            {
                _known.Clear();
            }

            _known[_path] = state;
        }

        _worker?.Dispose();
        (_worker, _path, _isMissing, _problem) = (worker, path, worker == null, null);
        _changes.Restore(worker == null ? null : _known.GetValueOrDefault(path));
        _ = PInvoke.SetWindowText(Handle, $"{Path.GetFileName(path)} - {Title}");
        if (worker == null)
        {
            ShowMissing(path);
        }
        else
        {
            worker.NotifyWith(() => Post(() => Collect(worker)));
        }

        // After the first frame: saving takes longer than showing what is known.
        Post(() => Remember(path));
        Redraw();
    }

    // One that may be new, may lie inside a repository or may be none at all.
    public void OpenFolder(string folder)
    {
        // First, because there may be another repository around it.
        if (_services.Book.Find(folder) != null)
        {
            Open(folder, Read(folder));
        }
        else if (RepositoryFiles.FindRoot(folder) is { } root)
        {
            Open(root, Read(root));
        }
        else
        {
            AskToAdd(folder);
        }
    }

    // Starts reading, before the window has to be there.
    public static RepositoryWorker Read(GitRunner git, string root)
    {
        var worker = new RepositoryWorker(new RepositoryReader(git, root));
        worker.Refresh();
        return worker;
    }

    public void Fail(string title, string text) => ShowProblem(new Problem(title, text, null, []));

    private RepositoryWorker? Read(string root) => _services.Git == null || !RepositoryFiles.IsRoot(root) ? null : Read(_services.Git, root);

    private void Refresh()
    {
        if (_isMissing && _path != null && RepositoryFiles.IsRoot(_path))
        {
            OpenFolder(_path);
        }

        _worker?.Refresh();
    }

    private void Collect(RepositoryWorker worker)
    {
        // One that was closed in the meantime.
        if (worker != _worker)
        {
            return;
        }

        while (worker.Collect() is { } answer)
        {
            switch (answer)
            {
                case StatusRead read:
                    _problem = null;
                    _changes.Status = read.Status;
                    Redraw();
                    break;
                case DiffRead read:
                    _changes.Show(read.File, read.Diff);
                    RedrawDiff();
                    break;
                case ReadFailed when !RepositoryFiles.IsRoot(_path!):
                    Open(_path!, worker: null);
                    return;
                case ReadFailed failed:
                    ShowProblem(ProblemFrom(_path!, failed.Reason));
                    break;
                default:
                    break;
            }
        }
    }

    private void Remember(string path)
    {
        var known = _services.Book.Find(path) ?? new Repository(path);
        _services.Book.Replace(path, known with { OpenedAt = DateTime.UtcNow.Ticks, Owner = _isMissing ? known.Owner : RepositoryFiles.ReadRemote(path)?.Owner });
        SaveSettings(_settings with { Repository = path });
    }

    private void ShowMissing(string path) => ShowProblem(new Problem($"Can't find \"{Path.GetFileName(path)}\"", "It was last seen at", path,
        [("Locate…", () => Locate(path)), ("Remove", () => AskToRemove(path))], ("Check again.", () => OpenFolder(path))));

    private Problem ProblemFrom(string path, string reason)
    {
        (string, Action) remove = ("Remove", () => AskToRemove(path));
        return reason.Contains("dubious ownership", StringComparison.Ordinal)
            ? new Problem($"\"{Path.GetFileName(path)}\" is potentially unsafe", "It belongs to another user of this computer. Trust it only if you trust its owner: its settings can start programs.", path, [("Trust repository", () => Trust(path)), remove])
            : new Problem($"Can't read \"{Path.GetFileName(path)}\"", "Git says:", reason, [("Try again", () => _worker?.Refresh()), remove]);
    }

    private void Trust(string path) => Do(() => TrustedFolders.AddAsync(_services.Git!, path), error =>
    {
        if (error == null)
        {
            _worker?.Refresh();
        }
        else
        {
            ShowProblem(ProblemFrom(path, error));
        }
    });

    private void ShowProblem(Problem problem)
    {
        (_problem, _focusedStop) = (problem, -1);
        Redraw();
    }

    private void Locate(string path)
    {
        if (Shell.AskForFolder(Handle, $"Where is {Path.GetFileName(path)}?") is not { } folder)
        {
            return;
        }

        if (RepositoryFiles.FindRoot(folder) is { } root)
        {
            _services.Book.Replace(path, _services.Book.Find(path)! with { Path = root });
            Open(root, Read(root));
        }
        else
        {
            AskToAdd(folder);
        }
    }

    private void Remove(string path)
    {
        _services.Book.Remove(path);
        _ = _known.Remove(path);
        if (!string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // The one that was open before.
        _path = null;
        if (_services.Book.All.MaxBy(r => r.OpenedAt) is { } next)
        {
            Open(next.Path, Read(next.Path));
            return;
        }

        _worker?.Dispose();
        (_worker, _isMissing, _problem, _focusedStop) = (null, false, null, 0);
        _changes.Restore(null);
        _ = PInvoke.SetWindowText(Handle, Title);
        SaveSettings(_settings with { Repository = null });
        Redraw();
    }

    private void OpenRepositoryList()
    {
        if (_popup is RepositoryPopup)
        {
            ClosePopup();
            return;
        }

        var actions = new RepositoryActions(
            repository =>
            {
                ClosePopup();
                if (repository.Path != _path)
                {
                    Open(repository.Path, Read(repository.Path));
                }
            },
            at => Choose(at, AddItems),
            (repository, at) => Choose(at, ItemsFor(repository)));
        OpenPopup(() => new RepositoryPopup(_host, _services.Book, _path, actions, Shortcut) { Width = SidebarWidth(ClientSize.Width) });
        var paths = _services.Book.All.Select(r => r.Path).ToList();
        _ = Task.Run(() =>
        {
            var missing = paths.Where(p => !RepositoryFiles.IsRoot(p)).ToHashSet();
            Post(() => (_popup as RepositoryPopup)?.ShowMissing(missing));
        });
    }

    private void Choose(System.Drawing.Point at, IReadOnlyList<MenuItem?> items)
    {
        ContextMenu.Ask(Handle, ScreenPoint(at), items, _palette.IsDark)?.Run?.Invoke();
        (_popup as RepositoryPopup)?.Refresh();
    }
}