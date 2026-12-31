using Runnel.Diff;
using Runnel.Native;
using Runnel.Syntax;
using Runnel.Window;
using System.Drawing;

namespace Runnel.Integration.Tests.Diff;

// The view on a frame of its own, without a window.
public sealed class DiffViewTests
{
    private const string Pairs = "@@ -1,4 +1,4 @@\n a\n-one b\n-c\n+two b\n+e\n f\n";
    private const string Middle = "@@ -50,3 +50,3 @@\n line 50\n-old\n+line 51\n line 52\n";
    // A handle, two numbers and a tick, and the mark before the code.
    private const int Code = 16 + 88 + 30;
    // The same for the new version, right of the middle.
    private const int NewCode = 408 + 53 + 30;

    private static readonly Rectangle Area = new(0, 0, 800, 400);

    private readonly DibSurface _frame = new(Area.Size);
    private readonly Fonts _fonts = new(1);
    private DiffOptions _options = new();
    private DiffView _view = null!;
    private Canvas _canvas = null!;
    private string? _copied;
    private int _asked;

    private int Cell => _fonts.Code.Measure("0");

    [SetUp]
    public void SetUp()
    {
        (_options, _copied, _asked) = (new DiffOptions(), null, 0);
        _view = new DiffView(new DiffActions { Options = () => _options, Copy = text => _copied = text, AskForWhitespace = () => _asked++ });
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        _fonts.Dispose();
        _frame.Dispose();
    }

    [Test]
    public void Numbers_DraggedBesideEachOther_ChooseOnlyThatVersion()
    {
        _options = new DiffOptions { IsSplit = true };
        Show(Pairs);

        Drag(new Point(350, 50), new Point(350, 70));

        Assert.That(Enumerable.Range(0, 7).Where(_view.Choice!.Has), Is.EqualTo([4, 5]));
    }

    [Test]
    public void Bar_ClickedBesideEachOther_LeavesTheWholeBlockOut()
    {
        _options = new DiffOptions { IsSplit = true };
        Show(Pairs);

        Click(new Point(400, 70));

        Assert.That(_view.Choice!.State, Is.EqualTo(TickState.Off));
    }

    [Test]
    public void Text_Dragged_IsCopiedWithoutMarks()
    {
        Show(Pairs);

        Drag(new Point(Code + (4 * Cell), 50), new Point(Code + (3 * Cell), 90));
        _view.CopySelection();

        Assert.That(_copied, Is.EqualTo("b\r\nc\r\ntwo"));
    }

    [TestCase(30, "a\r\none b\r\nc\r\nf")]
    [TestCase(NewCode, "a\r\ntwo b\r\ne\r\nf")]
    public void SelectAll_BesideEachOther_StaysInTheClickedVersion(int x, string expected)
    {
        _options = new DiffOptions { IsSplit = true };
        Show(Pairs);

        Click(new Point(x, 30));
        _view.SelectAll();

        Assert.That(_view.SelectedText, Is.EqualTo(expected));
    }

    [Test]
    public void Text_ClickedTwice_SelectsTheWord()
    {
        Show(Pairs);

        Click(new Point(Code + Cell, 50));
        Click(new Point(Code + Cell, 50));

        Assert.That((_view.SelectedText, _view.IsActive), Is.EqualTo(("one", true)));
    }

    [Test]
    public void Leave_AfterSelecting_SelectsNothing()
    {
        Show(Pairs);
        Click(new Point(Code, 50));
        _view.SelectAll();

        _view.Leave();

        Assert.That((_view.HasSelection, _view.IsActive), Is.EqualTo((false, false)));
    }

    [Test]
    public void Buttons_BesideTheHeader_ShowMoreLinesOnceTheFileIsThere()
    {
        var diff = Show(Middle);
        var before = _view.Rows.Count;
        Click(new Point(50, 10));
        var without = _view.Rows.Count;
        Read(diff);

        Click(new Point(50, 10));
        var above = _view.Rows.Count;
        _view.Rows.ScrollTo(double.MaxValue);
        Click(new Point(50, 390));

        // The last row has the button for the lines below.
        Assert.That((before, without, above, _view.Rows.Count), Is.EqualTo((5, 5, 26, 46)));
    }

    [Test]
    public void ToggleWholeFile_Scrolled_KeepsTheLineAtTheTop()
    {
        var diff = Show(Middle);
        Read(diff);
        _view.ToggleWholeFile();
        Draw();
        _view.Rows.ScrollTo(50 * 20);
        var all = _view.Rows.Count;

        _view.ToggleWholeFile();
        Draw();
        var compact = _view.Rows.Y;
        _view.ToggleWholeFile();
        Draw();

        // All of it is on screen when there is little of it.
        Assert.That((all, compact, _view.Rows.Count), Is.EqualTo((102, 0.0, 102)));
    }

