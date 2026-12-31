using Runnel.People;

namespace Runnel.Tests.People;

public sealed class TrailersTests
{
    private static readonly Person Ada = new("Ada", "ada@example.com");
    private static readonly Person Bob = new("Bob", "bob@example.com");

    [TestCase("Text.\n\nCo-Authored-By: Ada <ada@example.com>\nco-authored-by: Bob <bob@example.com>\n", "Text.", 2)]
    [TestCase("Text.\n\nSigned-off-by: X <x@example.com>\nCo-Authored-By: Ada <ada@example.com>", "Text.\n\nSigned-off-by: X <x@example.com>", 1)]
    [TestCase("Co-Authored-By: Ada <ada@example.com>\nCo-Authored-By: Ada <ADA@example.com>", "", 1)]
    [TestCase("They wrote\nCo-Authored-By: Ada <ada@example.com>\nin the middle.", "They wrote\nCo-Authored-By: Ada <ada@example.com>\nin the middle.", 0)]
    [TestCase("Co-Authored-By: Ada <ada@example.com>\n\nText.", "Co-Authored-By: Ada <ada@example.com>\n\nText.", 0)]
    [TestCase("Co-Authored-By: nobody", "Co-Authored-By: nobody", 0)]
    [TestCase("Example:\n\n    foo()", "Example:\n\n    foo()", 0)]
    [TestCase("", "", 0)]
    public void Split_Message_TakesTheCoAuthorsAtItsEnd(string message, string text, int people)
    {
        var (rest, found) = Trailers.Split(message);

        Assert.That((rest, found.Count), Is.EqualTo((text, people)));
    }

    [TestCase("fix: a", "fix: a\n\n")]
    [TestCase("fix: a\n\nText.\n", "fix: a\n\nText.\n\n")]
    [TestCase("a\n\nExample:\n\n    foo()\n    bar()", "a\n\nExample:\n\n    foo()\n    bar()\n\n")]
    [TestCase("a\n\nCloses:#1", "a\n\nCloses:#1\n")]
    [TestCase("fix: a\n\nSigned-off-by: X <x@example.com>", "fix: a\n\nSigned-off-by: X <x@example.com>\n")]
    public void Append_CoAuthors_StandWithTheOtherTrailers(string message, string expected) =>
        Assert.That(Trailers.Append(message, [Ada, Bob]), Is.EqualTo(expected + "Co-Authored-By: Ada <ada@example.com>\nCo-Authored-By: Bob <bob@example.com>"));

    [Test]
    public void Append_Nobody_LeavesTheMessageAsItIs() => Assert.That(Trailers.Append("a\n\nb\n", []), Is.EqualTo("a\n\nb\n"));
}