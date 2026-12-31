using Runnel.Diff;

namespace Runnel.Tests.Diff;

public sealed class CodeTextTests
{
    // Letters are 10 wide, and the wide ones 17.
    private static readonly CodeText Code = new(10, _ => 17);

    [TestCase("", "")]
    [TestCase("abcde", "abcde")]
    [TestCase("abcdefg", "abcde|fg")]
    [TestCase("a\tbcd", "a\tb|cd")]
    [TestCase("漢字漢字", "漢字|漢字")]
    [TestCase("a\U0001F600\U0001F600\U0001F600", "a\U0001F600\U0001F600|\U0001F600")]
    public void Row_TextInRowsOf50_BreaksAtAnyLetter(string text, string expected)
    {
        var rows = new List<string>();
        for (var at = 0; rows.Count < Code.CountRows(text, 50); at += rows[^1].Length)
        {
            rows.Add(text[at..Code.End(text, at, 50)]);
        }

        Assert.That(string.Join('|', rows), Is.EqualTo(expected));
    }

    [Test]
    public void CountRows_NoRoomAtAll_HasOneLetterInEach() => Assert.That((Code.CountRows("abc", 0), Code.CountRows("漢字", 0)), Is.EqualTo((3, 2)));

    [TestCase("abc", 14, 1)]
    [TestCase("abc", 15, 2)]
    [TestCase("abc", 99, 3)]
    [TestCase("\tb", 21, 1)]
    [TestCase("\tb", 19, 0)]
    public void PlaceAt_Point_IsTheNearestOne(string text, int x, int expected) => Assert.That(Code.PlaceAt(text, x), Is.EqualTo(expected));

    [Test]
    public void WidthTo_TabAndWideLetter_CountsThem() => Assert.That((Code.WidthTo("a"), Code.WidthTo("a\t"), Code.WidthTo("a\t漢")), Is.EqualTo((10, 40, 57)));
}