    [Test]
    public void Diff_ReadAgainWithOtherLines_ReturnsToTheLineInTheWholeFile()
    {
        Read(Show(Middle));
        _view.ToggleWholeFile();
        Draw();
        _view.Rows.ScrollTo(60 * 20);

        var changed = Show(Middle.Replace("-old", "-older"));
        Read(changed);
        Draw();

        Assert.That((_view.IsWholeFile, _view.Rows.Y), Is.EqualTo((true, 60.0 * 20)));
    }

    [Test]
    public void Diff_ReadAgainWithoutAChange_KeepsWhatIsExpanded()
    {
        Read(Show(Middle));
        Click(new Point(50, 10));
        var count = _view.Rows.Count;

        _ = Show(Middle);

        Assert.That(_view.Rows.Count, Is.EqualTo(count));
    }

    [Test]
    public void Keys_SpaceAndEnter_ChooseALineAndABlock()
    {
        Show(Pairs);
        var all = Chosen();

        Press(Keyboard.Space);
        var withoutFirst = Chosen();
        Press(Keyboard.Down, Keyboard.Space);
        var withoutSecond = Chosen();
        Press(Keyboard.Enter);

        Assert.That((all - withoutFirst, withoutFirst - withoutSecond, Chosen()), Is.EqualTo((1, 1, all)));

        int Chosen() => Enumerable.Range(0, 7).Count(_view.Choice!.Has);
    }

    [TestCase(Keyboard.Left, DiffLineKind.Deleted)]
    [TestCase(Keyboard.Right, DiffLineKind.Added)]
    public void Keys_BesideEachOther_ChooseTheVersion(int side, object left)
    {
        _options = new DiffOptions { IsSplit = true };
        var diff = Show(Pairs);

        Press(side, Keyboard.Space);

        Assert.That(Enumerable.Range(0, 7).Where(i => diff.Lines[i].Kind is DiffLineKind.Added or DiffLineKind.Deleted && !_view.Choice!.Has(i)).Select(i => (object)diff.Lines[i].Kind), Is.EqualTo([left]));
    }

    [Test]
    public void Keys_AtAHeader_ShowMoreLines()
    {
        Read(Show(Middle));
        var count = _view.Rows.Count;

        Press(Keyboard.Home, Keyboard.Enter);

        Assert.That(_view.Rows.Count, Is.EqualTo(count + 20));
    }

    [Test]
    public void Keys_WhileWhitespaceIsHidden_AskToShowIt()
    {
        _options = new DiffOptions { HidesWhitespace = true };
        Show(Pairs);
        _view.Choice = null;

        Press(Keyboard.Space);

        Assert.That(_asked, Is.EqualTo(1));
    }

    [Test]
    public void ToggleWholeFile_ThenAnotherFile_StaysOn()
    {
        Read(Show(Middle));
        _view.ToggleWholeFile();

        _view.Replace(null);
        Read(Show(Middle));

        Assert.That(_view.Rows.Count, Is.EqualTo(102));
    }

    [Test]
    public void WrapsLines_Off_LeavesTheLastLineAboveTheBar()
    {
        _options = new DiffOptions { WrapsLines = false };

        Show($"@@ -0,0 +1,100 @@\n{string.Concat(Enumerable.Repeat($"+{new string('x', 400)}\n", 100))}");
        _view.Rows.ScrollTo(int.MaxValue);
        Draw();

        Assert.That((_view.Rows.View, _view.Rows.Top(_view.Rows.Count)), Is.EqualTo((Area.Height - 10, Area.Height - 10)));
    }

    [Test]
    public void Show_ContentsOfAnotherDiff_AreNotTaken()
    {
        _ = Show(Middle);

        Assert.That(_view.Show(DiffParser.Parse(Middle), new FileContents()), Is.False);
    }

    [Test]
    public void Show_Contents_ColoursTheText()
    {
        const string Patch = "@@ -1 +1,2 @@\n int a;\n+// note\n";
        var diff = Show(Patch);
        var plain = _frame.Pixels().ToArray();

        _ = _view.Show(diff, new FileContents { New = Scanner.Read("int a;\n// note\n", Languages.Of("a.cs")) });
        Draw();

        Assert.That(_frame.Pixels().SequenceEqual(plain), Is.False);
    }

    [Test]
    public void WrapsLines_LongLine_TakesSeveralRows()
    {
        var patch = $"@@ -0,0 +1 @@\n+{new string('x', 250)}\n";
        Show(patch);
        var wrapped = _view.Rows.Count;

        _options = new DiffOptions { WrapsLines = false };
        Draw();

        var fitting = (800 - Code - 10) / Cell;
        Assert.That((wrapped, _view.Rows.Count), Is.EqualTo((1 + (int)Math.Ceiling(250.0 / fitting), 2)));
    }

