using Runnel.Git;
using Runnel.Repositories;
using Windows.Win32;

namespace Runnel.Window;

// What brings news from the remotes without the user waiting for it: fetching in the background, and Pull all.
internal sealed partial class MainWindow
{
    private const nuint FetchTimer = 4;
    private const nuint OthersTimer = 9;
    // For the marks in the list of repositories. As often as in Desktop Plus.
    private const uint OthersTime = 15 * 60 * 1000;
    private const uint FirstOthersTime = 60 * 1000;
    // As in Desktop Plus: going back and forth between repositories doesn't fetch each time.
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(30);

    // By path, each of them. They end without an error.
    private readonly Dictionary<string, Task> _quiet = new(StringComparer.OrdinalIgnoreCase);
    // When it was last tried in the background, and whether that failed. Git itself doesn't always note it.
    private readonly Dictionary<string, (DateTimeOffset At, bool IsFailed)> _tried = new(StringComparer.OrdinalIgnoreCase);
    // What the list of repositories says, as it was read last.
    private readonly Dictionary<string, RepositoryState> _states = new(StringComparer.OrdinalIgnoreCase);
    private bool _isJustOpened;
    private bool _plansOthers;
    private (int Done, int All)? _pulling;
    // Stays until it was read, whichever repository is open.
    private Notice? _pulled;

    // For tests: whether something is fetched in the background.
    public bool IsFetching => _quiet.Count > 0;

    private DateTimeOffset? FailedAt => _path != null && _tried.TryGetValue(_path, out var tried) && tried.IsFailed ? tried.At : null;

    // Whenever something may have changed: fetches when it is time, else asks Windows to come back then.
    private void PlanFetch()
    {
        PlanOthers(FirstOthersTime);
        _ = PInvoke.KillTimer(Handle, FetchTimer);
        if (_settings.FetchMinutes == 0 || _path == null || _branches is not { Remote: { } remote } || _syncs.ContainsKey(_path) || _quiet.ContainsKey(_path))
        {
            return;
        }

        var (now, interval) = (DateTimeOffset.Now, TimeSpan.FromMinutes(_settings.FetchMinutes));
        interval = _isJustOpened && interval > Fresh ? Fresh : interval;
        _isJustOpened = false;
        var last = _tried.TryGetValue(_path, out var tried) && !(_branches.FetchedAt > tried.At) ? tried.At : _branches.FetchedAt;
        var wait = last == null ? TimeSpan.Zero : last.Value + interval - now;
        if (wait <= TimeSpan.Zero)
        {
            FetchQuietly(_path, remote);
            return;
        }

        unsafe
        {
            // No longer than that, whatever the clock was set to.
            _ = PInvoke.SetTimer(Handle, FetchTimer, (uint)Math.Min(wait.TotalMilliseconds, interval.TotalMilliseconds) + 1, null);
        }
    }

    private void PlanOthers(uint time)
    {
        if (!_plansOthers)
        {
            _plansOthers = true;
            unsafe
            {
                _ = PInvoke.SetTimer(Handle, OthersTimer, time, null);
            }
        }
    }

    // One after another, so that nobody notices.
    public void FetchOthers()
    {
        _ = PInvoke.KillTimer(Handle, OthersTimer);
        _plansOthers = false;
        var paths = new Queue<string>(_settings.FetchMinutes == 0 || _services.Git == null ? [] : _services.Book.All.Where(r => !r.IsWorktree).OrderByDescending(r => r.OpenedAt).Select(r => r.Path));
        Next();

        void Next()
        {
            while (_settings.FetchMinutes != 0 && paths.TryDequeue(out var path))
            {
                if (!string.Equals(path, _path, StringComparison.OrdinalIgnoreCase) && !_syncs.ContainsKey(path) && !_quiet.ContainsKey(path) && _writingIn != path)
                {
                    FetchQuietly(path, null, Next);
                    return;
                }
            }

            PlanOthers(OthersTime);
        }
    }

