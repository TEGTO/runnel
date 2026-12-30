using Runnel.Git;

namespace Runnel.Tests.Git;

public sealed class GitProgressTests
{
    [TestCase("Receiving objects:  50% (5/10), 1.2 MiB | 3 MiB/s", "Receiving objects:  50% (5/10), 1.2 MiB | 3 MiB/s", 0.4)]
    [TestCase("remote: Compressing objects: 100% (3/3), done.", "Compressing objects: 100% (3/3), done.", 0.1)]
    [TestCase("Updating files: 100% (9/9)", "Updating files: 100% (9/9)", 1.0)]
    [TestCase("Rebasing (3/4)", "Commit 3 of 4", 0.5)]
    [TestCase("Filtering content: 10% (1/10)", "Filtering content: 10% (1/10)", null)]
    public void Parse_KnownLines_GivesTheShareOfEverything(string line, string text, double? share)
    {
        var progress = GitProgress.Parse(line)!;

        Assert.That((progress.Text, progress.Share == null ? -1 : Math.Round(progress.Share.Value, 3)), Is.EqualTo((text, share ?? -1)));
    }

    [TestCase("")]
    [TestCase("remote: Enumerating objects: 5, done.")]
    [TestCase("fatal: 100% wrong")]
    [TestCase("Rebasing (x/0)")]
    [TestCase("error: path/50%/x: gone")]
    public void Parse_OtherLines_IsNull(string line) => Assert.That(GitProgress.Parse(line), Is.Null);
}