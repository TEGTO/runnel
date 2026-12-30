using Runnel.Branches;
using Runnel.Git;

namespace Runnel.Tests.Branches;

public sealed class BranchRowsTests
{
    private static readonly BranchList All = new([At("main", 1), At("zebra", 5), At("apple", 2), At("mango", 3)], [At("origin/plum", 9) with { IsRemote = true, RemoteName = "plum" }], "origin", At("main", 1), ["mango"]);

    [TestCase("", false, "[Default branch] main [Recent branches] mango [Other branches] origin/plum zebra apple")]
    [TestCase("", true, "[Default branch] main [Recent branches] mango [Other branches] apple origin/plum zebra")]
    [TestCase("PL", true, "[Other branches] apple origin/plum")]
    [TestCase("zbr", false, "[Other branches] zebra")]
    [TestCase("nothing", false, "")]
    public void Build_FilterAndOrder_GroupsWhatMatches(string filter, bool isByName, string expected) =>
        Assert.That(string.Join(' ', BranchRows.Build(All, filter, isByName).Select(r => r.Branch == null ? $"[{r.Title}]" : r.Title)), Is.EqualTo(expected));

    private static Branch At(string name, int seconds) => new(name, name, DateTimeOffset.FromUnixTimeSeconds(seconds));
}