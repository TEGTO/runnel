using Runnel.Diff;
using System.Collections.Concurrent;

namespace Runnel.Git;

internal abstract record RepositoryEvent;

internal sealed record StatusRead(RepositoryStatus Status) : RepositoryEvent;

// Follows StatusRead when it is another one than before.
internal sealed record LastCommitRead(LastCommit Commit) : RepositoryEvent;

internal sealed record DiffRead(ChangedFile File, FileDiff Diff) : RepositoryEvent;

internal sealed record ReadFailed(string Reason) : RepositoryEvent;

// One open repository. The window asks and collects the answers later; it never waits.
internal sealed class RepositoryWorker(RepositoryReader reader) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly ConcurrentQueue<RepositoryEvent> _finished = [];
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _diff;
    private (ChangedFile File, string? Head)? _wanted;
    private bool _isReadingDiff;
    private Task _statusWork = Task.CompletedTask;
    private Task _diffWork = Task.CompletedTask;

    // After Dispose: ends once no Git of this repository is running any more.
    public Task Stopped => Task.WhenAll(_statusWork, _diffWork);
    private Action? _notify;
    // What the last commit was read for. Pushing it changes the second part.
    private (string? Head, string? Upstream, int Ahead) _commitOf;
    private bool _isReading;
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

    // Answers with DiffRead. Only the last one asked for is read to the end. One at a time: going through the files quickly would otherwise
    // start a Git for each of them, and that load slows down the window.
    public void ReadDiff(ChangedFile file, string? head)
    {
        lock (_gate)
        {
            _wanted = (file, head);
            _diff?.Cancel();
            if (_isReadingDiff)
            {
                return;
            }

            _isReadingDiff = true;
        }

        var closing = _closing.Token;
        _diffWork = Start(() => ReadDiffsAsync(closing));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _notify = null;
        }

        _closing.Cancel();
        _closing.Dispose();
    }

    private async Task ReadDiffsAsync(CancellationToken closing)
    {
        while (true)
        {
            using var current = CancellationTokenSource.CreateLinkedTokenSource(closing);
            ChangedFile file;
            string? head;
            lock (_gate)
            {
                if (_wanted == null)
                {
                    (_diff, _isReadingDiff) = (null, false);
                    return;
                }

                (file, head) = _wanted.Value;
                (_wanted, _diff) = (null, current);
            }

            try
            {
                Finish(new DiffRead(file, await reader.ReadDiffAsync(file, head, current.Token)));
            }
            catch (GitException ex)
            {
                Finish(new ReadFailed(ex.Message));
            }
            catch (OperationCanceledException) when (!closing.IsCancellationRequested)
            {
                // Another one is wanted by now.
            }
            finally
            {
                lock (_gate)
                {
                    _diff = null;
                }
            }
        }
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
                status = await reader.ReadStatusAsync(cancel);
                answer = new StatusRead(status);
            }
            catch (GitException ex)
            {
                answer = new ReadFailed(ex.Message);
            }

            lock (_gate)
            {
                again = _readAgain;
                (_isReading, _readAgain) = (again, false);
            }

            Finish(answer);
            await ReadLastCommitAsync(status, cancel);
        }
        while (again);
    }

    private async Task ReadLastCommitAsync(RepositoryStatus? status, CancellationToken cancel)
    {
        if (status is not { Head: not null } || (status.Head, status.Upstream, status.Ahead) == _commitOf)
        {
            return;
        }

        _commitOf = (status.Head, status.Upstream, status.Ahead);
        Finish(new LastCommitRead(await reader.ReadLastCommitAsync(cancel)));
    }

    private Task Start(Func<Task> work) => Task.Run(async () =>
    {
        try
        {
            await work();
        }
        catch (GitException ex)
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