    [Test]
    public void BarBelow_DraggedToTheEnd_ShowsTheEndOfTheLine()
    {
        _options = new DiffOptions { WrapsLines = false };
        Show($"@@ -0,0 +1 @@\n+{new string('x', 400)}end\n");

        Drag(new Point(5, 395), new Point(2000, 395));
        Draw();
        // The end is a letter before the edge of the code.
        Drag(new Point(799 - 12 - (4 * Cell), 30), new Point(799, 30));

        Assert.That(_view.SelectedText, Does.EndWith("end").And.Length.LessThan(8));
    }

    [TestCase("", null)]
    [TestCase("LINE 9", "1 of 11")]
    [TestCase("nothing", "No results")]
    public void Find_AnyText_SaysHowOftenItIsThere(string text, string? expected)
    {
        Read(Show(Middle));
        _view.ToggleWholeFile();
        Draw();

        _view.Find(text);

        Assert.That(_view.Found, Is.EqualTo(expected));
    }

    [Test]
    public void Find_TextFurtherDown_ScrollsThereAndBackToTheFirst()
    {
        Read(Show(Middle));
        _view.ToggleWholeFile();
        Draw();

        _view.Find("LINE 9");
        var first = _view.Rows.Visible;
        _view.Rows.ScrollTo(0);
        _view.FindNext(isBack: true);
        var (_, last) = _view.Rows.Visible;
        _view.FindNext(isBack: false);
        Draw();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo((0, 19)));
            Assert.That(last, Is.EqualTo(_view.Rows.Count - 1));
            Assert.That(_view.Rows.Visible, Is.EqualTo((0, 19)));
        }
    }

    [Test]
    public void Numbers_WhileWhitespaceIsHidden_AskForIt()
    {
        _options = new DiffOptions { HidesWhitespace = true };
        _view.Replace(DiffParser.Parse(Pairs) with { HasChoice = false });
        Draw();

        Click(new Point(50, 50));

        Assert.That(_asked, Is.EqualTo(1));
    }

    [Test]
    public void ShowDiff_LargeOne_ReadsItAgain()
    {
        var reads = 0;
        _view.Read = () => reads++;
        _view.Replace(FileDiff.Only("Too large.") with { IsHeldBack = true });
        Draw();

        Click(new Point(400, 200 + 10 + 10 + 12));

        Assert.That((reads, _view.IsForced), Is.EqualTo((1, true)));
    }

    [Test]
    public void Draw_TwoPictures_StandBesideEachOther()
    {
        var diff = FileDiff.Only("This binary file has changed.") with { IsBinary = true };
        _view.Replace(diff);
        _ = _view.Show(diff, new FileContents { OldPicture = Filled(0xFFFF0000), NewPicture = Filled(0xFF0000FF), OldSize = 1000, NewSize = 2000 });
        Draw();

        var pixels = _frame.Pixels();
        Assert.That((pixels.Contains(0xFFFF0000), pixels.LastIndexOf(0xFFFF0000) % 800 < 400, pixels.IndexOf(0xFF0000FF) % 800 > 400), Is.EqualTo((true, true, true)));

        static Picture Filled(uint color) => new(new Size(40, 30), new Size(40, 30), [.. Enumerable.Repeat(color, 40 * 30)]);
    }

    [TestCase(0, "0 B")]
    [TestCase(1023, "1023 B")]
    [TestCase(1536, "1.5 KiB")]
    [TestCase(-1234567, "-1.18 MiB")]
    public void SizeText_Bytes_IsShort(long bytes, string expected) => Assert.That(DiffView.SizeText(bytes), Is.EqualTo(expected));

    private FileDiff Show(string patch)
    {
        var diff = DiffParser.Parse(patch);
        _view.Replace(diff);
        _view.Choice = LineChoice.All(diff);
        Draw();
        return diff;
    }

    // A file of 100 lines.
    private void Read(FileDiff diff)
    {
        _ = _view.Show(diff, new FileContents { New = Scanner.Read(string.Concat(Enumerable.Range(1, 100).Select(i => $"line {i}\n")), null) });
        Draw();
    }

    private void Draw()
    {
        _frame.Pixels().Clear();
        _canvas = new Canvas(_frame, 1, Palette.Light, _fonts) { FocusedStop = 0 };
        _view.AddFocusStop(_canvas);
        _view.Draw(_canvas, Area);
        _view.AddAreas(_canvas, Area, lines => _view.Choice = lines);
    }

    private void Press(params int[] keys)
    {
        foreach (var key in keys)
        {
            Draw();
            _ = _canvas.StopKeys!(key);
        }

        Draw();
    }

    private void Click(Point at)
    {
        var area = _canvas.Areas.Last(a => a.Bounds.Contains(at));
        _ = area.Press!(at);
        area.Drop?.Invoke(at);
        Draw();
    }

    private void Drag(Point from, Point to)
    {
        _canvas.Areas.Last(a => a.Bounds.Contains(from)).Press!(from)!(to);
        Draw();
    }
}