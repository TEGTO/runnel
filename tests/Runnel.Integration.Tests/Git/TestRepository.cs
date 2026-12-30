using Runnel.Git;
using Runnel.Tests.Shared;
using System.Text;

namespace Runnel.Integration.Tests.Git;

internal sealed class TestRepository : IDisposable
{
    private readonly TempFolder _folder = new();

    public TestRepository()
    {
        Root = Path.Combine(_folder.Path, "repo");
        _ = Directory.CreateDirectory(Root);
        _ = Git("init", "-q", "-b", "main");
        _ = Git("config", "core.autocrlf", "false");
    }

    public string Root { get; }

    public RepositoryReader Reader => new(new GitRunner(GitExecutable.Find()!), Root);

    public string Git(params string[] arguments) => GitCommand.Run(Root, null, arguments);

    // What `git fast-import` reads: many commits at once.
    public void Import(string commits) => _ = GitCommand.Run(Root, input => input.Write(Encoding.UTF8.GetBytes(commits)), "fast-import", "--quiet");

    public void Write(string path, string content) => Write(path, Encoding.UTF8.GetBytes(content));

    public void Write(string path, byte[] content)
    {
        var full = Path.Combine(Root, path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    public void Commit()
    {
        _ = Git("add", "-A");
        _ = Git("commit", "-q", "-m", "x");
    }

    // A second repository that this one pushes to and fetches from.
    public string AddRemote()
    {
        var remote = Path.Combine(_folder.Path, "remote.git");
        _ = Git("init", "-q", "--bare", "-b", "main", remote);
        _ = Git("remote", "add", "origin", remote);
        return remote;
    }

    // As somebody else would do it.
    public void CommitOnRemote(string branch, string path, string content)
    {
        var other = Path.Combine(_folder.Path, $"other {Guid.NewGuid():N}");
        _ = Git("clone", "-q", "-b", branch, Path.Combine(_folder.Path, "remote.git"), other);
        File.WriteAllText(Path.Combine(other, path), content);
        _ = GitCommand.Run(other, null, "add", "-A");
        _ = GitCommand.Run(other, null, "commit", "-q", "-m", "from somebody else");
        _ = GitCommand.Run(other, null, "push", "-q", "origin", branch);
    }

    // Git makes its objects read-only, and Windows doesn't delete those.
    public void Dispose()
    {
        foreach (var file in new DirectoryInfo(_folder.Path).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        _folder.Dispose();
    }
}