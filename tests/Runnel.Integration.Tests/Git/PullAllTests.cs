using Runnel.Git;
using Runnel.Repositories;

namespace Runnel.Integration.Tests.Git;

public sealed class PullAllTests
{
    private TestRepository _repository = null!;
    private GitRunner _git = null!;
    private string _remote = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new TestRepository();
        _git = new GitRunner(GitExecutable.Find()!);
        _repository.Write("a.txt", "a\n");
        _repository.Commit();
        _remote = _repository.AddRemote();
        _ = _repository.Git("push", "-q", "-u", "origin", "main");
        _repository.CommitOnRemote("main", "a.txt", "theirs\n");
    }

    [TearDown]
    public void TearDown() => _repository.Dispose();

    [Test]
    public async Task Run_OnlyBehind_IsBroughtUpToDateOnce()
    {
        var first = await RunAsync();
        var second = await RunAsync();

        Assert.That((first.Outcome, first.Text, first.State, second.Outcome, Text()), Is.EqualTo((PullOutcome.Pulled, "1 commit", new RepositoryState("main", 0, 0, 0) { IsOnDefault = true }, PullOutcome.UpToDate, "theirs\n")));
    }

    [Test]
    public async Task Run_LocalChanges_LeavesThemAloneButKnowsWhatIsNew()
    {
        _repository.Write("a.txt", "mine\n");

        var result = await RunAsync();

        Assert.That((result.Outcome, result.State, Text()), Is.EqualTo((PullOutcome.Skipped, new RepositoryState("main", 1, 0, 1) { IsOnDefault = true }, "mine\n")));
    }

    [Test]
    public async Task Run_CommitsOfItsOwn_AreLeftAlone()
    {
        _repository.Write("b.txt", "mine\n");
        _repository.Commit();
        var head = _repository.Git("rev-parse", "HEAD");

        var result = await RunAsync();

        Assert.That((result.Outcome, result.State, _repository.Git("rev-parse", "HEAD")), Is.EqualTo((PullOutcome.Skipped, new RepositoryState("main", 0, 1, 1) { IsOnDefault = true }, head)));
    }

    [Test]
    public async Task Run_RemoteIsGone_SaysWhy()
    {
        _ = _repository.Git("remote", "set-url", "origin", $"{_remote}-gone");

        var result = await RunAsync();

        Assert.That((result.Outcome, result.Text.Contains("does not appear to be a git repository", StringComparison.Ordinal)), Is.EqualTo((PullOutcome.Failed, true)));
    }

    [Test]
    public async Task Run_BranchDeletedOnTheRemote_IsNotCalledUpToDate()
    {
        _ = _repository.Git("switch", "-q", "-c", "topic");
        _ = _repository.Git("push", "-q", "-u", "origin", "topic");
        _ = _repository.Git("-C", _remote, "branch", "-D", "topic");
        _ = _repository.Git("fetch", "-q", "--prune");

        var result = await RunAsync();

        Assert.That((result.Outcome, result.Text), Is.EqualTo((PullOutcome.Skipped, "topic is not on the remote")));
    }

    [Test]
    public async Task Run_NothingToPullFrom_IsSkipped()
    {
        _ = _repository.Git("remote", "remove", "origin");

        var results = new[] { await RunAsync(), await PullAll.RunAsync(_git, $"{_repository.Root}-gone", _ => { }, default) };

        Assert.That(results.Select(r => (r.Outcome, r.Text)), Is.EqualTo([(PullOutcome.Skipped, "it has no remote"), (PullOutcome.Skipped, "its folder is not there")]));
    }

    [Test]
    public async Task Run_Stopped_ChangesNothing()
    {
        var result = await PullAll.RunAsync(_git, _repository.Root, _ => { }, new CancellationToken(canceled: true));

        Assert.That((result.Outcome, result.Text, Text()), Is.EqualTo((PullOutcome.Skipped, "stopped", "a\n")));
    }

    [Test]
    public async Task ReadAll_OneIsNoRepository_ReportsTheOthers()
    {
        _repository.Write("new.txt", "x");
        _ = _repository.Git("switch", "-q", "--detach");
        var states = new List<(string, RepositoryState)>();

        await RepositoryState.ReadAllAsync(_git, [Path.GetTempPath(), _repository.Root], (path, state) => { lock (states) { states.Add((path, state)); } }, default);

        Assert.That(states, Is.EqualTo([(_repository.Root, new RepositoryState(_repository.Git("rev-parse", "HEAD")[..7], 1, 0, 0))]));
    }

    private string Text() => File.ReadAllText(Path.Combine(_repository.Root, "a.txt"));

    private Task<PullResult> RunAsync() => PullAll.RunAsync(_git, _repository.Root, _ => { }, default);
}