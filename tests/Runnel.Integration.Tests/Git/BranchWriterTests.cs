using Runnel.Git;

namespace Runnel.Integration.Tests.Git;

public sealed class BranchWriterTests
{
    private TestRepository _repository = null!;
    private GitRunner _git = null!;
    private BranchWriter _writer = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _git = new GitRunner(GitExecutable.Find()!);
        _writer = new BranchWriter(_git, _repository.Root, _ => { });
        _repository.Write("a.txt", "1\n2\n3\n4\n5\n");
        _repository.Write("b.txt", "b\n");
        _repository.Commit();
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Create_FromAnotherBranch_StaysWhereItIsAndFollowsNothing()
    {
        _ = _repository.AddRemote();
        _ = _repository.Git("push", "-q", "-u", "origin", "main");

        await _writer.CreateAsync("topic/one", "origin/main");
        var branches = await ReadAsync();

        Assert.That((branches.Find("topic/one")!.Upstream, Current()), Is.EqualTo(((string?)null, "main")));
    }

    [Test]
    public async Task CreateHere_WithChanges_TakesThemAlong()
    {
        _repository.Write("a.txt", "changed\n");

        await _writer.CreateHereAsync("topic");

        Assert.That((Current(), Text("a.txt")), Is.EqualTo(("topic", "changed\n")));
    }

    [Test]
    public async Task Switch_BranchOfTheRemote_CreatesOneThatFollowsIt()
    {
        _ = _repository.AddRemote();
        _ = _repository.Git("push", "-q", "origin", "main:feature/x");
        _ = _repository.Git("fetch", "-q");

        await _writer.SwitchAsync((await ReadAsync()).All.Single(b => b.Name == "origin/feature/x"));

        Assert.That((await ReadAsync()).Find("feature/x")!.Upstream, Is.EqualTo("origin/feature/x"));
    }

