using Runnel.Diff;
using Runnel.People;
using System.Collections.Concurrent;

namespace Runnel.Git;

internal abstract record RepositoryEvent;

internal sealed record StatusRead(RepositoryStatus Status) : RepositoryEvent;

// Follows StatusRead when it is another one than before.
internal sealed record LastCommitRead(LastCommit Commit) : RepositoryEvent;

// Who commits here. Once, as soon as Git knows it.
internal sealed record IdentityRead(Person Author) : RepositoryEvent;

// Follows every StatusRead. Conflicts are those of the files in it.
internal sealed record BranchesRead(BranchList Branches, IReadOnlyList<Conflict> Conflicts) : RepositoryEvent;

// A part of what was asked for, in order. Unpushed comes with the last part, and whether there is more after it.
internal sealed record HistoryRead(HistoryRequest Request, IReadOnlyList<Commit> Commits, bool IsLast = false, bool HasMore = false, HashSet<string>? Unpushed = null) : RepositoryEvent;

internal sealed record CommitRead(Commit Oldest, Commit Newest, CommitChanges Changes) : RepositoryEvent;

internal sealed record StashRead(string Commit, CommitChanges Changes) : RepositoryEvent;

// To is null for the changes in the folder.
internal sealed record DiffRead(ChangedFile File, FileDiff Diff, string? To = null) : RepositoryEvent;

// Follows the DiffRead with that diff when there is more to know about the file.
internal sealed record ContentsRead(FileDiff Diff, FileContents Contents) : RepositoryEvent;

internal sealed record ReadFailed(string Reason) : RepositoryEvent;

// One open repository. The window asks and collects the answers later; it never waits.
internal sealed class RepositoryWorker : IDisposable
{
    private sealed record DiffRequest(ChangedFile File, string? From, string? To, bool HidesWhitespace, bool IsForced);

    private sealed record ChangesRequest(Commit Oldest, Commit Newest);

    private readonly GitRunner _git;
    private readonly string _root;
    private readonly RepositoryReader _reader;
    private readonly HistoryReader _history;
    private readonly Lock _gate = new();
    private readonly ConcurrentQueue<RepositoryEvent> _finished = [];
    private readonly CancellationTokenSource _closing = new();
    private readonly Latest<DiffRequest> _diffs;
    // Of commits. Both kinds are asked for at the same time when something has changed.
    private readonly Latest<DiffRequest> _oldDiffs;
    private readonly Latest<HistoryRequest> _histories;
    private readonly Latest<ChangesRequest> _changes;
    private readonly Latest<string> _stashes;
    private Task _statusWork = Task.CompletedTask;

    public RepositoryWorker(GitRunner git, string root)
    {
        (_git, _root, _reader, _history) = (git, root, new RepositoryReader(git, root), new HistoryReader(git, root));
        var readDiff = Reporting<DiffRequest>(async (r, cancel) =>
        {
            var diff = await _reader.ReadDiffAsync(r.File, r.From, cancel, r.To, r.HidesWhitespace, r.IsForced);
            Finish(new DiffRead(r.File, diff, r.To));
            if (await _reader.ReadContentsAsync(r.File, diff, r.From, cancel, r.To) is { } contents)
            {
                Finish(new ContentsRead(diff, contents));
            }
        });
        _diffs = new Latest<DiffRequest>(readDiff, _closing.Token);
        _oldDiffs = new Latest<DiffRequest>(readDiff, _closing.Token);
        _histories = new Latest<HistoryRequest>(Reporting<HistoryRequest>(ReadHistoryAsync), _closing.Token);
        _changes = new Latest<ChangesRequest>(Reporting<ChangesRequest>(async (r, cancel) => Finish(new CommitRead(r.Oldest, r.Newest, await _history.ReadChangesAsync(r.Oldest, r.Newest, cancel)))), _closing.Token);
        _stashes = new Latest<string>(Reporting<string>(async (commit, cancel) => Finish(new StashRead(commit, await _history.ReadStashAsync(commit, cancel)))), _closing.Token);
    }

    // After Dispose: ends once no Git of this repository is running any more.
    public Task Stopped => Task.WhenAll(_statusWork, _diffs.Running, _oldDiffs.Running, _histories.Running, _changes.Running, _stashes.Running);
    private Action? _notify;
    // What the last commit was read for. Pushing it changes the second part.
    private (string? Head, string? Upstream, int Ahead) _commitOf;
    private bool _isReading;
    private bool _hasIdentity;
    private bool _readAgain;

    // Called on another thread whenever something is ready to collect, and at once if something already is.
    public void NotifyWith(Action notify)
    {
        lock (_gate)
        {
            _notify = notify;
        }

        if (!_finished.IsEmpty)
        {
            notify();
        }
    }

