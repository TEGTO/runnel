using Runnel.Diff;
using System.Collections.Concurrent;

namespace Runnel.Git;

internal abstract record RepositoryEvent;

internal sealed record StatusRead(RepositoryStatus Status) : RepositoryEvent;

internal sealed record DiffRead(ChangedFile File, FileDiff Diff) : RepositoryEvent;

internal sealed record ReadFailed(string Reason) : RepositoryEvent;

// One open repository. The window asks and collects the answers later; it never waits.
internal sealed class RepositoryWorker(RepositoryReader reader) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly ConcurrentQueue<RepositoryEvent> _finished = [];
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _diff;
    private Action? _notify;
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
        Start(() => ReadStatusAsync(cancel), cancel);
    }

    // Answers with DiffRead. Only the last one asked for is read to the end.
    public void ReadDiff(ChangedFile file, string? head)
    {
        _diff?.Cancel();
        _diff?.Dispose();
        _diff = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        var cancel = _diff.Token;
        Start(async () => Finish(new DiffRead(file, await reader.ReadDiffAsync(file, head, cancel))), cancel);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _notify = null;
        }

        _closing.Cancel();
        _diff?.Dispose();
        _closing.Dispose();
    }

    private async Task ReadStatusAsync(CancellationToken cancel)
    {
        bool again;
        do
        {
            RepositoryEvent answer;
            try
            {
                answer = new StatusRead(await reader.ReadStatusAsync(cancel));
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
        }
        while (again);
    }
    private void Start(Func<Task> work, CancellationToken cancel) => _ = Task.Run(async () =>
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
    }, cancel);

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