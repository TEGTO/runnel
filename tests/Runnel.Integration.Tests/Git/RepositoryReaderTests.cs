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
        _repository.Write("large.txt", new byte[RepositoryReader.AskBytes + 1]);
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
        _repository.Write("large.txt", string.Concat(Enumerable.Repeat("some line\n", RepositoryReader.AskBytes / 10)));

        var diff = await _repository.Reader.ReadDiffAsync(new ChangedFile("large.txt", ChangeKind.Modified), "HEAD", default);

        Assert.That(diff.Note, Does.Contain("too large"));
    }

    [Test]
    public async Task ReadDiff_LargeOne_IsShownWhenAskedFor()
    {
        _repository.Write("large.txt", string.Concat(Enumerable.Repeat("some line\n", RepositoryReader.AskBytes / 10 + 1)));
        var file = new ChangedFile("large.txt", ChangeKind.New, IsTracked: false);

        var held = await _repository.Reader.ReadDiffAsync(file, null, default);
        var shown = await _repository.Reader.ReadDiffAsync(file, null, default, isForced: true);

        Assert.That((held.IsHeldBack, shown.IsHeldBack, shown.Lines.Count), Is.EqualTo((true, false, (RepositoryReader.AskBytes / 10) + 2)));
    }

    [Test]
    public async Task ReadDiff_WhitespaceHidden_HasOnlyTheOtherChanges()
    {
        _repository.Write("only.txt", "a\nb\n");
        _repository.Write("both.txt", "a\nb\n");
        _repository.Commit();
        _repository.Write("only.txt", "  a\nb\n");
        _repository.Write("both.txt", "  a\nc\n");

        var only = await _repository.Reader.ReadDiffAsync(new ChangedFile("only.txt", ChangeKind.Modified), "HEAD", default, hidesWhitespace: true);
        var both = await _repository.Reader.ReadDiffAsync(new ChangedFile("both.txt", ChangeKind.Modified), "HEAD", default, hidesWhitespace: true);

        Assert.That((only.Note, both.Lines.Count(l => l.IsChange), both.HasChoice), Is.EqualTo(("Only whitespace changes found.", 2, false)));
    }

    [Test]
    public async Task ReadContents_ChangedAndNewText_HasBothVersions()
    {
        _repository.Write("old name.cs", "// ü\nclass A;\nclass B;\nclass C;\n");
        _repository.Commit();
        _ = _repository.Git("mv", "old name.cs", "a.cs");
        _repository.Write("a.cs", "// ü\nclass A;\nclass B;\nclass D;\n");
        _repository.Write("new.cs", "class E;");

        var renamed = await ContentsOf(new ChangedFile("a.cs", ChangeKind.Renamed, OldPath: "old name.cs"));
        var added = await ContentsOf(new ChangedFile("new.cs", ChangeKind.New, IsTracked: false));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((renamed!.Old!.Line(1).ToString(), renamed.Old.Line(4).ToString(), renamed.New!.Line(4).ToString()), Is.EqualTo(("// ü", "class C;", "class D;")));
            Assert.That(renamed.New.Tokens(4).ToArray(), Is.Not.Empty);
            Assert.That((added!.Old, added.New!.Count), Is.EqualTo(((Runnel.Syntax.CodeColors?)null, 1)));
        }
    }

    [Test]
    public async Task ReadContents_BinaryFiles_HaveTheirSizesAndPictures()
    {
        var red = Convert.FromBase64String(Native.PictureDecoderTests.Red);
        _repository.Write("data.bin", [1, 0, 2]);
        _repository.Write("a.png", red);
        _repository.Commit();
        _repository.Write("data.bin", [1, 0, 2, 3]);
        File.Delete(Path.Combine(_repository.Root, "a.png"));

        var data = await ContentsOf(new ChangedFile("data.bin", ChangeKind.Modified));
        var picture = await ContentsOf(new ChangedFile("a.png", ChangeKind.Deleted));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(data, Is.EqualTo(new FileContents { OldSize = 3, NewSize = 4 }));
            Assert.That((picture!.OldSize, picture.OldPicture != null, picture.NewPicture, picture.NewSize), Is.EqualTo(((long?)red.Length, true, (Runnel.Native.Picture?)null, (long?)null)));
        }
    }

    [Test]
    public async Task ReadContents_OfCommits_DoesNotLookIntoTheFolder()
    {
        _repository.Write("a.txt", "one\n");
        _repository.Commit();
        _repository.Write("a.txt", "two\n");
        _repository.Commit();
        _repository.Write("a.txt", "three\n");
        var file = new ChangedFile("a.txt", ChangeKind.Modified);
        var diff = await _repository.Reader.ReadDiffAsync(file, "HEAD~", default, "HEAD");

        var contents = await _repository.Reader.ReadContentsAsync(file, diff, "HEAD~", default, "HEAD");

        Assert.That((contents!.Old!.Line(1).ToString(), contents.New!.Line(1).ToString()), Is.EqualTo(("one", "two")));
    }

    [Test]
    public async Task ReadContents_LargeFile_HasNone()
    {
        _repository.Write("a.txt", new string('x', 2 << 20) + "\none\n");
        _repository.Commit();
        _repository.Write("a.txt", new string('x', 2 << 20) + "\ntwo\n");

        var contents = await ContentsOf(new ChangedFile("a.txt", ChangeKind.Modified));

        Assert.That((contents!.Old, contents.New), Is.EqualTo(((Runnel.Syntax.CodeColors?)null, (Runnel.Syntax.CodeColors?)null)));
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

    private async Task<FileContents?> ContentsOf(ChangedFile file) =>
        await _repository.Reader.ReadContentsAsync(file, await _repository.Reader.ReadDiffAsync(file, "HEAD", default), "HEAD", default);

    private async Task<string[]> DiffOf(string path)
    {
        var status = await _repository.Reader.ReadStatusAsync(default);
        var diff = await _repository.Reader.ReadDiffAsync(status.Files.Single(f => f.Path == path), status.Head, default);
        return [.. diff.Lines.Where(l => l.Kind is DiffLineKind.Added or DiffLineKind.Deleted).Select(l => (l.Kind == DiffLineKind.Added ? "+" : "-") + diff.TextOf(l).ToString())];
    }

    private async Task<string?> NoteOf(string path) => (await _repository.Reader.ReadDiffAsync(new ChangedFile(path, ChangeKind.New, IsTracked: false), null, default)).Note;
}