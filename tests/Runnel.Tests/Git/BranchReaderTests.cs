using Runnel.Git;

namespace Runnel.Tests.Git;

public sealed class BranchReaderTests
{
    private static readonly Dictionary<string, string> Remotes = new() { ["glab-head"] = "https://x/fork.git", ["origin"] = "https://x/it.git" };

    [Test]
    public void Parse_TwoRemotes_ListsThoseOfTheOneInUse()
    {
        var branches = Parse("main",
            Local("main", "origin", "main"),
            Local("topic", "glab-head", "topic"),
            Remote("origin/main"), Remote("origin/other/one"), Remote("glab-head/main"), Remote("origin/HEAD", "refs/remotes/origin/main"));
        var fork = Parse("topic", Local("main", "origin", "main"), Local("topic", "glab-head", "topic"), Remote("glab-head/topic"), Remote("glab-head/more"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(branches.All.Select(b => b.Name), Is.EqualTo(["main", "topic", "origin/other/one"]));
            Assert.That((branches.Remote, branches.Default!.Name, branches.RemoteUrl), Is.EqualTo(("origin", "main", "https://x/it.git")));
            Assert.That((fork.Remote, string.Join(' ', fork.All.Select(b => b.Name))), Is.EqualTo(("glab-head", "main topic glab-head/more")));
        }
    }

    [Test]
    public void Parse_DefaultBranchIsOnlyOnTheRemote_IsFound() =>
        Assert.That(Parse("topic", Local("topic"), Remote("origin/develop"), Remote("origin/HEAD", "refs/remotes/origin/develop")).Default!.Name, Is.EqualTo("origin/develop"));

    [Test]
    public void Parse_FollowsABranchHere_CountsAsNotPublished()
    {
        var branch = Parse("topic", "refs/heads/topic\0abc\05\0refs/heads/main\0.\0refs/heads/main\0").Local.Single();

        Assert.That((branch.Upstream, branch.Remote, branch.RemoteName, branch.At.ToUnixTimeSeconds()), Is.EqualTo(((string?)null, (string?)null, (string?)null, 5L)));
    }

    private static BranchList Parse(string current, params string[] lines) => BranchReader.Parse(string.Join('\n', lines) + '\n', Remotes, current);

    private static string Local(string name, string? remote = null, string? remoteName = null) =>
        $"refs/heads/{name}\0abc\05\0{(remote == null ? "\0\0" : $"refs/remotes/{remote}/{remoteName}\0{remote}\0refs/heads/{remoteName}")}\0";

    private static string Remote(string name, string target = "") => $"refs/remotes/{name}\0abc\05\0\0\0\0{target}";
}