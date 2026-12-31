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