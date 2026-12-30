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

    // Git makes its objects read-only, and Windows doesn't delete those.
    public void Dispose()
    {
        foreach (var file in new DirectoryInfo(Root).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        _folder.Dispose();
    }
}