    [Test]
    public async Task LeaveAndRestore_ChangedAndNewFiles_ComeBack()
    {
        _ = _repository.Git("branch", "other");
        _repository.Write("a.txt", "changed\n");
        _repository.Write("new.txt", "new\n");

        _ = await _writer.SwitchWithoutChangesAsync(await FindAsync("other"), "main");
        var there = await ReadAsync();
        var isClean = _repository.Git("status", "--porcelain").Length == 0;
        await _writer.SwitchAsync(await FindAsync("main"));
        var outcome = await _writer.RestoreAsync(there.Stashes[0].Commit);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((isClean, there.Stashes.Single().Branch, outcome), Is.EqualTo((true, "main", Outcome.Done)));
            Assert.That((Text("a.txt"), Text("new.txt")), Is.EqualTo(("changed\n", "new\n")));
            Assert.That((await ReadAsync()).Stashes, Is.Empty);
        }
    }

    [Test]
    public async Task SwitchWithoutChanges_BranchIsNotThere_BringsTheChangesBack()
    {
        _repository.Write("a.txt", "precious\n");

        await Assert.ThatAsync(async () => await _writer.SwitchWithoutChangesAsync(new Branch("nowhere", string.Empty, default), "main"), Throws.TypeOf<GitException>());
        Assert.That((Text("a.txt"), _repository.Git("stash", "list")), Is.EqualTo(("precious\n", string.Empty)));
    }

    [Test]
    public async Task Restore_OlderOfTwoStashes_TakesTheRightOne()
    {
        _repository.Write("a.txt", "first\n");
        _ = _repository.Git("branch", "other");
        _ = await _writer.SwitchWithoutChangesAsync(await FindAsync("other"), "main");
        _repository.Write("b.txt", "second\n");
        _ = _repository.Git("stash", "push", "-m", "made in a terminal");

        _ = await _writer.RestoreAsync((await ReadAsync()).Stashes.Single(s => s.Branch == "main" && s.Name == null).Commit);

        Assert.That((Text("a.txt"), Text("b.txt"), _repository.Git("stash", "list").Contains("terminal", StringComparison.Ordinal)), Is.EqualTo(("first\n", "b\n", true)));
    }

    [Test]
    public async Task SwitchWithChanges_FileDiffersButTheLinesFit_CarriesThemOver()
    {
        await OtherAsync("1\n2\n3\n4\nfive\n");
        _repository.Write("a.txt", "one\n2\n3\n4\n5\n");

        var carried = await _writer.SwitchWithChangesAsync(await FindAsync("other"), "main");

        Assert.That((carried, Current(), Text("a.txt"), _repository.Git("stash", "list")), Is.EqualTo(((Carried?)null, "other", "one\n2\n3\n4\nfive\n", string.Empty)));
    }

    [Test]
    public async Task SwitchWithChanges_SameLines_StopsAndAbortGoesBack()
    {
        await OtherAsync("ONE\n2\n3\n4\n5\n");
        _repository.Write("a.txt", "one\n2\n3\n4\n5\n");
        _repository.Write("new.txt", "new\n");

        var carried = await _writer.SwitchWithChangesAsync(await FindAsync("other"), "main");
        var conflicts = await ConflictsAsync();
        await _writer.AbortAsync(new Operation(OperationKind.Stash, "other", "your changes"), carried);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((carried!.From, conflicts.Single().Marks), Is.EqualTo(("main", 1)));
            Assert.That((Current(), Text("a.txt"), Text("new.txt"), _repository.Git("stash", "list")), Is.EqualTo(("main", "one\n2\n3\n4\n5\n", "new\n", string.Empty)));
        }
    }

    [Test]
    public async Task EditedSince_SwitchHasStopped_NamesOnlyWhatWasEditedAfterwards()
    {
        _repository.Write("staged.txt", "1\n");
        _repository.Write("later.txt", "1\n");
        _repository.Commit();
        await OtherAsync("ONE\n2\n3\n4\n5\n");
        _repository.Write("a.txt", "one\n2\n3\n4\n5\n");
        _repository.Write("b.txt", "carried\n");
        _repository.Write("new.txt", "new\n");
        _repository.Write("same.txt", "same\n");
        var operation = new Operation(OperationKind.Stash, "other", "your changes");

        var carried = await _writer.SwitchWithChangesAsync(await FindAsync("other"), "main");
        var before = await _writer.EditedSinceAsync(operation, carried);
        _repository.Write("a.txt", "half resolved\n");
        _repository.Write("new.txt", "more\n");
        _repository.Write("later.txt", "2\n");
        _repository.Write("staged.txt", "2\n");
        _ = _repository.Git("add", "staged.txt");
        var after = await _writer.EditedSinceAsync(operation, carried);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.Empty);
            Assert.That(after, Is.EquivalentTo(["later.txt", "new.txt", "staged.txt"]));
        }
    }

    [Test]
    public async Task EditedSince_RebaseHasStopped_NamesWhatAbortingWouldReset()
    {
        await DivergeAsync();
        var operation = new Operation(OperationKind.Rebase, null, null);
        var outcome = await _writer.RebaseAsync("other");
        var before = await _writer.EditedSinceAsync(operation, null);

        _repository.Write("b.txt", "edited\n");
        var after = await _writer.EditedSinceAsync(operation, null);

        Assert.That((outcome, before.Count, string.Join(' ', after)), Is.EqualTo((Outcome.Stopped, 0, "b.txt")));
    }

    [Test]
    public async Task Abort_StashIsGone_ThrowsNothingAway()
    {
        _repository.Write("a.txt", "precious\n");

        await Assert.ThatAsync(async () => await _writer.AbortAsync(new Operation(OperationKind.Stash, "main", null), new Carried(new string('a', 40), "main", [])), Throws.TypeOf<GitException>());
        Assert.That(Text("a.txt"), Is.EqualTo("precious\n"));
    }

    [Test]
    public async Task Merge_NothingInTheWay_IsDoneAndThenUpToDate()
    {
        await OtherAsync("1\n2\n3\n4\nfive\n");
        _repository.Write("b.txt", "more\n");
        _repository.Commit();

        var first = await _writer.MergeAsync("other");
        var second = await _writer.MergeAsync("other");

        Assert.That((first, second, _repository.Git("log", "-1", "--format=%s")), Is.EqualTo((Outcome.Done, Outcome.UpToDate, "Merge branch 'other'\n")));
    }

    [TestCase(true, "mine\n2\n3\n4\n5\n")]
    [TestCase(false, "ONE\n2\n3\n4\n5\n")]
    public async Task Merge_ConflictResolvedByOneSide_IsCommittedWithIt(bool isOurs, string expected)
    {
        var resolution = isOurs ? Resolution.Ours : Resolution.Theirs;
        await DivergeAsync();

        var outcome = await _writer.MergeAsync("other");
        var operation = (await ReadAsync()).Operation!;
        var after = await _writer.ContinueAsync(operation, new Dictionary<string, Resolution> { ["a.txt"] = resolution });

        using (Assert.EnterMultipleScope())
        {
            Assert.That((outcome, after), Is.EqualTo((Outcome.Stopped, Outcome.Done)));
            Assert.That(operation, Is.EqualTo(new Operation(OperationKind.Merge, "main", "other")));
            Assert.That((_repository.Git("show", "HEAD:a.txt"), _repository.Git("log", "-1", "--format=%P").Split(' ').Length, (await ReadAsync()).Operation), Is.EqualTo((expected, 2, (Operation?)null)));
        }
    }

    [Test]
    public async Task Merge_Aborted_IsAsBefore()
    {
        await DivergeAsync();
        var before = _repository.Git("rev-parse", "HEAD");

        _ = await _writer.MergeAsync("other");
        await _writer.AbortAsync((await ReadAsync()).Operation!, null);

        Assert.That((_repository.Git("rev-parse", "HEAD"), _repository.Git("status", "--porcelain")), Is.EqualTo((before, string.Empty)));
    }

    [Test]
    public async Task Merge_LocalChangesInTheWay_SaysSoAndChangesNothing()
    {
        await OtherAsync("ONE\n2\n3\n4\n5\n");
        _repository.Write("a.txt", "mine\n");

        await Assert.ThatAsync(async () => await _writer.MergeAsync("other"), Throws.TypeOf<GitException>().With.Message.Contains("a.txt"));
        Assert.That(Text("a.txt"), Is.EqualTo("mine\n"));
    }

    [Test]
    public async Task Merge_DeletedOnOneSide_IsManualAndCanBeLeftOut()
    {
        _ = _repository.Git("switch", "-q", "-c", "other");
        _ = _repository.Git("rm", "-q", "a.txt");
        _repository.Commit();
        _ = _repository.Git("switch", "-q", "main");
        _repository.Write("a.txt", "mine\n");
        _repository.Commit();

        _ = await _writer.MergeAsync("other");
        var conflict = (await ConflictsAsync()).Single();
        _ = await _writer.ContinueAsync((await ReadAsync()).Operation!, new Dictionary<string, Resolution> { ["a.txt"] = Resolution.Theirs });

        Assert.That((conflict, _repository.Git("ls-files")), Is.EqualTo((new Conflict("a.txt", 0, IsManual: true, 'U', 'D'), "b.txt\n")));
    }

    [Test]
    public async Task Conflicts_FileThatGitNeverMerges_IsNotTakenForResolved()
    {
        _repository.Write(".gitattributes", "a.txt -merge\n");
        _repository.Commit();
        await DivergeAsync();

        _ = await _writer.MergeAsync("other");

        Assert.That((await ConflictsAsync()).Single().IsManual, Is.True);
    }

    [Test]
    public async Task Rebase_EveryCommitHasConflicts_StopsAtEachAndEnds()
    {
        await OtherAsync("ONE\n2\n3\n4\n5\n");
        foreach (var text in new[] { "first\n2\n3\n4\n5\n", "second\n2\n3\n4\n5\n" })
        {
            _repository.Write("a.txt", text);
            _repository.Commit();
        }

        var first = await _writer.RebaseAsync("other");
        var operation = (await ReadAsync()).Operation!;
        _repository.Write("a.txt", "by hand\n2\n3\n4\n5\n");
        var second = await _writer.ContinueAsync(operation, new Dictionary<string, Resolution> { ["a.txt"] = Resolution.AsItIs });
        var last = await _writer.ContinueAsync(operation, new Dictionary<string, Resolution> { ["a.txt"] = Resolution.Theirs });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operation, Is.EqualTo(new Operation(OperationKind.Rebase, "other", "main")));
            Assert.That((first, second, last), Is.EqualTo((Outcome.Stopped, Outcome.Stopped, Outcome.Done)));
            Assert.That((Current(), Text("a.txt"), _repository.Git("rev-list", "--count", "other..main")), Is.EqualTo(("main", "second\n2\n3\n4\n5\n", "2\n")));
        }
    }

    [Test]
    public async Task Rebase_CommitBecomesEmpty_GoesOnWithoutIt()
    {
        await DivergeAsync();

        _ = await _writer.RebaseAsync("other");
        var outcome = await _writer.ContinueAsync((await ReadAsync()).Operation!, new Dictionary<string, Resolution> { ["a.txt"] = Resolution.Ours });

        Assert.That((outcome, Current(), _repository.Git("rev-parse", "main")), Is.EqualTo((Outcome.Done, "main", _repository.Git("rev-parse", "other"))));
    }

    [TestCase("b.txt", "b.txt", false)]
    [TestCase("a.txt", "b.txt", true)]
    public async Task Rebase_WithChanges_BringsThemBackOrKeepsThem(string theirs, string mine, bool isKept)
    {
        _ = _repository.Git("switch", "-q", "-c", "other");
        _repository.Write(isKept ? mine : "c.txt", "theirs\n");
        _repository.Write(theirs == mine ? "d.txt" : theirs, "theirs\n");
        _repository.Commit();
        _ = _repository.Git("switch", "-q", "main");
        _repository.Write(mine, "in progress\n");

        var outcome = await _writer.RebaseAsync("other");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((outcome, _writer.HasKeptChanges, _repository.Git("stash", "list").Length > 0, (await ConflictsAsync()).Count), Is.EqualTo((Outcome.Done, isKept, isKept, isKept ? 1 : 0)));
            Assert.That(Text(mine), Does.Contain("in progress\n"));
        }
    }

    [Test]
    public async Task Rebase_Aborted_IsAsBefore()
    {
        await DivergeAsync();
        var before = _repository.Git("rev-parse", "HEAD");

        _ = await _writer.RebaseAsync("other");
        await _writer.AbortAsync((await ReadAsync()).Operation!, null);

        Assert.That((_repository.Git("rev-parse", "HEAD"), Current()), Is.EqualTo((before, "main")));
    }

    [TestCase("cherry-pick")]
    [TestCase("revert")]
    public async Task ReadOperation_StartedInATerminal_IsFoundAndAborted(string command)
    {
        await DivergeAsync();
        var commit = "other";
        if (command == "revert")
        {
            _repository.Write("a.txt", "again\n2\n3\n4\n5\n");
            _repository.Commit();
            commit = "HEAD~1";
        }

        _ = Assert.Throws<InvalidOperationException>(() => _repository.Git(command, commit));
        var operation = (await ReadAsync()).Operation!;
        await _writer.AbortAsync(operation, null);

        Assert.That((operation.Name, (await ReadAsync()).Operation), Is.EqualTo((command, (Operation?)null)));
    }

    [Test]
    public async Task CountOnlyIn_CommitsElsewhereToo_CountsWhatWouldBeLost()
    {
        _ = _repository.AddRemote();
        _ = _repository.Git("switch", "-q", "-c", "topic");
        _repository.Write("c.txt", "c");
        _repository.Commit();
        _ = _repository.Git("push", "-q", "-u", "origin", "topic");
        _repository.Write("c.txt", "d");
        _repository.Commit();
        var topic = (await ReadAsync()).Find("topic")!;

        Assert.That((await _writer.CountOnlyInAsync(topic, isGoneFromRemote: false), await _writer.CountOnlyInAsync(topic, isGoneFromRemote: true)), Is.EqualTo((1, 2)));
    }

    [Test]
    public async Task RenameAndDelete_BranchWithCommitsOfItsOwn_AreDone()
    {
        await OtherAsync("ONE\n");

        await _writer.RenameAsync("other", "new/name");
        var names = string.Join(' ', (await ReadAsync()).Local.Select(b => b.Name));
        await _writer.DeleteAsync("new/name");

        Assert.That((names, (await ReadAsync()).Local.Single().Name), Is.EqualTo(("main new/name", "main")));
    }

    [Test]
    public async Task Preview_BranchesWithConflicts_CountsCommitsAndFiles()
    {
        await DivergeAsync();
        _ = _repository.Git("checkout", "-q", "--orphan", "unrelated");
        _repository.Commit();
        _ = _repository.Git("switch", "-q", "main");

        var preview = await _writer.PreviewAsync("other", needsConflicts: true, default);
        var unrelated = await _writer.PreviewAsync("unrelated", needsConflicts: true, default);

        Assert.That((preview, unrelated.Conflicts), Is.EqualTo((new Preview(1, 1, 1), (int?)null)));
    }

    [Test]
    public async Task FindTwins_NamesThatDifferOnlyInCase_AreFound()
    {
        var hash = _repository.Git("rev-parse", "HEAD:b.txt").Trim();
        _ = _repository.Git("config", "core.ignorecase", "false");
        _ = _repository.Git("update-index", "--add", "--cacheinfo", $"100644,{hash},B.txt");
        _ = _repository.Git("commit", "-q", "-m", "twins");

        Assert.That(await _writer.FindTwinsAsync(), Is.EqualTo(["b.txt"]));
    }

    [Test]
    public async Task Read_RecentAndDefaultBranches_AreKnown()
    {
        foreach (var name in new[] { "one", "two", "three" })
        {
            _ = _repository.Git("switch", "-q", "-c", name);
        }

        _ = _repository.Git("switch", "-q", "main");
        _ = _repository.Git("switch", "-q", "one");
        _ = _repository.Git("branch", "-q", "-D", "two");

        var branches = await ReadAsync();

        Assert.That((branches.Default!.Name, string.Join(' ', branches.Recent), branches.Remote), Is.EqualTo(("main", "one three", (string?)null)));
    }

    [Test]
    public async Task Read_WorktreeInAnotherFolder_FindsItsOwnOperation()
    {
        await DivergeAsync();
        var folder = Path.Combine(_repository.Root, "..", "tree");
        _ = _repository.Git("worktree", "add", "-q", "-b", "in-tree", folder);
        _ = Assert.Throws<InvalidOperationException>(() => _repository.Git("-C", folder, "merge", "other"));

        var there = await new BranchReader(_git, Path.GetFullPath(folder)).ReadAsync("in-tree", default);

        Assert.That((there.Operation?.Kind, (await ReadAsync()).Operation), Is.EqualTo(((OperationKind?)OperationKind.Merge, (Operation?)null)));
    }

    [Test]
    public async Task SwitchWithChanges_FileInPlaceOfAFolder_KeepsWhatWasLeftOutAndAbortGoesBack()
    {
        await OtherAsync("ONE\n2\n3\n4\n5\n");
        _ = _repository.Git("switch", "-q", "other");
        _repository.Write("lib", "a file\n");
        _repository.Commit();
        _ = _repository.Git("switch", "-q", "main");
        _repository.Write("a.txt", "one\n2\n3\n4\n5\n");
        _repository.Write("lib/inner.txt", "inner\n");
        _repository.Write("zeta.txt", "zeta\n");

        var carried = await _writer.SwitchWithChangesAsync(await FindAsync("other"), "main");
        var left = string.Join(" ", carried!.LeftOut);
        await _writer.AbortAsync(new Operation(OperationKind.Stash, "other", "your changes"), carried);

        Assert.That((left, Current(), Text("a.txt"), Text("lib/inner.txt"), Text("zeta.txt"), _repository.Git("stash", "list")), Is.EqualTo(("lib/inner.txt zeta.txt", "main", "one\n2\n3\n4\n5\n", "inner\n", "zeta\n", string.Empty)));
    }

    [Test]
    public async Task Abort_ConflictsAreOfAnotherStash_ThrowsNothingAway()
    {
        await OtherAsync("ONE\n2\n3\n4\n5\n");
        _repository.Write("a.txt", "one\n2\n3\n4\n5\n");
        var carried = await _writer.SwitchWithChangesAsync(await FindAsync("other"), "main");
        _ = _repository.Git("reset", "-q", "--hard");
        _repository.Write("a.txt", "second\n2\n3\n4\n5\n");
        _ = _repository.Git("stash");
        _repository.Write("a.txt", "third\n2\n3\n4\n5\n");
        _repository.Commit();
        Assert.That(() => _repository.Git("stash", "pop"), Throws.InvalidOperationException);
        var before = Text("a.txt");

        var isOfIt = await _writer.HasConflictsOfAsync(carried!.Commit);
        await Assert.ThatAsync(async () => await _writer.AbortAsync(new Operation(OperationKind.Stash, "other", "your changes"), carried), Throws.TypeOf<GitException>());

        Assert.That((isOfIt, Text("a.txt"), Current(), _repository.Git("stash", "list").Trim().Split('\n').Length), Is.EqualTo((false, before, "other", 2)));
    }

    private Task OtherAsync(string content)
    {
        _ = _repository.Git("switch", "-q", "-c", "other");
        _repository.Write("a.txt", content);
        _repository.Commit();
        _ = _repository.Git("switch", "-q", "main");
        return Task.CompletedTask;
    }

    private async Task DivergeAsync()
    {
        await OtherAsync("ONE\n2\n3\n4\n5\n");
        _repository.Write("a.txt", "mine\n2\n3\n4\n5\n");
        _repository.Commit();
    }

    private string Current() => _repository.Git("branch", "--show-current").Trim();

    private string Text(string path) => File.ReadAllText(Path.Combine(_repository.Root, path));

    private Task<BranchList> ReadAsync() => new BranchReader(_git, _repository.Root).ReadAsync(Current(), default);

    private async Task<Branch> FindAsync(string name) => (await ReadAsync()).Find(name)!;

    private async Task<IReadOnlyList<Conflict>> ConflictsAsync() => await Conflict.ReadAllAsync(_git, _repository.Root, (await _repository.Reader.ReadStatusAsync(default)).Files, default);
}