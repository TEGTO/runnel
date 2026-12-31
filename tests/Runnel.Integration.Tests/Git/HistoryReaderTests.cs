using Runnel.Git;

namespace Runnel.Integration.Tests.Git;

public sealed class HistoryReaderTests
{
    private TestRepository _repository = null!;
    private HistoryReader _reader = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _reader = new HistoryReader(new GitRunner(GitExecutable.Find()!), _repository.Root);
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Read_TagsBranchesAndMerges_AreKnown()
    {
        Commit("first ünï", "a.txt");
        _ = _repository.Git("tag", "v1");
        _ = _repository.Git("tag", "-a", "v1.1", "-m", "annotated");
        _ = _repository.Git("switch", "-q", "-c", "side");
        Commit("side", "b.txt");
        _ = _repository.Git("switch", "-q", "main");
        _ = _repository.Git("merge", "-q", "--no-ff", "side", "-m", "joined");

        var (commits, isEnd) = await ReadAsync(new HistoryRequest(false, IsGraph: true, string.Empty, 0, 100));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((string.Join('|', commits.Select(c => c.Summary)), isEnd), Is.EqualTo(("joined|side|first ünï", true)));
            Assert.That((commits[0].IsMerge, commits[0].Branches.Single(), commits[1].Branches.Single(), string.Join(' ', commits[2].Tags.Order())), Is.EqualTo((true, "main", "side", "v1 v1.1")));
            Assert.That((commits[2].Author, commits[2].Address), Is.EqualTo(("Test", "test@example.com")));
        }
    }

    [Test]
    public async Task Read_InParts_ContinuesWhereTheLastOneEnded()
    {
        FillWith(250);

        var parts = new List<int>();
        var first = new List<Commit>();
        var isEnd = await _reader.ReadAsync(new HistoryRequest(false, false, string.Empty, 0, 200), p =>
        {
            parts.Add(p.Count);
            first.AddRange(p);
        }, default);
        var (rest, isRestEnd) = await ReadAsync(new HistoryRequest(false, false, string.Empty, 200, 200));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parts, Is.EqualTo([60, 140]));
            Assert.That((isEnd, isRestEnd, rest.Count), Is.EqualTo((false, true, 50)));
            Assert.That(first[^1].Parents[0], Is.EqualTo(rest[0].Hash));
        }
    }

    [TestCase("NEEDLE", "with a needle in its message")]
    [TestCase("release-", "tagged")]
    [TestCase("somebody@", "by somebody")]
    [TestCase("nothing like this", "")]
    public async Task Read_Search_LooksAtEverythingThatIsKnown(string search, string expected)
    {
        Commit("tagged", "a.txt");
        _ = _repository.Git("tag", "release-1");
        Commit("with a needle in its message\n\nThe needle is here too.", "b.txt");
        _repository.Write("c.txt", "c");
        _ = _repository.Git("add", "-A");
        _ = _repository.Git("commit", "-q", "-m", "by somebody", "--author", "Somebody <somebody@example.com>");

        var (commits, isEnd) = await ReadAsync(new HistoryRequest(false, false, search, 0, 100));

        Assert.That((string.Join('|', commits.Select(c => c.Summary)), isEnd), Is.EqualTo((expected, true)));
    }

    [Test]
    public async Task Read_TitleOverTwoLinesAndRemoteBranch_ReadTheSameInASearch()
    {
        _ = _repository.AddRemote();
        Commit("one\ntwo\n\nbody", "a.txt");
        _ = _repository.Git("push", "-q", "origin", "main", "main:only-there");
        _ = _repository.Git("fetch", "-q");

        var (all, _) = await ReadAsync(new HistoryRequest(true, true, string.Empty, 0, 10));
        var (found, _) = await ReadAsync(new HistoryRequest(true, true, "body", 0, 10));

        Assert.That((all[0].Summary, found[0].Summary, string.Join(' ', all[0].Branches)), Is.EqualTo(("one two", "one two", "main origin/only-there")));
    }

    [Test]
    public async Task Read_CoAuthors_AreKnownAndNotInTheMessage()
    {
        Commit("together\n\nThe text.\n\nSigned-off-by: X <x@example.com>\nCo-authored-by: Ada L <ada@example.com>\nCo-Authored-By: Test <TEST@example.com>\nCo-Authored-By: nobody", "a.txt");
        Commit("alone", "b.txt");

        var (commits, _) = await ReadAsync(new HistoryRequest(false, false, string.Empty, 0, 100));
        var (found, _) = await ReadAsync(new HistoryRequest(false, false, "ada@", 0, 100));
        var changes = await _reader.ReadChangesAsync(commits[1], commits[1], default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(commits.Select(c => string.Join(", ", c.People)), Is.EqualTo(["Test <test@example.com>", "Test <test@example.com>, Ada L <ada@example.com>"]));
            Assert.That(found.Single().People, Has.Count.EqualTo(2));
            Assert.That(changes.Message, Is.EqualTo("The text.\n\nSigned-off-by: X <x@example.com>\nCo-Authored-By: nobody"));
        }
    }

    [Test]
    public async Task ReadPeople_SeveralAuthors_TheMostActiveComesFirst()
    {
        Commit("one", "a.txt");
        _ = _repository.Git("commit", "-q", "--allow-empty", "-m", "two", "--author=Ada L <ada@example.com>");
        _ = _repository.Git("commit", "-q", "--allow-empty", "-m", "three", "--author=Ada Lovelace <ADA@example.com>");
        Commit("four", "b.txt");
        Commit("five\n\nCo-Authored-By: Bob <bob@example.com>\nCo-Authored-By: nobody", "c.txt");

        Assert.That((await _reader.ReadPeopleAsync()).Select(p => p.Address.ToLowerInvariant()), Is.EqualTo(["test@example.com", "ada@example.com", "bob@example.com"]));
    }

    [Test]
    public async Task Read_SearchByHashAndLimit_StopsWhenThereIsEnough()
    {
        FillWith(100);
        var hash = _repository.Git("rev-parse", "HEAD~50").Trim();

        var (byHash, _) = await ReadAsync(new HistoryRequest(false, false, hash[..10], 0, 10));
        var (some, isEnd) = await ReadAsync(new HistoryRequest(false, false, "change", 5, 10));

        Assert.That((byHash.Single().Hash, some.Count, some[0].Summary, isEnd), Is.EqualTo((hash, 10, "change 94", false)));
    }

    [Test]
    public async Task ReadChanges_FirstCommitRangeAndMerge_AreComparedWithTheRightOne()
    {
        _repository.Write("binary.bin", [0, 1, 2]);
        Commit("first", "a.txt");
        Commit("second", "b.txt");
        _ = _repository.Git("mv", "a.txt", "moved [1].txt");
        File.Delete(Path.Combine(_repository.Root, "b.txt"));
        _repository.Commit();
        var (commits, _) = await ReadAsync(new HistoryRequest(false, false, string.Empty, 0, 100));

        var first = await _reader.ReadChangesAsync(commits[2], commits[2], default);
        var last = await _reader.ReadChangesAsync(commits[0], commits[0], default);
        var all = await _reader.ReadChangesAsync(commits[1], commits[0], default);
        var diff = await _repository.Reader.ReadDiffAsync(first.Files[0], first.From, default, first.To);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((Names(first), first.From, first.Added, first.Deleted), Is.EqualTo(("a.txt New, binary.bin New", (string?)null, 1, 0)));
            Assert.That((Names(last), last.Files[1].OldPath, last.Deleted), Is.EqualTo(("b.txt Deleted, moved [1].txt Renamed", "a.txt", 1)));
            Assert.That(Names(all), Is.EqualTo("moved [1].txt Renamed"));
            Assert.That(diff.Lines.Count(l => l.IsChange), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ReadUnpushed_SomeArePushed_ReturnsTheOthers()
    {
        _ = _repository.AddRemote();
        Commit("pushed", "a.txt");
        _ = _repository.Git("push", "-q", "-u", "origin", "main");
        Commit("not pushed", "b.txt");

        Assert.That(await _reader.ReadUnpushedAsync(isAllBranches: true, default), Is.EqualTo([_repository.Git("rev-parse", "HEAD").Trim()]));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ReadUnpushed_MainMergedIntoAPushedBranch_HasTheCommitsOfMainToo(bool isAllBranches)
    {
        _ = _repository.AddRemote();
        Commit("first", "a.txt");
        _ = _repository.Git("push", "-q", "-u", "origin", "main");
        _ = _repository.Git("switch", "-q", "-c", "feature");
        Commit("of the branch", "b.txt");
        _ = _repository.Git("push", "-q", "-u", "origin", "feature");
        _ = _repository.Git("switch", "-q", "main");
        Commit("of main", "c.txt");
        _ = _repository.Git("push", "-q");
        _ = _repository.Git("switch", "-q", "feature");
        _ = _repository.Git("merge", "-q", "--no-edit", "main");

        Assert.That(await _reader.ReadUnpushedAsync(isAllBranches, default), Is.EquivalentTo([_repository.Git("rev-parse", "HEAD").Trim(), _repository.Git("rev-parse", "main").Trim()]));
    }

    [Test]
    public async Task ReadUnpushed_BranchWithoutItsOwnOnTheRemote_LeavesOutWhatIsThere()
    {
        _ = _repository.AddRemote();
        Commit("pushed", "a.txt");
        _ = _repository.Git("push", "-q", "-u", "origin", "main");
        _ = _repository.Git("switch", "-q", "-c", "feature");
        Commit("not pushed", "b.txt");

        Assert.That(await _reader.ReadUnpushedAsync(isAllBranches: false, default), Is.EqualTo([_repository.Git("rev-parse", "HEAD").Trim()]));
    }

    private static string Names(CommitChanges changes) => string.Join(", ", changes.Files.Select(f => $"{f.Path} {f.Kind}"));

    private void Commit(string message, string file)
    {
        _repository.Write(file, $"{file}\n");
        _ = _repository.Git("add", "-A");
        _ = _repository.Git("commit", "-q", "-m", message);
    }

    private void FillWith(int commits) => _repository.Import(string.Concat(Enumerable.Range(0, commits).Select(i =>
        $"commit refs/heads/main\nmark :{i + 1}\ncommitter A <a@example.com> {1700000000 + i} +0000\ndata {$"change {i}".Length}\nchange {i}\n{(i == 0 ? string.Empty : $"from :{i}\n")}M 100644 inline f.txt\ndata {$"{i}".Length}\n{i}\n")));

    private async Task<(List<Commit> Commits, bool IsEnd)> ReadAsync(HistoryRequest request)
    {
        var commits = new List<Commit>();
        return (commits, await _reader.ReadAsync(request, commits.AddRange, default));
    }
}