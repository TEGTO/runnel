using Runnel.Changes;
using Runnel.Diff;
using Runnel.Git;
using Runnel.Native;
using Runnel.Window;
using System.Drawing;
using Windows.Win32;

namespace Runnel.Integration.Tests.Changes;

public sealed class ChangesViewTests
{
    private static readonly Rectangle Area = new(0, 28, 900, 500);

    private TextPainter _text = null!;
    private TextPainter _code = null!;
    private ChangesView _view = null!;

    [SetUp]
    public void SetUp()
    {
        (_text, _code) = (new TextPainter(1), new TextPainter(1, TextPainter.Code));
        _view = new ChangesView((_, _) => { }) { Status = new RepositoryStatus("1", "main", null, 0, 0, [new ChangedFile("a.txt", ChangeKind.Modified)]) };
        _view.Diff.Diff = DiffParser.Parse("@@ -1,99 +1,100 @@\n" + string.Concat(Enumerable.Range(0, 99).Select(i => $" \tline {i}\n")) + "+added\n");
    }

    [TearDown]
    public void TearDown()
    {
        _text.Dispose();
        _code.Dispose();
    }

    [Test]
    public void DrawDiff_AfterScrollingHalfARow_LooksLikeAFullyDrawnFrame()
    {
        using var scrolled = Empty();
        using var complete = Empty();
        _view.Draw(On(scrolled), Area);
        var before = Drawn(scrolled);

        _view.ScrollDiff(130);
        _view.DrawDiff(On(scrolled));
        _view.Draw(On(complete), Area);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Drawn(scrolled).SequenceEqual(Drawn(complete)), Is.True);
            Assert.That(Drawn(scrolled).SequenceEqual(before), Is.False);
        }
    }

    [Test]
    public void DrawDiff_NoteInsteadOfLines_LeavesNothingOfTheLinesBefore()
    {
        using var changed = Empty();
        using var complete = Empty();
        _view.Draw(On(changed), Area);

        _view.Diff.Diff = FileDiff.Only("This binary file has changed.");
        _view.DrawDiff(On(changed));
        _view.Draw(On(complete), Area);

        Assert.That(Drawn(changed).SequenceEqual(Drawn(complete)), Is.True);
    }

    private static uint[] Drawn(DibSurface frame)
    {
        _ = PInvoke.GdiFlush();
        return frame.Pixels().ToArray();
    }

    private Canvas On(DibSurface frame) => new(frame, 1, Palette.Dark, _text, _code);

    private static DibSurface Empty()
    {
        var frame = new DibSurface(new Size(900, 528));
        frame.Fill(new Rectangle(0, 0, 900, 528), Palette.Dark.Background);
        return frame;
    }
}