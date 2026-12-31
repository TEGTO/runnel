using Runnel.Git;

namespace Runnel.Repositories;

// What the list says about a repository. Branch is the beginning of a commit's hash while no branch is checked out, and null when nothing is known.
internal sealed record RepositoryState(string? Branch, int Changes, int Ahead, int Behind)
{
    // Each of them starts a process, and more at once would only wait for the disk.
    private const int AtOnce = 4;
    private const int ShortHash = 7;

    public static RepositoryState Of(RepositoryStatus status) => new(status.Branch ?? status.Head?[..ShortHash], status.Files.Count, status.Ahead, status.Behind);

    // From what is on disk: nothing is fetched. One that can't be read is left out.
    public static async Task ReadAllAsync(GitRunner git, IEnumerable<string> paths, Action<string, RepositoryState> report, CancellationToken cancel)
    {
        try
        {
            await Parallel.ForEachAsync(paths, new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = cancel }, async (path, stop) =>
            {
                try
                {
                    report(path, Of(await new RepositoryReader(git, path).ReadStatusAsync(stop)));
                }
                catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
                {
                    // Opening it says why.
                }
            });
        }
        catch (OperationCanceledException)
        {
            // The list was closed.
        }
    }
}