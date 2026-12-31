using Runnel.Repositories;

namespace Runnel.Tests.Repositories;

public sealed class RepositoryRowsTests
{
    [Test]
    public void Build_AllKindsOfGroups_SortsPinnedNamedOwnerOther()
    {
        Repository[] all =
        [
            new(@"C:\r\loose"),
            new(@"C:\r\elsewhere", "gitlab.example/team"),
            new(@"C:\r\zeta", "github.com/team"),
            new(@"C:\r\Alpha", "github.com/team"),
            new(@"C:\r\named", "github.com/team", "Work"),
            new(@"C:\r\top", "github.com/team", "Work", IsPinned: true),
        ];

        Assert.That(Titles(all), Is.EqualTo(["Pinned", "-top", "Work", "-named", "team", "-Alpha", "-zeta", "Other", "-elsewhere", "-loose"]));
    }

    [Test]
    public void Build_ManyRepositories_ShowsTheThreeOpenedLastWithoutTheCurrentOne()
    {
        var all = Enumerable.Range(0, 8).Select(i => new Repository($@"C:\r\r{i}", OpenedAt: i)).ToArray();

        Assert.That(Titles(all, current: @"C:\r\r7").Take(5), Is.EqualTo(["Recent", "-r6", "-r5", "-r4", "Other"]));
    }

    [TestCase(0, new[] { "Other" })]
    [TestCase(1, new[] { "Recent", "-r7", "Other" })]
    public void Build_OtherNumberOfRecentOnes_ShowsThatMany(int recent, string[] expected)
    {
        var all = Enumerable.Range(0, 8).Select(i => new Repository($@"C:\r\r{i}", OpenedAt: i + 1)).ToArray();

        Assert.That(RepositoryRows.Build(all, string.Empty, null, recent: recent).Take(expected.Length).Select(r => (r.Repository == null ? string.Empty : "-") + r.Title), Is.EqualTo(expected));
    }

    [TestCase("app", new[] { "Other", "-MyApp" })]
    [TestCase("mya", new[] { "Other", "-MyApp" })]
    [TestCase("mpp", new[] { "Other", "-MyApp" })]
    [TestCase("xyz", new string[0])]
    public void Build_Filter_FindsPartsAndThenLettersInOrder(string filter, string[] expected) =>
        Assert.That(Titles([new(@"C:\r\MyApp"), new(@"C:\r\server")], filter), Is.EqualTo(expected));

    [TestCase("", new[] { "Other" })]
    [TestCase("app", new[] { "Other", "-MyApp" })]
    public void Build_ClosedGroup_ShowsOnlyItsNameUntilSomethingIsLookedFor(string filter, string[] expected) =>
        Assert.That(Titles([new(@"C:\r\MyApp"), new(@"C:\r\server")], filter, closed: "Other"), Is.EqualTo(expected));

    [Test]
    public void Build_SameNameTwice_TellsTheirFoldersApart()
    {
        var rows = RepositoryRows.Build([new(@"C:\one\app"), new(@"C:\two\app"), new(@"C:\two\other")], string.Empty, null);

        Assert.That(rows.Skip(1).Select(r => r.Prefix), Is.EqualTo([@"one\", @"two\", string.Empty]));
    }

    private static string[] Titles(IReadOnlyList<Repository> all, string filter = "", string? current = null, string closed = "") =>
        [.. RepositoryRows.Build(all, filter, current, new HashSet<string> { closed }).Select(r => (r.Repository == null ? string.Empty : "-") + r.Title)];
}