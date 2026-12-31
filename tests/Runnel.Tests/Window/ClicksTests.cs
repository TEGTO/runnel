using Runnel.Window;
using System.Drawing;

namespace Runnel.Tests.Window;

public sealed class ClicksTests
{
    [Test]
    public void Add_FastAtOnePlace_AreCountedUntilItIsLeft()
    {
        var clicks = new Clicks();

        var counts = new[] { clicks.Add(new Point(10, 10)), clicks.Add(new Point(12, 11)), clicks.Add(new Point(10, 10)), clicks.Add(new Point(50, 10)) };

        Assert.That(counts, Is.EqualTo([1, 2, 3, 1]));
    }
}