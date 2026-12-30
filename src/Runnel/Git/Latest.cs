namespace Runnel.Git;

// Runs one request at a time and only ever the last one asked for: a newer one stops the one that is running. Many Gits at once would slow down the window.
internal sealed class Latest<T>(Func<T, CancellationToken, Task> work, CancellationToken closing)
    where T : class
{
    private readonly Lock _gate = new();
    private T? _wanted;
    private CancellationTokenSource? _current;
    private bool _isRunning;

    // Ends when nothing is running any more.
    public Task Running { get; private set; } = Task.CompletedTask;

    public void Ask(T request)
    {
        lock (_gate)
        {
            _wanted = request;
            _current?.Cancel();
            if (!_isRunning)
            {
                _isRunning = true;
                Running = Task.Run(RunAsync, CancellationToken.None);
            }
        }
    }

    private async Task RunAsync()
    {
        while (true)
        {
            using var current = CancellationTokenSource.CreateLinkedTokenSource(closing);
            T request;
            lock (_gate)
            {
                if (_wanted == null || closing.IsCancellationRequested)
                {
                    (_current, _isRunning) = (null, false);
                    return;
                }

                request = _wanted;
                (_wanted, _current) = (null, current);
            }

            try
            {
                await work(request, current.Token);
            }
            catch (OperationCanceledException)
            {
                // Another one is wanted by now, or none.
            }
            finally
            {
                lock (_gate)
                {
                    _current = null;
                }
            }
        }
    }
}