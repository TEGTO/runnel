using Runnel.Git;

namespace Runnel.Integration.Tests.Git;

public sealed class HistoryWriterTests
{
    private static readonly Operation Rebase = new(OperationKind.Rebase, null, null);

    private TestRepository _repository = null!;
    private BranchWriter _branches = null!;
    private HistoryWriter _writer = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _branches = new BranchWriter(new GitRunner(GitExecutable.Find()!), _repository.Root, _ => { });
        _writer = _branches.History;
        foreach (var name in new[] { "a", "b", "c", "d" })
        {
            Commit(name, $"{name}.txt", name);
        }
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Squash_CommitsApart_AreOneWithTheMessageAndCanBeUndone()
    {
        var rows = Rows();

        var done = await _writer.ReplayAsync(RebasePlan.Squash(rows, new HashSet<string> { rows[0], rows[2] }, rows[2]), "Ünited\n\n# not a comment\n- d", "main", stashes: false);
        var (summaries, body, files) = (Summaries(), _repository.Git("log", "-1", "--skip=1", "--format=%b"), _repository.Git("ls-files"));
        await _writer.UndoAsync(done);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((done.Outcome, summaries), Is.EqualTo((Outcome.Done, "c|Ünited|a")));
            Assert.That((body.Trim(), files), Is.EqualTo(("# not a comment\n- d", "a.txt\nb.txt\nc.txt\nd.txt\n")));
            Assert.That(Rows(), Is.EqualTo(rows));
        }
    }

    [Test]
    public async Task Move_FirstCommitToTheTopWithChanges_KeepsThem()
    {
        var rows = Rows();
        _repository.Write("a.txt", "mine");

        var done = await _writer.ReplayAsync(RebasePlan.Move(rows, new HashSet<string> { rows[3] }, 0), null, "main", stashes: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((done.Outcome, Summaries()), Is.EqualTo((Outcome.Done, "a|d|c|b")));
            Assert.That((Text("a.txt"), _repository.Git("stash", "list")), Is.EqualTo(("mine", string.Empty)));
        }
    }

    [Test]
    public async Task Move_Conflict_CanBeAborted()
    {
        Commit("a2", "a.txt", "2");
        var rows = Rows();
        _repository.Write("b.txt", "mine");

        var stopped = await _writer.ReplayAsync(RebasePlan.Move(rows, new HashSet<string> { rows[0] }, 5), null, "main", stashes: true);
        await _branches.AbortAsync(Rebase, null);

        Assert.That((stopped.Outcome, stopped.After, Rows().SequenceEqual(rows), Text("b.txt")), Is.EqualTo((Outcome.Stopped, (string?)null, true, "mine")));
    }

    [Test]
    public async Task Squash_ConflictResolved_StillGetsTheMessage()
    {
        Commit("a2", "a.txt", "2");
        Commit("a3", "a.txt", "3");
        var rows = Rows();

        var stopped = await _writer.ReplayAsync(RebasePlan.Squash(rows, new HashSet<string> { rows[0], rows[5] }, rows[5]), "joined", "main", stashes: false);
        var outcome = await ResolveAllAsync(Rebase);
        var done = await _writer.FinishAsync(stopped);
        var summaries = Summaries();
        await _writer.UndoAsync(done);

        Assert.That((stopped.Outcome, outcome, summaries.EndsWith("|joined", StringComparison.Ordinal), Rows().SequenceEqual(rows)), Is.EqualTo((Outcome.Stopped, Outcome.Done, true, true)));
    }

    [Test]
    public async Task Replay_BranchHasMoved_DoesNothing()
    {
        var rows = Rows();
        Commit("e", "e.txt", "e");
        var now = Rows();

        await Assert.ThatAsync(async () => await _writer.ReplayAsync(RebasePlan.Move(rows, new HashSet<string> { rows[0] }, 2), null, "main", stashes: false), Throws.TypeOf<GitException>());

        Assert.That(Rows(), Is.EqualTo(now));
    }

    [Test]
    public async Task CherryPick_ToNewBranch_CanBeUndone()
    {
        var rows = Rows();
        _repository.Write("a.txt", "mine");

        var done = await _writer.CherryPickAsync([rows[1], rows[0]], new Branch("new", rows[3], default), "main", rows[3], stashes: true);
        var (summaries, branch, file) = (Summaries(), Current(), Text("a.txt"));
        await _writer.UndoAsync(done);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((summaries, branch, file), Is.EqualTo(("d|c|a", "new", "a")));
            Assert.That((Current(), Text("a.txt"), _repository.Git("branch", "--list", "new"), _repository.Git("stash", "list")), Is.EqualTo(("main", "mine", string.Empty, string.Empty)));
        }
    }

    [Test]
    public async Task CherryPick_NothingNewInIt_StillMakesACommit()
    {
        var rows = Rows();
        _ = _repository.Git("branch", "other");

        var done = await _writer.CherryPickAsync([rows[0]], new Branch("other", rows[0], default), "main", null, stashes: false);

        Assert.That((done.Outcome, Summaries()), Is.EqualTo((Outcome.Done, "d|d|c|b|a")));
    }

    [Test]
    public async Task CherryPick_ConflictAborted_GoesBackWithTheChanges()
    {
        _ = _repository.Git("branch", "other");
        Commit("a2", "a.txt", "2");
        Commit("a3", "a.txt", "3");
        _repository.Write("b.txt", "mine");

        var stopped = await _writer.CherryPickAsync([Rows()[0]], new Branch("other", string.Empty, default), "main", null, stashes: true);
        await _branches.AbortAsync(new Operation(OperationKind.CherryPick, null, null), null);
        await _writer.AbortedAsync(stopped);

        Assert.That((stopped.Outcome, Current(), Text("b.txt"), Text("a.txt")), Is.EqualTo((Outcome.Stopped, "main", "mine", "3")));
    }

    [Test]
    public async Task Aborted_BranchHasMovedMeanwhile_StaysThere()
    {
        Commit("a2", "a.txt", "2");

        await _writer.AbortedAsync(new Rewrite("main", _repository.Git("rev-parse", "HEAD~1").Trim()) { From = "nowhere", IsNew = true });

        Assert.That(Current(), Is.EqualTo("main"));
    }

    [Test]
    public async Task GoBack_NewBranchHasTheOnlyCopyOfACommit_KeepsIt()
    {
        _ = _repository.Git("switch", "-q", "-c", "new");
        _ = _repository.Git("branch", "-f", "main", "main~1");

        await _writer.AbortedAsync(new Rewrite("new", _repository.Git("rev-parse", "HEAD").Trim()) { From = "main", IsNew = true });

        Assert.That((Current(), _repository.Git("branch", "--list", "new").Trim()), Is.EqualTo(("main", "new")));
    }

    [Test]
    public async Task CherryPick_BranchIsNotThere_BringsTheChangesBack()
    {
        _repository.Write("b.txt", "mine");

        await Assert.ThatAsync(async () => await _writer.CherryPickAsync([Rows()[0]], new Branch("nowhere", string.Empty, default), "main", null, stashes: true), Throws.TypeOf<GitException>());

        Assert.That((Current(), Text("b.txt"), _repository.Git("stash", "list")), Is.EqualTo(("main", "mine", string.Empty)));
    }

    [Test]
    public async Task Revert_TwoCommits_CanBeUndone()
    {
        var rows = Rows();
        _repository.Write("a.txt", "mine");

        var done = await _writer.RevertAsync([rows[0], rows[1]], "main", stashes: true);
        var (summaries, files) = (Summaries(), _repository.Git("ls-files"));
        await _writer.UndoAsync(done);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((summaries, files), Is.EqualTo(("Revert \"c\"|Revert \"d\"|d|c|b|a", "a.txt\nb.txt\n")));
            Assert.That((Rows().SequenceEqual(rows), Text("a.txt")), Is.EqualTo((true, "mine")));
        }
    }

    [Test]
    public async Task Revert_ConflictAborted_IsAsBefore()
    {
        Commit("a2", "a.txt", "2");
        Commit("a3", "a.txt", "3");
        var rows = Rows();

        var stopped = await _writer.RevertAsync([rows[1]], "main", stashes: false);
        await _branches.AbortAsync(new Operation(OperationKind.Revert, null, null), null);

        Assert.That((stopped.Outcome, Rows().SequenceEqual(rows), Text("a.txt")), Is.EqualTo((Outcome.Stopped, true, "3")));
    }

    [Test]
    public async Task Revert_ResolvedToNothing_GoesOn()
    {
        Commit("a2", "a.txt", "2");
        Commit("a3", "a.txt", "3");
        var rows = Rows();

        _ = await _writer.RevertAsync([rows[1]], "main", stashes: false);
        var outcome = await _branches.ContinueAsync(new Operation(OperationKind.Revert, null, null), new Dictionary<string, Resolution> { ["a.txt"] = Resolution.Ours });

        Assert.That((outcome, Rows().SequenceEqual(rows), _repository.Git("status", "--porcelain")), Is.EqualTo((Outcome.Done, true, string.Empty)));
    }

    [Test]
    public async Task Reset_ToOlder_KeepsTheFilesAndCanBeUndone()
    {
        var rows = Rows();
        _repository.Write("a.txt", "mine");

        var done = await _writer.ResetAsync(rows[2], "main");
        var summaries = Summaries();
        await _writer.UndoAsync(done);

        Assert.That((summaries, Rows().SequenceEqual(rows), _repository.Git("status", "--porcelain")), Is.EqualTo(("b|a", true, " M a.txt\n")));
    }

    [Test]
    public async Task Undo_BranchHasMovedSince_Refuses()
    {
        var done = await _writer.ResetAsync(Rows()[1], "main");
        _ = _repository.Git("commit", "-q", "--allow-empty", "-m", "later");

        await Assert.ThatAsync(async () => await _writer.UndoAsync(done), Throws.TypeOf<GitException>());

        Assert.That(Summaries(), Is.EqualTo("later|c|b|a"));
    }

    [Test]
    public async Task Revert_WhileAMergeIsUnfinished_LeavesItAlone()
    {
        _ = _repository.Git("switch", "-q", "-c", "other", "HEAD~1");
        Commit("e", "e.txt", "e");
        _ = _repository.Git("switch", "-q", "main");
        _ = _repository.Git("merge", "-q", "--no-commit", "--no-ff", "other");

        await Assert.ThatAsync(async () => await _writer.RevertAsync([Rows()[0]], "main", stashes: false), Throws.TypeOf<GitException>());

        Assert.That(File.Exists(Path.Combine(_repository.Root, ".git", "MERGE_HEAD")), Is.True);
    }

    private async Task<Outcome> ResolveAllAsync(Operation operation)
    {
        var outcome = Outcome.Stopped;
        for (var i = 0; i < 10 && outcome == Outcome.Stopped; i++)
        {
            outcome = await _branches.ContinueAsync(operation, new Dictionary<string, Resolution> { ["a.txt"] = Resolution.Theirs });
        }

        return outcome;
    }

    private void Commit(string message, string file, string text)
    {
        _repository.Write(file, text);
        _ = _repository.Git("add", "-A");
        _ = _repository.Git("commit", "-q", "-m", message);
    }

    private string[] Rows() => _repository.Git("rev-list", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private string Summaries() => _repository.Git("log", "--format=%s").Trim().Replace('\n', '|');

    private string Current() => _repository.Git("branch", "--show-current").Trim();

    private string Text(string file) => File.ReadAllText(Path.Combine(_repository.Root, file));
}