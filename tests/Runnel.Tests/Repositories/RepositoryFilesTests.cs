using Runnel.Repositories;
using Runnel.Tests.Shared;

namespace Runnel.Tests.Repositories;

public sealed class RepositoryFilesTests
{
    private TempFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void FindAll_NestedFolders_FindsRepositoriesButNotThoseInside()
    {
        _ = Make("a/.git");
        _ = Make("a/inner/.git");
        _ = Make("group/b/.git");
        _ = Make("group/node_modules/c/.git");
        _ = Make("1/2/3/4/5/6/.git");

        Assert.That(RepositoryFiles.FindAll(_folder.Path, default).Select(p => Path.GetRelativePath(_folder.Path, p)), Is.EquivalentTo(["a", @"group\b"]));
    }

    [Test]
    public void FindRoot_BareRepositoryInsideAnother_ReturnsNull()
    {
        _ = Make("a/.git");
        _ = Make("a/bare/objects");
        _ = Make("a/bare/refs");
        File.WriteAllText(Path.Combine(_folder.Path, "a", "bare", "HEAD"), "ref: refs/heads/main");

        Assert.That(RepositoryFiles.FindRoot(Path.Combine(_folder.Path, "a", "bare")), Is.Null);
    }

    [Test]
    public void FindRoot_FolderThatIsGoneInsideARepository_ReturnsNull()
    {
        _ = Make("a/.git");

        Assert.That(RepositoryFiles.FindRoot(Path.Combine(_folder.Path, "a", "gone")), Is.Null);
    }

    [Test]
    public void FindAll_Cancelled_Stops() =>
        Assert.That(() => RepositoryFiles.FindAll(_folder.Path, new CancellationToken(canceled: true)).ToList(), Throws.InstanceOf<OperationCanceledException>());

    [TestCase("[remote \"origin\"]\n\turl = https://h.example/a/b\n[remote \"x\"]\n\turl = https://h.example/c/d", "h.example/a")]
    [TestCase("[remote \"x\"]\n\turl = https://h.example/c/d", "h.example/c")]
    [TestCase("[remote \"x\"]\n\turl = https://h.example/c/d\n[remote \"y\"]\n\turl = https://h.example/e/f", null)]
    [TestCase("[core]\n\turl = https://h.example/c/d", null)]
    public void ReadRemote_Configuration_TakesOriginOrTheOnlyOne(string config, string? owner)
    {
        File.WriteAllText(Path.Combine(Make("a/.git"), "config"), config);

        Assert.That(RepositoryFiles.ReadRemote(Path.Combine(_folder.Path, "a"))?.Owner, Is.EqualTo(owner));
    }

    [Test]
    public void ReadRemote_Worktree_ReadsTheSharedConfiguration()
    {
        var shared = Make("main/.git");
        File.WriteAllText(Path.Combine(shared, "config"), "[remote \"origin\"]\n\turl = https://h.example/a/b");
        File.WriteAllText(Path.Combine(Make("main/.git/worktrees/w"), "commondir"), "../..\n");
        File.WriteAllText(Path.Combine(Make("w"), ".git"), $"gitdir: {shared.Replace('\\', '/')}/worktrees/w\n");

        Assert.That(RepositoryFiles.ReadRemote(Path.Combine(_folder.Path, "w"))?.Owner, Is.EqualTo("h.example/a"));
    }

    [Test]
    public void ReadRemote_NoOrDamagedRepository_ReturnsNull()
    {
        File.WriteAllText(Path.Combine(Make("damaged"), ".git"), "nonsense");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RepositoryFiles.ReadRemote(Path.Combine(_folder.Path, "damaged")), Is.Null);
            Assert.That(RepositoryFiles.ReadRemote(Path.Combine(_folder.Path, "nowhere")), Is.Null);
        }
    }

    private string Make(string folder) => Directory.CreateDirectory(Path.Combine(_folder.Path, folder)).FullName;
}