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
            new(@"C:\r\zeta", "gitlab.example/team"),
            new(@"C:\r\Alpha", "gitlab.example/team"),
            new(@"C:\r\named", "gitlab.example/team", "Work"),
            new(@"C:\r\top", "gitlab.example/team", "Work", IsPinned: true),
        ];

        Assert.That(Titles(all), Is.EqualTo(["Pinned", "-top", "Work", "-named", "gitlab.example/team", "-Alpha", "-zeta", "Other", "-loose"]));
    }

    [Test]
    public void Build_ManyRepositories_ShowsTheThreeOpenedLastWithoutTheCurrentOne()
    {
        var all = Enumerable.Range(0, 8).Select(i => new Repository($@"C:\r\r{i}", OpenedAt: i)).ToArray();

        Assert.That(Titles(all, current: @"C:\r\r7").Take(5), Is.EqualTo(["Recent", "-r6", "-r5", "-r4", "Other"]));
    }

    [TestCase("app", new[] { "Other", "-MyApp" })]
    [TestCase("mya", new[] { "Other", "-MyApp" })]
    [TestCase("mpp", new[] { "Other", "-MyApp" })]
    [TestCase("xyz", new string[0])]
    public void Build_Filter_FindsPartsAndThenLettersInOrder(string filter, string[] expected) =>
        Assert.That(Titles([new(@"C:\r\MyApp"), new(@"C:\r\server")], filter), Is.EqualTo(expected));

    [Test]
    public void Build_SameNameTwice_TellsTheirFoldersApart()
    {
        var rows = RepositoryRows.Build([new(@"C:\one\app"), new(@"C:\two\app"), new(@"C:\two\other")], string.Empty, null);

        Assert.That(rows.Skip(1).Select(r => r.Prefix), Is.EqualTo([@"one\", @"two\", string.Empty]));
    }

    private static string[] Titles(IReadOnlyList<Repository> all, string filter = "", string? current = null) =>
        [.. RepositoryRows.Build(all, filter, current).Select(r => (r.Repository == null ? string.Empty : "-") + r.Title)];
}