    // Not stopped when it is in the way: that could leave a lock behind. Whoever wants the remote waits for it instead.
    // Without a name it is the usual remote, if there is one.
    private void FetchQuietly(string path, string? remote, Action? then = null)
    {
        var git = _services.Git!;
        var client = new RemoteClient(git, path, null, CancellationToken.None);
        _quiet[path] = Task.Run(async () =>
        {
            var isFailed = false;
            RepositoryState? state = null;
            try
            {
                var name = remote ?? UsualRemote(path);
                if (name != null)
                {
                    await client.FetchAsync(name);
                }

                if (remote == null && RepositoryFiles.IsRoot(path))
                {
                    await RepositoryState.ReadAllAsync(git, [path], (_, read) => state = read, CancellationToken.None);
                }
            }
            catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
            {
                isFailed = true;
            }

            Post(() =>
            {
                _ = _quiet.Remove(path);
                _tried[path] = (DateTimeOffset.Now, isFailed);
                if (state != null)
                {
                    ShowState(path, state);
                }

                then?.Invoke();
                if (string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
                {
                    _worker?.Refresh();
                    Redraw();
                }
            });
        });
    }

    private static string? UsualRemote(string path) =>
        RepositoryFiles.IsRoot(path) && RepositoryFiles.ReadRemotes(path) is { Count: > 0 } remotes ? remotes.Keys.FirstOrDefault(r => r == "origin") ?? remotes.Keys.First() : null;

    private Action? PullEverything => _pulling == null && _services.Git != null && _services.Book.All.Any(r => !r.IsWorktree) ? () => PullRepositories(_services.Book.All) : null;

    private void StopPulling()
    {
        foreach (var sync in _syncs.Values.Where(s => s.IsForAll))
        {
            sync.Stop();
        }
    }

    public void PullRepositories(IEnumerable<Repository> repositories)
    {
        if (_pulling != null || _services.Git is not { } git)
        {
            return;
        }

        var results = new List<PullResult>();
        var chosen = new List<(string Path, Sync Sync, Task Before)>();
        foreach (var path in repositories.Where(r => !r.IsWorktree).Select(r => r.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
        {
            if (_syncs.ContainsKey(path) || _writingIn == path)
            {
                results.Add(new PullResult(path, PullOutcome.Skipped, "Runnel is working in it"));
                continue;
            }

            var sync = new Sync("Pulling all", mustFinish: true) { IsForAll = true };
            _syncs[path] = sync;
            chosen.Add((path, sync, _quiet.GetValueOrDefault(path) ?? Task.CompletedTask));
        }

        ListenForQuestions();
        (_pulling, _pulled) = ((0, chosen.Count), null);
        Redraw();
        _ = Task.Run(async () =>
        {
            await Parallel.ForEachAsync(chosen, new ParallelOptions { MaxDegreeOfParallelism = PullAll.AtOnce }, async (one, _) =>
            {
                // When it is stopped before that, the rest says so.
                await one.Before.WaitAsync(one.Sync.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                var result = await PullAll.RunAsync(git, one.Path, progress => Post(() =>
                {
                    one.Sync.Progress = progress;
                    if (one.Path == _path)
                    {
                        Redraw();
                    }
                }), one.Sync.Token);
                Post(() => Pulled(one.Path, one.Sync, result));
            });
            Post(Finish);
        });

        void Pulled(string path, Sync sync, PullResult result)
        {
            _ = _syncs.Remove(path);
            sync.Dispose();
            _ = _tried.Remove(path);
            if (result.Outcome == PullOutcome.Failed)
            {
                _tried[path] = (DateTimeOffset.Now, true);
            }

            results.Add(result);
            _pulling = (_pulling!.Value.Done + 1, chosen.Count);
            if (result.State is { } state)
            {
                ShowState(path, state);
            }

            if (string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
            {
                _worker?.Refresh();
            }

            Redraw();
        }

        void Finish()
        {
            _pulling = null;
            ForgetQuestions();
            var (pulled, failed) = (results.Count(r => r.Outcome == PullOutcome.Pulled), results.Count(r => r.Outcome == PullOutcome.Failed));
            _pulled = new Notice($"Pulled {pulled} of {(results.Count == 1 ? "1 repository" : $"{results.Count} repositories")}{(failed > 0 ? $", {failed} failed" : string.Empty)}.", IsWarning: failed > 0, ("Show details", () => ShowSummary(results)), ForgetPulled);
            Redraw();
        }
    }

    private void ShowSummary(IReadOnlyList<PullResult> results)
    {
        Ask("Pull all repositories", [new PullSummary(results)], "Close", _ => ClosePopup(), width: 640).HasCancel = false;
        ForgetPulled();
    }

    private void ForgetPulled()
    {
        _pulled = null;
        Redraw();
    }

    private void ShowState(string path, RepositoryState state)
    {
        _states[path] = state;
        if (Opened<RepositoryPopup>() is { } list)
        {
            // One after another arrives while it may be scrolled.
            ChangeList(() => list.ShowStates(_states));
        }
    }

    // As long as the list is open. Those at the top come first.
    private void ReadStates(RepositoryPopup popup)
    {
        popup.ShowStates(_states);
        var paths = popup.Rows.Select(r => r.Repository?.Path).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var (git, closed) = (_services.Git, popup.Closed);
        _ = Task.Run(async () =>
        {
            var there = paths.Where(RepositoryFiles.IsRoot).ToList();
            Post(() => Opened<RepositoryPopup>()?.ShowMissing(paths.Except(there).ToHashSet()));
            if (git != null)
            {
                await RepositoryState.ReadAllAsync(git, there, (path, state) => Post(() => ShowState(path, state)), closed);
            }
        });
    }
}