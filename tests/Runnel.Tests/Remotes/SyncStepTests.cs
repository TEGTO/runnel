using Runnel.Git;
using Runnel.Remotes;

namespace Runnel.Tests.Remotes;

public sealed class SyncStepTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Branch Main = new("main", "here", Now, Upstream: "origin/main", Remote: "origin", RemoteName: "main");
    private static readonly Branch Upstream = new("origin/main", "there", Now, IsRemote: true, Remote: "origin", RemoteName: "main");
    private static readonly BranchList Published = new([Main], [Upstream], "origin", Main, []) { RemoteUrl = "https://gitlab.example.com/a/b.git", FetchedAt = Now.AddMinutes(-5) };

    [TestCase(0, 0, null, "Fetch origin", "")]
    [TestCase(2, 0, null, "Push origin", "Fetch")]
    [TestCase(0, 3, null, "Pull origin", "Fetch")]
    [TestCase(2, 3, null, "Pull origin", "Fetch ForcePush ResetAndPull")]
    [TestCase(2, 3, "there", "Force push origin", "Fetch Pull ResetAndPull")]
    [TestCase(0, 3, "there", "Force push origin", "Fetch Pull")]
    [TestCase(2, 3, "somewhere else", "Pull origin", "Fetch ForcePush ResetAndPull")]
    [TestCase(2, 0, "there", "Push origin", "Fetch")]
    public void For_PublishedBranch_OffersWhatIsNext(int ahead, int behind, string? rewrittenFrom, string title, string others)
    {
        var step = SyncStep.For(new RepositoryStatus("here", "main", "origin/main", ahead, behind, []), Published, rewrittenFrom, Now);

        Assert.That((step.Title, step.Description, string.Join(' ', step.Others)), Is.EqualTo((title, "Last fetched 5 minutes ago", others)));
    }

    [Test]
    public void For_FetchHasFailed_SaysSo() =>
        Assert.That(SyncStep.For(new RepositoryStatus("here", "main", "origin/main", 0, 0, []), Published, null, Now, failedAt: Now.AddHours(-1)).Description, Is.EqualTo("Fetch failed 1 hour ago"));

    [Test]
    public void For_OnlyNewTags_OffersAPush() =>
        Assert.That(SyncStep.For(new RepositoryStatus("here", "main", "origin/main", 0, 0, []), Published, null, Now, newTags: 1).Action, Is.EqualTo(SyncAction.Push));

    [Test]
    public void For_BranchThatWasNeverPushed_PublishesIt()
    {
        var step = For("topic", Published with { Local = [Main, new Branch("topic", "here", Now)] });

        Assert.That((step.Action, step.Description), Is.EqualTo((SyncAction.PublishBranch, "Publish this branch to GitLab")));
    }

    [Test]
    public void For_BranchDeletedOnTheRemote_SaysSoAndPublishesItAgain()
    {
        var step = For("main", Published with { OfRemote = [] });

        Assert.That((step.Action, step.Description), Is.EqualTo((SyncAction.PublishBranch, "It was deleted on origin")));
    }

    [Test]
    public void For_NoRemote_PublishesTheRepository() =>
        Assert.That(For("main", Published with { Remote = null }).Action, Is.EqualTo(SyncAction.PublishRepository));

    [Test]
    public void For_NoBranch_OffersNothing()
    {
        var rebasing = Published with { Operation = new Operation(OperationKind.Rebase, "a", "b") };

        Assert.That((For(null, Published).Action, For(null, Published).Description, For(null, rebasing).Description), Is.EqualTo(((SyncAction?)null, "Cannot publish detached HEAD", "Rebase in progress")));
    }

    [Test]
    public void For_NoCommits_CanOnlyFetch() =>
        Assert.That(SyncStep.For(new RepositoryStatus(null, "main", null, 0, 0, []), Published with { FetchedAt = null }, null, Now), Is.EqualTo(new SyncStep(SyncAction.Fetch, "Fetch origin", "Never fetched", [])).Using<SyncStep>((a, b) => (a.Action, a.Title, a.Description) == (b.Action, b.Title, b.Description) ? 0 : 1));

    private static SyncStep For(string? branch, BranchList branches) => SyncStep.For(new RepositoryStatus("here", branch, null, 0, 0, []), branches, null, Now);
}