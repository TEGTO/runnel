using Runnel.Git;
using Runnel.History;

namespace Runnel.Tests.History;

public sealed class CommitGraphTests
{
    [Test]
    public void Add_StraightHistory_StaysInOneLane()
    {
        var rows = Rows("c b", "b a", "a");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.Select(r => (r.Lane, r.Lanes)), Is.All.EqualTo((0, 1)));
            Assert.That((rows[0].Above.Length, rows[1].Above.Length, rows[2].Below.Length), Is.EqualTo((0, 1, 0)));
        }
    }

    [Test]
    public void Add_MergedBranch_LeavesAndComesBack()
    {
        var rows = Rows("m a b", "b base", "a base", "base");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.Select(r => r.Lane), Is.EqualTo([0, 1, 0, 0]));
            Assert.That(Moves(rows[0].Below), Is.EqualTo("0-0 0-1"));
            Assert.That(Moves(rows[2].Below), Is.EqualTo("1-1 0-0"));
            Assert.That(Moves(rows[3].Above), Is.EqualTo("0-0 1-0"));
        }
    }

    [Test]
    public void Add_TwoTips_JoinAtTheirCommonCommit()
    {
        var rows = Rows("x base", "y base", "base");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.Select(r => r.Lane), Is.EqualTo([0, 1, 0]));
            Assert.That(rows[0].Color, Is.Not.EqualTo(rows[1].Color));
            Assert.That(Moves(rows[1].Below), Is.EqualTo("0-0 1-1"));
        }
    }

    [Test]
    public void Add_LaneThatIsFreeAgain_IsUsedForTheNextBranch() =>
        Assert.That(Rows("m2 m1 b2", "b2 m1", "m1 a b1", "b1 a", "a").Select(r => r.Lane), Is.EqualTo([0, 1, 0, 1, 0]));

    [Test]
    public void Add_EveryLine_GoesOnInTheNextRow()
    {
        var rows = Rows("t e", "m a b c", "c a", "b a", "e d", "a d", "d");

        for (var i = 1; i < rows.Count; i++)
        {
            Assert.That(rows[i].Above.Select(l => (l.From, l.Color)).Order(), Is.EqualTo(rows[i - 1].Below.Select(l => (l.To, l.Color)).Distinct().Order()));
        }
    }

    private static string Moves(IEnumerable<GraphLine> lines) => string.Join(' ', lines.Select(l => $"{l.From}-{l.To}"));

    private static List<GraphRow> Rows(params string[] commits)
    {
        var graph = new CommitGraph();
        return [.. commits.Select(c => c.Split(' ')).Select(c => graph.Add(new Commit(c[0], c[1..], "a", "a", default, c[0])))];
    }
}