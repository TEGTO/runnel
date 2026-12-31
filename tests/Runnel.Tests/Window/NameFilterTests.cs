using Runnel.Window;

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
}