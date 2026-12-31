using Runnel.Repositories;

namespace Runnel.Tests.Repositories;

public sealed class RepositoryBookTests
{
    private static readonly Repository One = new(@"C:\r\one", "gitlab.example/team", "Work", IsPinned: true, OpenedAt: 5);

    private readonly List<IReadOnlyList<Repository>> _saved = [];
    private RepositoryBook _book = null!;

    [SetUp]
    public void SetUp()
    {
        _saved.Clear();
        _book = new RepositoryBook([One], all => _saved.Add([.. all]));
    }

    [Test]
    public void Add_KnownAndNew_AddsOnlyTheNewOne()
    {
        _book.Add([new Repository(@"c:\R\ONE"), new Repository(@"C:\r\two")]);

        Assert.That(_saved.Single().Select(r => r.Path), Is.EqualTo([@"C:\r\one", @"C:\r\two"]));
    }

    [Test]
    public void Replace_MovedOntoAnotherOne_KeepsOne()
    {
        _book.Add([new Repository(@"C:\r\two")]);

        _book.Replace(One.Path, One with { Path = @"C:\r\TWO" });

        Assert.That(_book.All, Is.EqualTo([One with { Path = @"C:\r\TWO" }]));
    }

    [Test]
    public void Remove_InAnotherCase_RemovesIt()
    {
        _book.Remove(@"c:\r\ONE");

        Assert.That((_book.All.Count, _saved.Count, _book.Find(One.Path)), Is.EqualTo((0, 1, (Repository?)null)));
    }

    [Test]
    public void Serialize_ReadBack_IsTheSame()
    {
        Repository[] all = [One, new(@"C:\r\ünï", Summary: "half \"written\"", Description: "two\nlines") { NewTags = ["v1"], CoAuthors = "Ada <ada@example.com>", Editor = "Zed" }];

        Assert.That(RepositoryBook.Serialize(RepositoryBook.Deserialize(RepositoryBook.Serialize(all))), Is.EqualTo(RepositoryBook.Serialize(all)).And.Contains("v1").And.Contains("ada@").And.Contains("Zed"));
    }

    [TestCase("{}")]
    [TestCase("""[1, {}, { "Path": "" }, { "Path": 3 }]""")]
    public void Deserialize_WrongValues_LeavesThemOut(string text) => Assert.That(RepositoryBook.Deserialize(text), Is.Empty);
}