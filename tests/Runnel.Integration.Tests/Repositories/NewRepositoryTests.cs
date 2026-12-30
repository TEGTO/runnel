using Runnel.Git;
using Runnel.Integration.Tests.Git;
using Runnel.Repositories;

namespace Runnel.Integration.Tests.Repositories;

public sealed class NewRepositoryTests
{
    private readonly GitRunner _git = new(GitExecutable.Find()!);
    private TestRepository _outer = null!;
    private string _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _outer = new TestRepository();
        _folder = Path.Combine(_outer.Root, "new one");
    }

    [TearDown]
    public void TearDown() => _outer.Dispose();

    [Test]
    public async Task Create_WithoutReadme_CommitsOnlyTheAttributesOnMain()
    {
        await NewRepository.CreateAsync(_git, _folder, "What it is", hasReadme: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RepositoryFiles.IsRoot(_folder), Is.True);
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_folder, ".git", "HEAD")), Is.EqualTo("ref: refs/heads/main\n"));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_folder, ".git", "description")), Is.EqualTo("What it is"));
            Assert.That((await _git.RunAsync(_folder, ["show", "--name-only", "--format=%s"], 1024, default)).Text, Is.EqualTo("Initial commit\n\n.gitattributes\n"));
        }
    }

    [Test]
    public async Task Create_WithReadme_CommitsIt()
    {
        await NewRepository.CreateAsync(_git, _folder, "What it is", hasReadme: true);

        var show = await _git.RunAsync(_folder, ["show", "--format=%s", "HEAD:README.md"], 1024, default);

        Assert.That(show.Text, Is.EqualTo("# new one\nWhat it is\n"));
    }

    [Test]
    public async Task Create_FolderHasAReadmeAlready_KeepsIt()
    {
        _ = Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(Path.Combine(_folder, "README.md"), "mine");

        await NewRepository.CreateAsync(_git, _folder, string.Empty, hasReadme: true);

        Assert.That(await File.ReadAllTextAsync(Path.Combine(_folder, "README.md")), Is.EqualTo("mine"));
    }

    [Test]
    public void Create_GitRefuses_SaysWhatGitSays()
    {
        _ = Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, ".git"), "nonsense");

        Assert.That(() => NewRepository.CreateAsync(_git, _folder, string.Empty, hasReadme: false), Throws.InstanceOf<GitException>().With.Message.Contains(".git"));
    }
}