using Runnel.Native;
using Runnel.Window;
using System.Drawing;

namespace Runnel.Tests.Window;

public sealed class NameFilterTests
{
    [TestCase("", "")]
    [TestCase("branch", "0..6")]
    [TestCase("FIX", "7..10")]
    [TestCase("bx", "0..1 9..10")]
    [TestCase("xb", "")]
    public void Marks_LettersThatMatch_AreFound(string filter, string expected) =>
        Assert.That(string.Join(' ', NameFilter.Marks("branch-fix", filter)), Is.EqualTo(expected));

    [TestCase("Generic/Module.cs", "generic-module", "0..7 8..14")]
    [TestCase("module/Module.cs", "module", "7..13")]
    [TestCase("rewind/MainWindow.cs", "mw", "7..8 11..12")]
    [TestCase("a/b", "/", "1..2")]
    [TestCase("branch", "-", "")]
    public void Marks_LettersInOtherWords_AreTheClosestOnes(string name, string filter, string expected) =>
        Assert.That(string.Join(' ', NameFilter.Marks(name, filter)), Is.EqualTo(expected));

    [Test]
    public void Shorten_MiddleOfALongName_KeepsTheMarksOnTheirLetters()
    {
        using var fonts = new Fonts(1);
        using var frame = new DibSurface(new Size(1, 1));
        var canvas = new Canvas(frame, 1, Palette.Light, fonts, null);
        var path = $"tests/{new string('a', 60)}-cross-module-leak.json";

        var (name, marks) = NameFilter.Shorten(canvas, path, NameFilter.Marks(path, "cross-module"), 320, letters => ((letters + 1) / 2, path.Length - (letters / 2)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(marks.Select(m => name[m]), Is.EqualTo(["cross-module"]));
            Assert.That(NameFilter.Measure(canvas, name, marks), Is.LessThanOrEqualTo(320));
        }
    }

    [Test]
    public void Measure_LettersThatMatch_AreHeavierThanHeadings()
    {
        using var fonts = new Fonts(1);
        using var frame = new DibSurface(new Size(1, 1));

        Assert.That(NameFilter.Measure(new Canvas(frame, 1, Palette.Light, fonts, null), "branch", [0..6]), Is.GreaterThan(fonts.Bold.Measure("branch")));
    }

    [TestCase(0, 7, "4..7")]
    [TestCase(7, 10, "0..2")]
    [TestCase(9, 10, "")]
    public void Within_PartOfTheName_HasItsShareOfTheMarks(int start, int end, string expected) =>
        Assert.That(string.Join(' ', NameFilter.Within([4..9], start, end)), Is.EqualTo(expected));
}