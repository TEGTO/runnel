using Runnel.Changes;
using Runnel.Git;

namespace Runnel.Tests.Changes;

public sealed class ChangeRowsTests
{
    private static readonly ChangedFile[] Files = [.. new[] { "lib/one/two/b.cs", "a.txt", "src/App.cs", "src/deep/x.cs", "src-old/y.cs", "Zed.txt", "lib/one/two/A.cs" }.Select(p => new ChangedFile(p, ChangeKind.Modified))];

    [Test]
    public void Build_List_KeepsTheOrderOfTheFiles()
    {
        var rows = ChangeRows.Build(Files, string.Empty, null);

        Assert.That(rows.Rows.Select(r => r.Name), Is.EqualTo(Files.Select(f => f.Path)));
    }

    [Test]
    public void Build_Tree_HasFoldersFirstAndJoinsThoseWithNothingElse()
    {
        Assert.That(Drawn(string.Empty), Is.EqualTo(["lib/one/two (2)", " A.cs", " b.cs", "src (2)", " deep (1)", "  x.cs", " App.cs", "src-old (1)", " y.cs", "a.txt", "Zed.txt"]));
    }

    [Test]
    public void Build_ClosedFolder_HidesItsFilesButKnowsThem()
    {
        var rows = ChangeRows.Build(Files, string.Empty, new HashSet<string> { "src" });
        var folder = rows.Rows[rows.IndexOf("\0src")];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.IndexOf("src/App.cs"), Is.EqualTo(-1));
            Assert.That(rows.FilesOf(folder).Select(f => f.Path), Is.EqualTo(["src/deep/x.cs", "src/App.cs"]));
            Assert.That(rows.Files, Has.Count.EqualTo(Files.Length));
        }
    }

    [TestCase(@"SRC\", new[] { "src (2)", " deep (1)", "  x.cs", " App.cs", "src-old (1)", " y.cs" })]
    [TestCase(" zed ", new[] { "Zed.txt" })]
    [TestCase("nothing like it", new string[0])]
    public void Build_FilteredTree_OpensClosedFoldersToo(string filter, string[] expected)
    {
        Assert.That(Drawn(filter, "src"), Is.EqualTo(expected));
    }

    [Test]
    public void Build_FilterMatchesOnlyTheLetters_ListsTheFileAfterThoseWithTheText()
    {
        ChangedFile[] files = [Changed("tests/Acme.GenericModule.Tests/Acme.GenericModule.Tests.csproj"), Changed("tests/data/cross-module-leak.json"), Changed("src/Other.cs")];

        Assert.That(ChangeRows.Build(files, "cross-module", null).Files, Is.EqualTo([files[1], files[0]]));
    }

    [Test]
    public void Build_FilterMatchesTheOldName_ShowsTheRenamedFile()
    {
        var rows = ChangeRows.Build([new ChangedFile("new.txt", ChangeKind.Renamed, OldPath: "old.txt")], "old", null);

        Assert.That(rows.Files, Has.Count.EqualTo(1));
    }

    [Test]
    public void Build_FolderWithARepositoryOfItsOwn_IsAFileOfTheTree()
    {
        var rows = ChangeRows.Build([new ChangedFile("tools/nested/", ChangeKind.New)], string.Empty, new HashSet<string>());

        Assert.That(rows.Rows.Select(r => (r.Name, r.File != null)), Is.EqualTo([("tools", false), ("nested", true)]));
    }

    private static ChangedFile Changed(string path) => new(path, ChangeKind.Modified);

    private static IEnumerable<string> Drawn(string filter, params string[] closed) =>
        ChangeRows.Build(Files, filter, closed.ToHashSet()).Rows.Select(r => new string(' ', r.Depth) + r.Name + (r.File == null ? $" ({r.Count})" : string.Empty));
}