    public RepositoryEvent? Collect() => _finished.TryDequeue(out var finished) ? finished : null;

    // Answers with StatusRead. Asked again while it is reading, it reads once more afterwards.
    public void Refresh()
    {
        lock (_gate)
        {
            if (_isReading)
            {
                _readAgain = true;
                return;
            }

            _isReading = true;
        }

        var cancel = _closing.Token;
        _statusWork = Start(() => ReadStatusAsync(cancel));
    }

    // Each answers with its own event, and only the last one asked for is read to the end.
    public void ReadDiff(ChangedFile file, string? from, string? to = null, bool hidesWhitespace = false, bool isForced = false) =>
        (to == null ? _diffs : _oldDiffs).Ask(new DiffRequest(file, from, to, hidesWhitespace, isForced));

    // After the name was changed. Read with the next Refresh.
    public void ForgetIdentity() => _hasIdentity = false;

    public void ReadHistory(HistoryRequest request) => _histories.Ask(request);

    public void ReadChanges(Commit oldest, Commit newest) => _changes.Ask(new ChangesRequest(oldest, newest));

    public void ReadStash(string commit) => _stashes.Ask(commit);

    public void Dispose()
    {
        lock (_gate)
        {
            _notify = null;
        }

        _closing.Cancel();
        _closing.Dispose();
    }

    private Func<T, CancellationToken, Task> Reporting<T>(Func<T, CancellationToken, Task> read) => async (request, cancel) =>
    {
        try
        {
            await read(request, cancel);
        }
        catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
        {
            Finish(new ReadFailed(ex.Message));
        }
    };

    private async Task ReadHistoryAsync(HistoryRequest request, CancellationToken cancel)
    {
        // First: these are waited for, and starting the other Git takes a while.
        var reading = _history.ReadAsync(request, part => Finish(new HistoryRead(request, part)), cancel);
        var unpushed = _history.ReadUnpushedAsync(request.IsAllBranches, cancel);
        var isEnd = await reading;
        Finish(new HistoryRead(request, [], IsLast: true, HasMore: !isEnd, await unpushed));
    }

    private async Task ReadStatusAsync(CancellationToken cancel)
    {
        bool again;
        do
        {
            RepositoryEvent answer;
            RepositoryStatus? status = null;
            try
            {
                status = await _reader.ReadStatusAsync(cancel);
                answer = new StatusRead(status);
            }
            catch (GitException ex)
            {
                answer = new ReadFailed(ex.Message);
            }

            Finish(answer);
            try
            {
                await Task.WhenAll(ReadLastCommitAsync(status, cancel), ReadBranchesAsync(status, cancel), status == null ? Task.CompletedTask : ReadIdentityAsync(cancel));
            }
            catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
            {
                Finish(new ReadFailed(ex.Message));
            }
            finally
            {
                // Not before the branches are read: those of two rounds could arrive in the wrong order.
                lock (_gate)
                {
                    again = _readAgain;
                    (_isReading, _readAgain) = (again, false);
                }
            }
        }
        while (again);
    }

    private async Task ReadBranchesAsync(RepositoryStatus? status, CancellationToken cancel)
    {
        if (status != null)
        {
            var conflicts = Conflict.ReadAllAsync(_git, _root, status.Files, cancel);
            Finish(new BranchesRead(await new BranchReader(_git, _root).ReadAsync(status.Branch, cancel), await conflicts));
        }
    }

    private async Task ReadIdentityAsync(CancellationToken cancel)
    {
        if (!_hasIdentity && await _reader.ReadIdentityAsync(cancel) is { } author)
        {
            _hasIdentity = true;
            Finish(new IdentityRead(author));
        }
    }

    private async Task ReadLastCommitAsync(RepositoryStatus? status, CancellationToken cancel)
    {
        if (status is not { Head: not null } || (status.Head, status.Upstream, status.Ahead) == _commitOf)
        {
            return;
        }

        _commitOf = (status.Head, status.Upstream, status.Ahead);
        Finish(new LastCommitRead(await _reader.ReadLastCommitAsync(cancel)));
    }

    private Task Start(Func<Task> work) => Task.Run(async () =>
    {
        try
        {
            await work();
        }
        catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
        {
            Finish(new ReadFailed(ex.Message));
        }
        catch (OperationCanceledException)
        {
            // Nobody waits for it any more.
        }
    });

    private void Finish(RepositoryEvent finished)
    {
        _finished.Enqueue(finished);
        Action? notify;
        lock (_gate)
        {
            notify = _notify;
        }

        notify?.Invoke();
    }
}