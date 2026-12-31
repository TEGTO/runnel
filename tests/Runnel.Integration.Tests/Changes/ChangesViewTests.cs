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
    private static readonly Rectangle Area = new(0, 78, 900, 450);

    private Fonts _fonts = null!;
    private ChangesView _view = null!;

    [SetUp]
    public void SetUp()
    {
        _fonts = new Fonts(1);
        _view = new ChangesView(new ChangesActions()) { Status = new RepositoryStatus("1", "main", null, 0, 0, [new ChangedFile("a.txt", ChangeKind.Modified)]) };
        _view.Diff.Replace(DiffParser.Parse("@@ -1,99 +1,100 @@\n" + string.Concat(Enumerable.Range(0, 99).Select(i => $" \tline {i}\n")) + "+added\n"));
    }

    [TearDown]
    public void TearDown()
    {
        _fonts.Dispose();
        _view.Dispose();
    }

    [Test]
    public void DrawDiff_AfterScrollingHalfARow_LooksLikeAFullyDrawnFrame()
    {
        using var scrolled = Empty();
        using var complete = Empty();
        _view.Draw(On(scrolled), Area, 250);
        var before = Drawn(scrolled);

        _view.ScrollDiff(130);
        _view.DrawDiff(On(scrolled), isScrolled: false);
        _view.Draw(On(complete), Area, 250);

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
        _view.Draw(On(changed), Area, 250);

        _view.Diff.Replace(FileDiff.Only("This binary file has changed."));
        var hasOtherTools = _view.Diff.HasOtherTools;
        _view.DrawDiff(On(changed), isScrolled: false);
        _view.Draw(On(complete), Area, 250);

        // The button above goes away with the lines, and then the whole window is drawn anyway.
        Assert.That((hasOtherTools, Below(changed).SequenceEqual(Below(complete))), Is.EqualTo((true, true)));
    }

    private static IEnumerable<uint> Below(DibSurface frame) => Drawn(frame).Skip(900 * (78 + 30));

    private static uint[] Drawn(DibSurface frame)
    {
        _ = PInvoke.GdiFlush();
        return frame.Pixels().ToArray();
    }

    private Canvas On(DibSurface frame) => new(frame, 1, Palette.Dark, _fonts);

    private static DibSurface Empty()
    {
        var frame = new DibSurface(new Size(900, 528));
        frame.Fill(new Rectangle(0, 0, 900, 528), Palette.Dark.Background);
        return frame;
    }
}