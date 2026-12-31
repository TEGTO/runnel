using Runnel.Git;

namespace Runnel.Integration.Tests.Git;

public sealed class WorktreeWriterTests
{
    private TestRepository _repository = null!;
    private GitRunner _git = null!;
    private WorktreeWriter _writer = null!;

    private string Folder => Path.Combine(Path.GetDirectoryName(_repository.Root)!, "second one");

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _git = new GitRunner(GitExecutable.Find()!);
        _writer = new BranchWriter(_git, _repository.Root, _ => { }).Worktrees;
        _repository.Write("a.txt", "a\n");
        _repository.Commit();
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Add_NewBranch_IsListedFromBothFolders()
    {
        await _writer.AddAsync(Folder, "topic", null);

        var here = await ReadAsync(_repository.Root);
        var there = await ReadAsync(Folder);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(here.Select(w => (w.Name, w.Branch, w.IsMain, w.IsMissing)), Is.EqualTo([("repo", "main", true, false), ("second one", "topic", false, false)]));
            Assert.That(there, Is.EqualTo(here));
            Assert.That(here[1].IsAt(Folder), Is.True);
        }
    }

    [Test]
    public async Task Add_BranchOfTheRemote_FollowsIt()
    {
        _ = _repository.AddRemote();
        _ = _repository.Git("push", "-q", "origin", "main:feature/x");
        var branches = await new BranchReader(_git, _repository.Root).ReadAsync("main", CancellationToken.None);

        await _writer.AddAsync(Folder, "feature/x", branches.All.Single(b => b.Name == "origin/feature/x"));

        Assert.That(_repository.Git("rev-parse", "--abbrev-ref", "feature/x@{upstream}").Trim(), Is.EqualTo("origin/feature/x"));
    }

    [Test]
    public async Task Remove_WithChanges_NeedsForce()
    {
        await _writer.AddAsync(Folder, "topic", null);
        await File.WriteAllTextAsync(Path.Combine(Folder, "new.txt"), "x");

        await Assert.ThatAsync(async () => await _writer.RemoveAsync(Folder, isForced: false), Throws.TypeOf<GitException>());
        var isKept = Directory.Exists(Folder);
        await _writer.RemoveAsync(Folder, isForced: true);

        Assert.That((isKept, Directory.Exists(Folder), (await ReadAsync(_repository.Root)).Count), Is.EqualTo((true, false, 1)));
    }

    [Test]
    public async Task Remove_FolderIsGone_ForgetsIt()
    {
        await _writer.AddAsync(Folder, "topic", null);
        Directory.Delete(Folder, recursive: true);
        var isMissing = (await ReadAsync(_repository.Root))[1].IsMissing;

        await _writer.RemoveAsync(Folder, isForced: false);

        Assert.That((isMissing, (await ReadAsync(_repository.Root)).Count), Is.EqualTo((true, 1)));
    }

    [Test]
    public async Task ReadAll_InTheMiddleOfARebase_StillKnowsTheBranch()
    {
        _repository.Write("a.txt", "main\n");
        _repository.Commit();
        _ = _repository.Git("worktree", "add", "-q", "-b", "topic", Folder, "HEAD~1");
        await File.WriteAllTextAsync(Path.Combine(Folder, "a.txt"), "topic\n");
        _ = _repository.Git("-C", Folder, "commit", "-qam", "x");
        _ = await _git.RunAsync(Folder, ["rebase", "main"], 1 << 20, CancellationToken.None);

        Assert.That((await ReadAsync(_repository.Root))[1].Branch, Is.EqualTo("topic"));
    }

    private async Task<IReadOnlyList<Worktree>> ReadAsync(string root) => (await new BranchReader(_git, root).ReadAsync(null, CancellationToken.None)).Worktrees;
}