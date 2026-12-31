using Runnel.Diff;

namespace Runnel.Tests.Diff;

public sealed class DiffParserTests
{
    private const string Header = "diff --git a/a.txt b/a.txt\nindex 1..2 100644\n--- a/a.txt\n+++ b/a.txt\n";

    [Test]
    public void Parse_TwoBlocks_NumbersTheLinesOfBothVersions()
    {
        var diff = DiffParser.Parse(Header + "@@ -1,2 +1,3 @@ class A\n one\n-two\n+zwei\n+drei\n@@ -10 +11 @@\n-x\n+y\n");

        Assert.That(Describe(diff), Is.EqualTo(
        [
            "Block 0 0 @@ -1,2 +1,3 @@ class A",
            "Unchanged 1 1 one",
            "Deleted 2 0 two",
            "Added 0 2 zwei",
            "Added 0 3 drei",
            "Block 0 0 @@ -10 +11 @@",
            "Deleted 10 0 x",
            "Added 0 11 y",
        ]));
    }

    [Test]
    public void Parse_LinesThatLookLikeHeaders_StayContent()
    {
        var diff = DiffParser.Parse(Header + "@@ -1,2 +1,2 @@\n--- a/x\n-@@ -1 +1 @@\n+++ b/x\n+\\ odd\n");

        Assert.That(Describe(diff)[1..], Is.EqualTo(["Deleted 1 0 -- a/x", "Deleted 2 0 @@ -1 +1 @@", "Added 0 1 ++ b/x", "Added 0 2 \\ odd"]));
    }

    [Test]
    public void Parse_WindowsLineEndsAndMissingFinalLineBreak_AreNotPartOfTheText()
    {
        var diff = DiffParser.Parse(Header + "@@ -1,2 +1 @@\n a\r\n-\r\n\\ No newline at end of file\n");

        Assert.That(Describe(diff)[1..], Is.EqualTo(["Unchanged 1 1 a", "Deleted 2 0 ", "Remark 0 0 No newline at end of file"]));
    }

    [Test]
    public void Parse_EmptyUnchangedLineWithoutItsSpace_IsUnchanged() =>
        Assert.That(Describe(DiffParser.Parse(Header + "@@ -1,2 +1,2 @@\n\n-a\n+b\n"))[1], Is.EqualTo("Unchanged 1 1 "));

    [TestCase("diff --git a/i.png b/i.png\nindex 1..2 100644\nBinary files a/i.png and b/i.png differ\n", "This binary file has changed.")]
    [TestCase("diff --git a/i.png b/i.png\nnew file mode 100644\nindex 0..1\nBinary files /dev/null and b/i.png differ\n", "This binary file has changed.")]
    [TestCase("diff --git a/a b/a\nold mode 100644\nnew mode 100755\n", "Only the file mode has changed.")]
    [TestCase("diff --git a/a b/a\nnew file mode 100644\nindex 0..e\n", "The file is empty.")]
    [TestCase("diff --git a/a b/a\ndeleted file mode 100644\nindex e..0\n", "The file was empty.")]
    [TestCase("diff --git a/a b/b\nsimilarity index 100%\nrename from a\nrename to b\n", "The file was renamed without changing its content.")]
    [TestCase("", "The content has not changed.")]
    public void Parse_NoLinesToShow_SaysWhy(string patch, string note) => Assert.That(DiffParser.Parse(patch).Note, Is.EqualTo(note));

    [TestCase("@@ -1,2 +1,2 @@\n-a\r\n-b\r\n+a\n+b\n", "Only the line endings have changed, from CRLF to LF.")]
    [TestCase("@@ -1,2 +1,2 @@\n a\n-b\n+b\r\n", "Only the line endings have changed, from LF to CRLF.")]
    [TestCase("@@ -1,3 +1,3 @@\n-a\r\n+a\n b\n-c\n+c\r\n", "Only the line endings have changed.")]
    [TestCase("@@ -1,2 +1,2 @@\n-a\r\n-b\r\n+a\n+c\n", null)]
    [TestCase("@@ -1,2 +1 @@\n-a\r\n-b\r\n+a\n", null)]
    [TestCase("@@ -1 +1 @@\n-a\n\\ No newline at end of file\n+a\n", null)]
    public void Parse_OnlyOtherLineEnds_SaysSo(string patch, string? note) => Assert.That(DiffParser.Parse(Header + patch).Note, Is.EqualTo(note));

    [TestCase("@@ -1,3 +1,3 @@\n version https://git-lfs.github.com/spec/v1\n-oid sha256:a\n-size 12\n+oid sha256:b\n+size 34\n", 12, 34)]
    [TestCase("@@ -0,0 +1,3 @@\n+version https://git-lfs.github.com/spec/v1\n+oid sha256:b\n+size 34\n", null, 34)]
    [TestCase("@@ -1,3 +1,3 @@\n version https://git-lfs.github.com/spec/v1\n-oid sha256:a\n+oid sha256:b\n size 34\n", 34, 34)]
    public void Parse_PointerToALargeFile_HasTheSizesOfTheFile(string patch, int? old, int? now)
    {
        var diff = DiffParser.Parse(Header + patch);

        Assert.That((diff.Note, diff.Sizes), Is.EqualTo(("This file is stored with Git LFS.", ((long?)old, (long?)now))));
    }

    [Test]
    public void ForNewFile_Text_AddsEveryLine() =>
        Assert.That(Describe(DiffParser.ForNewFile("a\r\n\nb")), Is.EqualTo(["Block 0 0 @@ -0,0 +1,3 @@", "Added 0 1 a", "Added 0 2 ", "Added 0 3 b", "Remark 0 0 No newline at end of file"]));

    [Test]
    public void ForNewFile_FinalLineBreak_AddsNoLine() => Assert.That(DiffParser.ForNewFile("a\n").Lines, Has.Count.EqualTo(2));

    [Test]
    public void ForNewFile_Empty_SaysSo() => Assert.That(DiffParser.ForNewFile("").Note, Is.EqualTo("The file is empty."));

    private static string[] Describe(FileDiff diff) => [.. diff.Lines.Select(l => $"{l.Kind} {l.OldNumber} {l.NewNumber} {diff.TextOf(l)}")];
}