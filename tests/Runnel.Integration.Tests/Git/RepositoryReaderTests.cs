using Runnel.Diff;
using Runnel.Git;
using Runnel.Repositories;

namespace Runnel.Integration.Tests.Git;

public sealed class RepositoryReaderTests
{
    private TestRepository _repository = null!;

    [SetUp]
    public void SetUp() => _repository = new TestRepository();

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task ReadStatus_EveryKindOfChange_IsFound()
    {
        _repository.Write("gone.txt", "gone");
        _repository.Write("old name.txt", "a long enough text to be recognised");
        _repository.Write("changed.txt", "1");
        _repository.Commit();
        File.Delete(Path.Combine(_repository.Root, "gone.txt"));
        _ = _repository.Git("mv", "old name.txt", "нова назва.txt");
        _repository.Write("changed.txt", "2");
        _repository.Write("folder/-new [1].txt", "new");

        var status = await _repository.Reader.ReadStatusAsync(default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(status.Branch, Is.EqualTo("main"));
            Assert.That(status.Head, Has.Length.EqualTo(40));
            Assert.That(status.Files, Is.EqualTo(
            [
                new ChangedFile("changed.txt", ChangeKind.Modified),
                new ChangedFile("folder/-new [1].txt", ChangeKind.New, IsTracked: false),
                new ChangedFile("gone.txt", ChangeKind.Deleted),
                new ChangedFile("нова назва.txt", ChangeKind.Renamed, OldPath: "old name.txt"),
            ]));
        }
    }

    [Test]
    public async Task ReadStatus_Conflict_IsConflicted()
    {
        _repository.Write("a.txt", "0");
        _repository.Commit();
        _ = _repository.Git("switch", "-q", "-c", "other");
        _repository.Write("a.txt", "1");
        _repository.Commit();
        _ = _repository.Git("switch", "-q", "main");
        _repository.Write("a.txt", "2");
        _repository.Commit();
        Assert.That(() => _repository.Git("merge", "-q", "other"), Throws.InvalidOperationException);

        var status = await _repository.Reader.ReadStatusAsync(default);

        Assert.That(status.Files, Is.EqualTo([new ChangedFile("a.txt", ChangeKind.Conflicted, Sides: "UU")]));
    }

    [Test]
    public async Task ReadStatus_WhileAnotherProgramHoldsTheIndex_Works()
    {
        _repository.Write("a.txt", "0");
        _repository.Commit();
        _repository.Write(".git/index.lock", string.Empty);

        Assert.That((await _repository.Reader.ReadStatusAsync(default)).Files, Is.Empty);
    }

    [Test]
    public void ReadStatus_BrokenRepository_SaysWhatGitSays()
    {
        _repository.Write(".git/HEAD", "nonsense");

        Assert.That(async () => await _repository.Reader.ReadStatusAsync(default), Throws.TypeOf<GitException>().With.Message.Contains("not a git repository"));
    }

    [Test]
    public async Task ReadDiff_StagedAndUnstagedChange_ShowsBothAgainstTheLastCommit()
    {
        _repository.Write("a [1].txt", "one\ntwo\n");
        _repository.Write("a 1.txt", "decoy\n");
        _repository.Commit();
        _repository.Write("a [1].txt", "ONE\ntwo\n");
        _ = _repository.Git("add", "-A");
        _repository.Write("a [1].txt", "ONE\nTWO\n");
        _repository.Write("a 1.txt", "changed decoy\n");

        Assert.That(await DiffOf("a [1].txt"), Is.EqualTo(["-one", "-two", "+ONE", "+TWO"]));
    }

    [Test]
    public async Task ReadDiff_StagedBeforeTheFirstCommit_IsAllNew()
    {
        _repository.Write("a.txt", "one\n");
        _ = _repository.Git("add", "-A");

        Assert.That(await DiffOf("a.txt"), Is.EqualTo(["+one"]));
    }

    [Test]
    public async Task ReadDiff_RenamedAndChanged_ShowsOnlyTheChange()
    {
        _repository.Write("old.txt", string.Concat(Enumerable.Range(0, 20).Select(i => $"line {i}\n")));
        _repository.Commit();
        _ = _repository.Git("mv", "old.txt", "new.txt");
        await File.AppendAllTextAsync(Path.Combine(_repository.Root, "new.txt"), "added\n");

        Assert.That(await DiffOf("new.txt"), Is.EqualTo(["+added"]));
    }

    [Test]
    public async Task ReadDiff_DiffSettingsOfTheUser_DoNotChangeTheResult()
    {
        _repository.Write("a.txt", "one\n");
        _repository.Commit();
        foreach (var (name, value) in new[] { ("diff.noprefix", "true"), ("color.ui", "always"), ("diff.external", "nothing-there"), ("diff.mnemonicPrefix", "true") })
        {
            _ = _repository.Git("config", name, value);
        }

        _repository.Write("a.txt", "two\n");

        Assert.That(await DiffOf("a.txt"), Is.EqualTo(["-one", "+two"]));
    }

    [Test]
    public async Task ReadDiff_NewFile_IsReadFromTheFolder()
    {
        _repository.Write("a.txt", "один\nдва");

        Assert.That(await DiffOf("a.txt"), Is.EqualTo(["+один", "+два"]));
    }

    [Test]
    public async Task ReadDiff_WithoutLines_SaysWhy()
    {
        _repository.Write("large.txt", new byte[RepositoryReader.MaxDiffBytes + 1]);
        _repository.Write("binary.dat", [1, 0, 2]);
        _repository.Write("inner/.git/HEAD", "ref: refs/heads/main\n");
        _ = Directory.CreateDirectory(Path.Combine(_repository.Root, "own"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await NoteOf("large.txt"), Does.Contain("too large"));
            Assert.That(await NoteOf("binary.dat"), Does.Contain("binary"));
            Assert.That(await NoteOf("own/"), Does.Contain("repository of its own"));
            Assert.That(await NoteOf("missing.txt"), Does.Contain("no longer there"));
        }
    }

    [Test]
    public async Task ReadDiff_LargeChangeOfAKnownFile_StopsGitAndSaysSo()
    {
        _repository.Write("large.txt", "x\n");
        _repository.Commit();
        _repository.Write("large.txt", string.Concat(Enumerable.Repeat("some line\n", RepositoryReader.MaxDiffBytes / 10)));

        var diff = await _repository.Reader.ReadDiffAsync(new ChangedFile("large.txt", ChangeKind.Modified), "HEAD", default);

        Assert.That(diff.Note, Does.Contain("too large"));
    }

    [Test]
    public void FindRoot_FolderInside_FindsTheRepository()
    {
        _repository.Write("a/b/c.txt", "x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RepositoryFiles.FindRoot(Path.Combine(_repository.Root, "a", "b")), Is.EqualTo(_repository.Root));
            Assert.That(RepositoryFiles.FindRoot(Path.GetPathRoot(_repository.Root)!), Is.Null);
        }
    }

    private async Task<string[]> DiffOf(string path)
    {
        var status = await _repository.Reader.ReadStatusAsync(default);
        var diff = await _repository.Reader.ReadDiffAsync(status.Files.Single(f => f.Path == path), status.Head, default);
        return [.. diff.Lines.Where(l => l.Kind is DiffLineKind.Added or DiffLineKind.Deleted).Select(l => (l.Kind == DiffLineKind.Added ? "+" : "-") + diff.TextOf(l).ToString())];
    }

    private async Task<string?> NoteOf(string path) => (await _repository.Reader.ReadDiffAsync(new ChangedFile(path, ChangeKind.New, IsTracked: false), null, default)).Note;
}