using Runnel.Git;
using Runnel.Repositories;

namespace Runnel.Tests.Repositories;

public sealed class PullAllTests
{
    private static readonly RepositoryStatus Behind = new("here", "main", "origin/main", 0, 2, []);

    [Test]
    public void ReasonToSkip_WhatCouldLoseSomething_IsSkipped()
    {
        string?[] reasons =
        [
            PullAll.ReasonToSkip(Behind),
            PullAll.ReasonToSkip(Behind with { Branch = null }),
            PullAll.ReasonToSkip(Behind with { Upstream = null }),
            PullAll.ReasonToSkip(Behind with { Ahead = 1 }),
            PullAll.ReasonToSkip(Behind with { Files = [new ChangedFile("a", ChangeKind.New)] }),
            PullAll.ReasonToSkip(Behind with { Behind = 0, Ahead = 1 }),
        ];

        Assert.That(reasons, Is.EqualTo([null, "no branch is checked out", "main is not on the remote", "main has commits that were not pushed", "it has local changes", null]));
    }

    [TestCase("team/fork/main", "team/fork")]
    [TestCase("backup/main", "backup")]
    [TestCase(null, "origin")]
    [TestCase("gone/main", "origin")]
    public void RemoteFor_SeveralRemotes_TakesThatOfTheBranch(string? upstream, string expected) =>
        Assert.That(PullAll.RemoteFor(upstream, ["backup", "team", "team/fork", "origin"]), Is.EqualTo(expected));

    [Test]
    public void RemoteFor_NoOrigin_TakesTheFirstOrNone() =>
        Assert.That((PullAll.RemoteFor(null, ["a", "b"]), PullAll.RemoteFor(null, [])), Is.EqualTo(("a", (string?)null)));

    [Test]
    public void Summary_Results_AreSortedByHowTheyEnded()
    {
        var summary = new PullSummary([new(@"C:\b", PullOutcome.UpToDate, ""), new(@"C:\c", PullOutcome.Pulled, "2 commits"), new(@"C:\a", PullOutcome.UpToDate, ""), new(@"C:\d", PullOutcome.Failed, "no\nanswer")]);

        Assert.That(summary.Lines, Is.EqualTo([("Failed (1)", null), ("d", "no answer"), ("Pulled (1)", null), ("c", "2 commits"), ("Up to date already (2)", null), ("a", ""), ("b", (string?)"")]));
    }
}