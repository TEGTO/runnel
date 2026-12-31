using Runnel.Git;

namespace Runnel.Tests.Git;

public sealed class RebasePlanTests
{
    private static readonly string[] Rows = ["e", "d", "c", "b", "a"];

    [TestCase("b d", "b", "a", "pick b|fixup d|exec|pick c|pick e")]
    [TestCase("e d", "d", "c", "pick d|fixup e|exec")]
    [TestCase("a e", "a", null, "pick a|fixup e|exec|pick b|pick c|pick d")]
    [TestCase("b", "d", "a", "pick c|pick b|fixup d|exec|pick e")]
    public void Squash_SomeCommits_AreJoinedAtTheTarget(string squashed, string target, string? start, string expected)
    {
        var plan = RebasePlan.Squash(Rows, squashed.Split(' ').ToHashSet(), target);

        Assert.That((plan.Base, Steps(plan)), Is.EqualTo((start, expected)));
    }

    [TestCase("b", 0, "a", "pick c|pick d|pick e|pick b")]
    [TestCase("e d", 4, "a", "pick d|pick e|pick b|pick c")]
    [TestCase("e", 5, null, "pick e|pick a|pick b|pick c|pick d")]
    [TestCase("c", 1, "b", "pick d|pick c|pick e")]
    public void Move_SomeCommits_AreAtTheNewPlace(string moved, int at, string? start, string expected)
    {
        var plan = RebasePlan.Move(Rows, moved.Split(' ').ToHashSet(), at);

        Assert.That((plan.Base, Steps(plan)), Is.EqualTo((start, expected)));
    }

    [TestCase(2)]
    [TestCase(3)]
    public void Move_ToWhereItIs_IsEmpty(int at) => Assert.That(RebasePlan.Move(Rows, new HashSet<string> { "c" }, at).IsEmpty, Is.True);

    private static string Steps(RebasePlan plan) => string.Join('|', plan.Write("message").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.StartsWith("exec", StringComparison.Ordinal) ? "exec" : l));
}