using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class AgoTests
{
    [TestCase(0, "just now")]
    [TestCase(1, "1 minute ago")]
    [TestCase(44, "44 minutes ago")]
    [TestCase(45, "1 hour ago")]
    [TestCase(60, "1 hour ago")]
    [TestCase(23 * 60, "23 hours ago")]
    [TestCase(24 * 60, "yesterday")]
    [TestCase(3 * 24 * 60, "3 days ago")]
    [TestCase(29 * 24 * 60, "29 days ago")]
    [TestCase(31 * 24 * 60, "last month")]
    [TestCase(300 * 24 * 60, "10 months ago")]
    [TestCase(800 * 24 * 60, "2 years ago")]
    [TestCase(-5, "just now")]
    public void Text_MinutesInThePast_IsInWords(int minutes, string expected)
    {
        var now = DateTimeOffset.Now;

        Assert.That(Ago.Text(now.AddMinutes(-minutes), now), Is.EqualTo(expected));
    }

    [Test]
    public void Exact_Time_IsWrittenTheSameInEveryLanguage() =>
        Assert.That(Ago.Exact(new DateTimeOffset(new DateTime(2026, 2, 20, 16, 43, 0, DateTimeKind.Local))), Is.EqualTo("Feb 20, 2026 16:43"));
}