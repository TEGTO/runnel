using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class ScrollBarTests
{
    [Test]
    public void PositionFor_ThumbWhereItIs_GivesThePositionBack()
    {
        var bar = new ScrollBar(Track: 100, View: 100, Content: 400, Position: 150, MinThumb: 10);

        Assert.That((bar.ThumbLength, bar.PositionFor(bar.ThumbStart)), Is.EqualTo((25, 38 / 75.0 * 300)));
    }

    [TestCase(-20, 0)]
    [TestCase(500, 300)]
    public void PositionFor_PastTheEnds_StopsThere(int thumb, double expected) =>
        Assert.That(new ScrollBar(100, 100, 400, 0, 10).PositionFor(thumb), Is.EqualTo(expected));
}