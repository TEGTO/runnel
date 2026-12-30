using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class AgoTests
{
    [TestCase(0, "just now")]
    [TestCase(1, "1 minute ago")]
    [TestCase(59, "59 minutes ago")]
    [TestCase(60, "1 hour ago")]
    [TestCase(23 * 60, "23 hours ago")]
    [TestCase(24 * 60, "yesterday")]
    [TestCase(3 * 24 * 60, "3 days ago")]
    [TestCase(-5, "just now")]
    public void Text_MinutesInThePast_IsInWords(int minutes, string expected)
    {
        var now = DateTimeOffset.Now;

        Assert.That(Ago.Text(now.AddMinutes(-minutes), now), Is.EqualTo(expected));
    }

    [Test]
    public void Text_LongAgo_IsTheDate()
    {
        var at = new DateTimeOffset(new DateTime(2026, 3, 9, 12, 0, 0, DateTimeKind.Local));

        Assert.That(Ago.Text(at, at.AddDays(31)), Is.EqualTo("Mar 9, 2026"));
    }
}