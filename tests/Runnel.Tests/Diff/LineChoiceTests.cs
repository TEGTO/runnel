using Runnel.Diff;

namespace Runnel.Tests.Diff;

public sealed class LineChoiceTests
{
    private static readonly FileDiff Diff = DiffParser.Parse("@@ -1,4 +1,4 @@\n-a\n+b\n same\n-c\n+d\n+e\n end\n");

    [Test]
    public void With_LinesInEitherDirection_ChangesOnlyThoseWithAChange()
    {
        var choice = LineChoice.All(Diff).With(5, 2, isChosen: false);

        Assert.That(Enumerable.Range(0, Diff.Lines.Count).Where(choice.Has), Is.EqualTo([1, 6]));
    }

    [Test]
    public void BlockAt_ALineOfIt_HasAllNeighbouringChanges()
    {
        var choice = LineChoice.All(Diff);

        Assert.That((choice.BlockAt(2), choice.BlockAt(5)), Is.EqualTo(((1, 2), (4, 6))));
    }

    [Test]
    public void StateOf_PartsOfABlock_TellsWhetherSomeOrAllAreChosen()
    {
        var choice = LineChoice.Only(Diff, [1, 2, 4]);

        Assert.That((choice.StateOf(1, 2), choice.StateOf(4, 6), choice.StateOf(5, 6), choice.State), Is.EqualTo((TickState.On, TickState.Some, TickState.Off, TickState.Some)));
    }

    [Test]
    public void MovedTo_LinesAddedAbove_LeavesTheSameTextOutAndTakesTheNewLines()
    {
        var newer = DiffParser.Parse("@@ -1,4 +1,5 @@\n+new\n-a\n+b\n same\n-c\n+d\n+e\n end\n");

        var moved = LineChoice.All(Diff).With(2, 2, isChosen: false).MovedTo(newer);

        Assert.That(Enumerable.Range(0, newer.Lines.Count).Where(i => newer.Lines[i].IsChange && !moved.Has(i)), Is.EqualTo([3]));
    }

    [Test]
    public void With_OnlyOneKind_LeavesTheOthers()
    {
        var choice = LineChoice.All(Diff).With(0, Diff.Lines.Count - 1, isChosen: false, DiffLineKind.Deleted);

        Assert.That(Enumerable.Range(0, Diff.Lines.Count).Where(choice.Has).Select(i => Diff.Lines[i].Kind).Distinct(), Is.EqualTo([DiffLineKind.Added]));
    }
}