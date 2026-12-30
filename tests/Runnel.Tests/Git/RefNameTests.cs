using Runnel.Git;

namespace Runnel.Tests.Git;

public sealed class RefNameTests
{
    [TestCase("feature/login", "feature/login")]
    [TestCase("  my new branch ", "my-new-branch")]
    [TestCase("a  ~^: b", "a-b")]
    [TestCase("--force", "force")]
    [TestCase("a..b", "a.-b")]
    [TestCase("/a//b/", "a/-b")]
    [TestCase("a/.hidden", "a/-hidden")]
    [TestCase("x@{1}", "x@-1}")]
    [TestCase("ends.lock", "ends-lock")]
    [TestCase("ends.", "ends")]
    [TestCase("ünï/日本", "ünï/日本")]
    [TestCase("???", "")]
    public void For_TypedText_BecomesANameGitAllows(string typed, string expected) => Assert.That(RefName.For(typed), Is.EqualTo(expected));
}