using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class RowListTests
{
    private RowList _rows = null!;

    [SetUp]
    public void SetUp()
    {
        _rows = new RowList();
        _rows.Layout(count: 100, rowHeight: 20, view: 90);
    }

    [Test]
    public void Visible_ScrolledHalfARow_IncludesBothPartlyVisibleRows()
    {
        _rows.ScrollTo(30);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_rows.Visible, Is.EqualTo((1, 5)));
            Assert.That(_rows.Top(1), Is.EqualTo(-10));
            Assert.That(_rows.RowAt(10), Is.EqualTo(2));
            Assert.That(_rows.RowAt(-1), Is.Null);
        }
    }

    [Test]
    public void RowAt_BelowTheLastRow_IsNone()
    {
        _rows.Layout(count: 2, rowHeight: 20, view: 90);

        Assert.That(_rows.RowAt(41), Is.Null);
    }

    [TestCase(2, 0)]
    [TestCase(4, 10)]
    [TestCase(99, 1910)]
    public void Reveal_FromTheTop_ScrollsNoFurtherThanNeeded(int row, double y)
    {
        _rows.Reveal(row);

        Assert.That(_rows.Y, Is.EqualTo(y));
    }

    [Test]
    public void Reveal_RowAbove_BecomesTheFirst()
    {
        _rows.ScrollTo(1000);

        _rows.Reveal(3);

        Assert.That(_rows.Y, Is.EqualTo(60));
    }

    [Test]
    public void Layout_OtherRowHeight_KeepsTheSameRowsInView()
    {
        _rows.ScrollTo(400);

        _rows.Layout(count: 100, rowHeight: 40, view: 90);

        Assert.That(_rows.Visible.First, Is.EqualTo(20));
    }

    [Test]
    public void ScrollBar_LongList_ReachesTheEndWithTheLastRow()
    {
        _rows.ScrollTo(double.MaxValue);

        var bar = _rows.ScrollBar(minThumb: 24);

        Assert.That((bar.Needed, bar.ThumbLength, bar.ThumbStart), Is.EqualTo((true, 24, 66)));
    }

    // Headings are at 0 and 5; five rows fit.
    [TestCase(Keyboard.Down, 4, 6)]
    [TestCase(Keyboard.Up, 6, 4)]
    [TestCase(Keyboard.Up, 1, 1)]
    [TestCase(Keyboard.Down, 9, 9)]
    [TestCase(Keyboard.Home, 7, 1)]
    [TestCase(Keyboard.End, 1, 9)]
    [TestCase(Keyboard.PageDown, 1, 6)]
    [TestCase(Keyboard.PageUp, 9, 4)]
    [TestCase(Keyboard.Down, -1, 1)]
    [TestCase(Keyboard.Space, 3, null)]
    public void Step_FromARow_SkipsHeadings(int key, int from, int? expected)
    {
        _rows.Layout(count: 10, rowHeight: 20, view: 100);

        Assert.That(_rows.Step(key, from, 10, i => i % 5 != 0), Is.EqualTo(expected));
    }

    [Test]
    public void Step_NoRows_IsNothing() => Assert.That(_rows.Step(Keyboard.Down, -1, 0), Is.Null);
}