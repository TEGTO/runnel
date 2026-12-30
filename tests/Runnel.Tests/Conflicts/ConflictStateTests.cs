using Runnel.Conflicts;
using Runnel.Git;

namespace Runnel.Tests.Conflicts;

public sealed class ConflictStateTests
{
    private static readonly Operation Merge = new(OperationKind.Merge, "main", "topic");

    [TestCase(0, false, 'U', 'U', "No conflicts remaining", 0)]
    [TestCase(1, false, 'U', 'U', "1 conflict", 1)]
    [TestCase(3, false, 'A', 'A', "3 conflicts", 1)]
    [TestCase(0, true, 'U', 'U', "Manual conflict", 1)]
    [TestCase(0, true, 'D', 'U', "File does not exist on main.", 1)]
    [TestCase(0, true, 'U', 'D', "File does not exist on topic.", 1)]
    public void TextFor_NothingChosen_SaysWhatIsLeft(int marks, bool isManual, char ours, char theirs, string text, int open)
    {
        var file = new Conflict("a", marks, isManual, ours, theirs);
        var state = new ConflictState([file], new Dictionary<string, Resolution>(), Merge);

        Assert.That((state.TextFor(file), state.Open), Is.EqualTo((text, open)));
    }

    [Test]
    public void TextFor_SideWasChosen_NamesItsBranch()
    {
        var file = new Conflict("a", 0, IsManual: true, 'U', 'D');

        Assert.That(Enum.GetValues<Resolution>().Select(r => new ConflictState([file], new Dictionary<string, Resolution> { ["a"] = r }, Merge).TextFor(file)),
            Is.EqualTo(["Using the file as it is now", "Using the modified file from main", "Leaving out this file"]));
    }

    [Test]
    public void UseText_WithAndWithoutABranch_Reads() =>
        Assert.That((ConflictState.UseText('A', "main"), ConflictState.UseText('D', "topic"), ConflictState.UseText('U', null)), Is.EqualTo(("Use the added file from main", "Do not include this file on topic", "Use the modified file")));
}