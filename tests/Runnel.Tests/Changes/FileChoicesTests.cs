using Runnel.Changes;
using Runnel.Diff;
using Runnel.Git;

namespace Runnel.Tests.Changes;

public sealed class FileChoicesTests
{
    private static readonly ChangedFile A = new("a", ChangeKind.Modified);
    private static readonly ChangedFile B = new("b", ChangeKind.New);
    private static readonly ChangedFile[] Both = [A, B];
    private static readonly FileDiff Diff = DiffParser.Parse("@@ -1,2 +1,2 @@\n-one\n-two\n+eins\n+zwei\n");

    private FileChoices _choices = null!;

    [SetUp]
    public void SetUp() => _choices = new FileChoices();

    [Test]
    public void Chosen_NothingSaid_IsEverything()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_choices.Chosen(Both), Is.EqualTo([new ChosenFile(A, null), new ChosenFile(B, null)]));
            Assert.That(_choices.Of(Both, 0, 2), Is.EqualTo(TickState.On));
        }
    }

    [Test]
    public void Set_OneFileOff_LeavesItOutUntilItIsSetAgain()
    {
        _choices.Set([A], isChosen: false);
        var off = (_choices.Of(A), _choices.Of(Both, 0, 2), _choices.Of(Both, 0, 1), _choices.Count(Both));
        _choices.Set([A], isChosen: true);

        Assert.That((off, _choices.Count(Both)), Is.EqualTo(((TickState.Off, TickState.Some, TickState.Off, 1), 2)));
    }

    [Test]
    public void Set_SomeLines_CountsAsAFileThatIsTakenPartly()
    {
        _choices.Set(A, LineChoice.Only(Diff, [1]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((_choices.Of(A), _choices.Count(Both)), Is.EqualTo((TickState.Some, 2)));
            Assert.That(_choices.Chosen(Both)[0].Lines!.Has(1), Is.True);
        }
    }

    [Test]
    public void Set_AllOrNoLines_IsTheSameAsTheTick()
    {
        _choices.Set(A, LineChoice.None(Diff));
        var none = _choices.Of(A);
        _choices.Set(A, LineChoice.All(Diff));

        Assert.That((none, _choices.Of(A)), Is.EqualTo((TickState.Off, TickState.On)));
    }

    [Test]
    public void LinesOf_OnlyChosenLinesAreGone_LeavesNothingOfTheFile()
    {
        _choices.Set(A, LineChoice.Only(Diff, [1]));
        var newer = DiffParser.Parse("@@ -2 +1,2 @@\n-two\n+eins\n+zwei\n");

        var lines = _choices.LinesOf(A, newer);

        Assert.That((lines.State, _choices.Of(A)), Is.EqualTo((TickState.Off, TickState.Off)));
    }

    [Test]
    public void Keep_FileIsGone_ForgetsWhatWasSaidAboutIt()
    {
        _choices.Set(Both, isChosen: false);

        _choices.Keep([B]);

        Assert.That((_choices.Of(A), _choices.Of(B)), Is.EqualTo((TickState.On, TickState.Off)));
    }

    [Test]
    public void LeaveOutTheRest_FileTakenPartly_IsNotTakenAnyMore()
    {
        _choices.Set(A, LineChoice.Only(Diff, [1]));

        _choices.LeaveOutTheRest();

        Assert.That((_choices.Of(A), _choices.Of(B)), Is.EqualTo((TickState.Off, TickState.On)));
    }
}