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

    // By path. Operations that have stopped there, to go on with them after another repository was open.

    private readonly ChangesView _changes;
    // By path. What a repository looked like when it was last open.
    private readonly Dictionary<string, ChangesState> _known = new(StringComparer.OrdinalIgnoreCase);
    private RepositoryWorker? _worker;
    // Saving takes longer than showing what is known. Posting it is not enough, because Windows draws only when no message is left.
    private Action? _afterFrame;
    private string? _path;
    private bool _isMissing;
    private Problem? _problem;
    private CancellationTokenSource? _searching;

    // For tests: what is on screen.
    public ChangesView Changes => _changes;

    public string? Problem => _problem?.Title;

    // For tests: whether Git changes a repository.
    public bool IsWriting => _writingIn != null;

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

        RunAfterFrame();
        SaveDraft();
        if (!string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
        {
            CloseWhatBelongsHere();
        }

        if (_path != null && _changes.State is { } state)
        {
            if (_known.Count >= MaxKnownStates)
            {
                _known.Clear();
                _knownBranches.Clear();
            }

            _known[_path] = state;
            if (_branches != null)
            {
                _knownBranches[_path] = _branches;
            }
        }

        _worker?.Dispose();
        (_worker, _path, _isMissing, _problem) = (worker, path, worker == null, null);
        (_focusedStop, _isJustOpened) = (-1, true);
        // Only its branches: an operation that has stopped may be finished by now.
        _branches = worker == null ? null : _knownBranches.GetValueOrDefault(path);
        (_conflicts, _news) = ([], null);
        (_carried, _pending) = _services.Book.Find(path)?.Halfway ?? new Halfway(null, null);
        _isStopSeen = _carried != null || _pending != null;
        _resolved.Clear();
        _history.Clear();
        _changes.Restore(worker == null ? null : _known.GetValueOrDefault(path));
        var draft = _services.Book.Find(path);
        _changes.Panel!.Load(draft == null ? Draft.Empty : new Draft(draft.Summary, draft.Description, draft.CoAuthors));
        _changes.Panel.Author = null;
        ForgetPeople();
        _changes.IsBusy = path == _writingIn;
        if (worker == null)
        {
            ShowMissing(path);
        }
        else
        {
            worker.NotifyWith(() => Post(() => Collect(worker)));
        }

        _afterFrame = () => Remember(path);
        Redraw();
    }

    // What is answered there would be done in the other repository.
    private void CloseWhatBelongsHere()
    {
        _ = PInvoke.EndMenu();
        if (_drop != null)
        {
            _ = PInvoke.ReleaseCapture();
        }

        // Cloning goes on, and Git may still wait for an answer.
        while (_popup != null && _popup != _question && _popup is not Dialog { IsWaiting: true })
        {
            ClosePopup();
        }
    }

    private void RunAfterFrame()
    {
        var action = _afterFrame;
        _afterFrame = null;
        action?.Invoke();
    }

    // One that may be new, may lie inside a repository or may be none at all.
    public void OpenFolder(string folder)
    {
        // First, because there may be another repository around it.
        if (_services.Book.Find(folder) is { } listed)
        {
            if (listed.IsWorktree && folder != _path)
            {
                // Asked for by itself now.
                _services.Book.Replace(folder, listed with { IsWorktree = false });
            }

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
        var worker = new RepositoryWorker(git, root);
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
                    ReadHistory();
                    Redraw();
                    break;
                case LastCommitRead read:
                    _changes.Last = read.Commit;
                    Redraw();
                    break;
                case IdentityRead read:
                    _changes.Panel!.Author = read.Author;
                    Redraw();
                    break;
                case BranchesRead read:
                    BranchesWereRead(read);
                    break;
                case HistoryRead read:
                    _history.Add(read);
                    Redraw();
                    break;
                case CommitRead read:
                    _history.Show(read);
                    Redraw();
                    break;
                case StashRead read:
                    _changes.Show(read);
                    Redraw();
                    break;
                case DiffRead { To: not null } read:
                    // Also for the one that is not on screen now, because it doesn't ask again.
                    var (isCommit, isStash) = (_history.Show(read), _changes.Stashed.Show(read));
                    if ((isCommit || isStash) && !(isCommit ? _history.Diff : _changes.Stashed.Diff).HasOtherTools)
                    {
                        RedrawDiff();
                    }
                    else if (isCommit || isStash)
                    {
                        // It may have a button.
                        Redraw();
                    }

                    break;
                case DiffRead read when _changes.Show(read.File, read.Diff):
                    RedrawDiff();
                    break;
                case DiffRead:
                    Redraw();
                    break;
                case ContentsRead read:
                    ContentsWereRead(read);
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

    private void SaveHalfway(string path, Carried? carried, Rewriting? pending)
    {
        var halfway = carried == null && pending == null ? null : new Halfway(carried, pending);
        if (_services.Book.Find(path) is { } known && known.Halfway != halfway)
        {
            _services.Book.Replace(path, known with { Halfway = halfway });
        }
    }

    private void Remember(string path)
    {
        var known = _services.Book.Find(path) ?? new Repository(path);
        _services.Book.Replace(path, known with { OpenedAt = DateTime.UtcNow.Ticks, Owner = _isMissing ? known.Owner : RepositoryFiles.ReadRemote(path)?.Owner });
        SaveSettings(_settings with { Repository = path });
        _ = PInvoke.SetWindowText(Handle, $"{Path.GetFileName(path)} - {Title}");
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
        _ = _knownBranches.Remove(path);
        _ = _states.Remove(path);
        Opened<RepositoryPopup>()?.Refresh();
        if (!string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // The one that was open before.
        (_path, _afterFrame) = (null, null);
        if (_services.Book.All.MaxBy(r => r.OpenedAt) is { } next)
        {
            Open(next.Path, Read(next.Path));
            return;
        }

        _worker?.Dispose();
        (_worker, _isMissing, _problem, _focusedStop, _branches, _conflicts) = (null, false, null, 0, null, []);
        _changes.Restore(null);
        _ = PInvoke.SetWindowText(Handle, Title);
        SaveSettings(_settings with { Repository = null });
        Redraw();
    }

    private readonly HashSet<string> _closedGroups = new(StringComparer.Ordinal);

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
            (repository, at) => Choose(at, ItemsFor(repository)))
        {
            ShowGroupMenu = (title, repositories, at) => Choose(at, [new($"Pull all repositories in \"{title}\"", string.Empty, _pulling == null ? () => PullRepositories(repositories) : null)]),
            PullAll = () => (_pulling == null ? PullEverything : StopPulling)?.Invoke(),
            Pulling = () => _pulling,
            Closed = _closedGroups,
            Settings = _settings,
        };
        OpenPopup(() => new RepositoryPopup(_host, _services.Book, ListedPath, actions, Shortcut) { Width = () => SidebarWidth(ClientSize.Width), Resize = DragSidebar, IsResizing = () => _isResizing });
        ReadStates((RepositoryPopup)_popup!);
    }

    private void Choose(System.Drawing.Point at, IReadOnlyList<MenuItem?> items)
    {
        AskMenu(at, items);
        (_popup as RepositoryPopup)?.Refresh();
    }

    private void AskMenu(System.Drawing.Point at, IReadOnlyList<MenuItem?> items)
    {
        HideTip();
        var (background, selected, line, text, quietText) = _palette.ContextMenu;
        _contextMenu = new ContextMenu(new MenuLook(_fonts.Text, _dpiScale, _palette.IsDark, background, selected, line, text, quietText));
        var chosen = _contextMenu.Ask(Handle, ScreenPoint(at), items);
        _contextMenu = null;
        chosen?.Run?.Invoke();
    }
}