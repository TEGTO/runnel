using Runnel.Git;

namespace Runnel.Integration.Tests.Git;

public sealed class StashWriterTests
{
    private TestRepository _repository = null!;
    private GitRunner _git = null!;
    private BranchWriter _branches = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _git = new GitRunner(GitExecutable.Find()!);
        _branches = new BranchWriter(_git, _repository.Root, _ => { });
        _repository.Write("a.txt", "a\n");
        _repository.Write("b [1].txt", "b\n");
        _repository.Commit();
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Create_SomeFiles_LeavesTheOthers()
    {
        _repository.Write("a.txt", "changed\n");
        _repository.Write("b [1].txt", "changed\n");
        _repository.Write("new.txt", "new\n");
        _ = _repository.Git("add", "a.txt");
        var files = (await _repository.Reader.ReadStatusAsync(CancellationToken.None)).Files.Where(f => f.Path != "a.txt").ToList();

        await _branches.Stashes.CreateAsync("main", "half of it", files);

        var stash = (await StashesAsync()).Single();
        Assert.That((stash.Branch, stash.Name, _repository.Git("status", "--porcelain")), Is.EqualTo(("main", "half of it", " M a.txt\n")));
    }

    [Test]
    public async Task Create_Everything_LeavesNothingBehind()
    {
        _repository.Write("a.txt", "changed\n");
        _repository.Write("folder/new [1].txt", "new\n");

        await _branches.Stashes.CreateAsync("main", null, null);

        Assert.That(_repository.Git("status", "--porcelain"), Is.Empty);
    }

    [Test]
    public async Task Create_DeletedAndMovedFile_AreInIt()
    {
        File.Delete(Path.Combine(_repository.Root, "a.txt"));
        _ = _repository.Git("mv", "b [1].txt", "c.txt");
        var files = (await _repository.Reader.ReadStatusAsync(CancellationToken.None)).Files;

        await _branches.Stashes.CreateAsync("main", null, files);
        var isClean = _repository.Git("status", "--porcelain").Length == 0;
        _ = await _branches.RestoreAsync((await StashesAsync()).Single().Commit);

        Assert.That((isClean, File.Exists(Path.Combine(_repository.Root, "a.txt")), File.Exists(Path.Combine(_repository.Root, "c.txt"))), Is.EqualTo((true, false, true)));
    }

    [Test]
    public async Task ReadStash_ChangedAndNewFiles_AreListed()
    {
        _repository.Write("a.txt", "changed\n");
        _repository.Write("new.txt", "1\n2\n");
        await _branches.Stashes.CreateAsync("main", null, null);

        var changes = await new HistoryReader(_git, _repository.Root).ReadStashAsync((await StashesAsync()).Single().Commit, CancellationToken.None);
        var (from, to) = changes.SidesOf(changes.Files[1]);
        var diff = await _repository.Reader.ReadDiffAsync(changes.Files[1], from, CancellationToken.None, to);

        Assert.That((string.Join(" ", changes.Files.Select(f => f.Path)), changes.Added, changes.Deleted, diff.Lines.Count > 1), Is.EqualTo(("a.txt new.txt", 3, 1, true)));
    }

    [Test]
    public async Task Apply_KeepsTheStash()
    {
        _repository.Write("a.txt", "changed\n");
        await _branches.Stashes.CreateAsync("main", null, null);
        var commit = (await StashesAsync()).Single().Commit;

        _ = await _branches.Stashes.ApplyAsync(commit);

        Assert.That((await File.ReadAllTextAsync(Path.Combine(_repository.Root, "a.txt")), (await StashesAsync()).Single().Commit), Is.EqualTo(("changed\n", commit)));
    }

    [Test]
    public async Task Rename_OlderOfTwo_KeepsItsPlaceAndItsChanges()
    {
        _repository.Write("a.txt", "older\n");
        _ = _repository.Git("stash", "push", "-q", "-m", "older");
        await Task.Delay(1100);
        _repository.Write("a.txt", "newer\n");
        await _branches.Stashes.CreateAsync("main", "newer", null);

        await _branches.Stashes.RenameAsync((await StashesAsync())[1], "Ünamed");
        var stashes = await StashesAsync();
        _ = await _branches.RestoreAsync(stashes[1].Commit);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stashes.Select(s => s.Name), Is.EqualTo(["newer", "Ünamed"]));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_repository.Root, "a.txt")), Is.EqualTo("older\n"));
        }
    }

    private async Task<IReadOnlyList<Stash>> StashesAsync() => (await new BranchReader(_git, _repository.Root).ReadAsync("main", CancellationToken.None)).Stashes;
}