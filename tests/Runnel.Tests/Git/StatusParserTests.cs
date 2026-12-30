using Runnel.Git;

namespace Runnel.Tests.Git;

public sealed class StatusParserTests
{
    private const string Hashes = "N... 100644 100644 100644 1111111 2222222";

    [Test]
    public void Parse_BranchWithUpstream_ReadsWhereItStands()
    {
        var status = Parse("# branch.oid abc123", "# branch.head feature/a b", "# branch.upstream origin/main", "# branch.ab +3 -12");

        Assert.That((status.Head, status.Branch, status.Upstream, status.Ahead, status.Behind), Is.EqualTo(("abc123", "feature/a b", "origin/main", 3, 12)));
    }

    [Test]
    public void Parse_DetachedBeforeTheFirstCommit_HasNeitherHeadNorBranch()
    {
        var status = Parse("# branch.oid (initial)", "# branch.head (detached)");

        Assert.That((status.Head, status.Branch, status.Files), Is.EqualTo(((string?)null, (string?)null, Array.Empty<ChangedFile>())));
    }

    [TestCase("M.", ExpectedResult = "Modified")]
    [TestCase(".M", ExpectedResult = "Modified")]
    [TestCase(".T", ExpectedResult = "Modified")]
    [TestCase("A.", ExpectedResult = "New")]
    [TestCase("AM", ExpectedResult = "New")]
    [TestCase(".A", ExpectedResult = "New")]
    [TestCase("D.", ExpectedResult = "Deleted")]
    [TestCase("MD", ExpectedResult = "Deleted")]
    [TestCase("AD", ExpectedResult = null)]
    public string? Parse_StagedAndUnstagedChange_ShowsThemAsOne(string code) =>
        Parse($"1 {code} {Hashes} a file.txt").Files.SingleOrDefault()?.Kind.ToString();

    [TestCase("R.", "new name.txt", "Renamed", "old name.txt")]
    [TestCase("RD", "old name.txt", "Deleted", null)]
    [TestCase("C.", "new name.txt", "New", null)]
    public void Parse_RenameOrCopy_TakesTheOldPathFromTheNextEntry(string code, string path, string kind, string? oldPath)
    {
        var files = Parse($"2 {code} {Hashes} R100 new name.txt", "old name.txt", "? z.txt").Files;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((files[0].Path, files[0].Kind.ToString(), files[0].OldPath), Is.EqualTo((path, kind, oldPath)));
            Assert.That(files[1], Is.EqualTo(new ChangedFile("z.txt", ChangeKind.New, IsTracked: false)));
        }
    }

    [Test]
    public void Parse_Conflict_IsConflicted() =>
        Assert.That(Parse("u UU N... 100644 100644 100644 100644 1 2 3 both sides.txt").Files, Is.EqualTo([new ChangedFile("both sides.txt", ChangeKind.Conflicted, Sides: "UU")]));

    [Test]
    public void Parse_RemovedFromTheIndexButStillOnDisk_IsOneModifiedFile() =>
        Assert.That(Parse($"1 D. {Hashes} kept.txt", "? kept.txt").Files, Is.EqualTo([new ChangedFile("kept.txt", ChangeKind.Modified)]));

    [Test]
    public void Parse_ManyFiles_SortsThemByPathIgnoringCase() =>
        Assert.That(Parse("? b.txt", "? C.txt", "? a.txt").Files.Select(f => f.Path), Is.EqualTo(["a.txt", "b.txt", "C.txt"]));

    private static RepositoryStatus Parse(params string[] entries) => StatusParser.Parse(string.Concat(entries.Select(e => e + '\0')));
}