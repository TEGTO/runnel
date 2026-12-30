using Runnel.Git;
using Runnel.Tests.Shared;

namespace Runnel.Tests.Git;

public sealed class IgnoreFileTests
{
    [TestCase(null, "/new\n")]
    [TestCase("bin/\n", "bin/\n/new\n")]
    [TestCase("bin/", "bin/\n/new\n")]
    [TestCase("bin/\r\nobj/", "bin/\r\nobj/\r\n/new\r\n")]
    public void Add_FileAsItWas_AppendsWithItsLineEnds(string? before, string expected)
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, IgnoreFile.Name);
        if (before != null)
        {
            File.WriteAllText(path, before);
        }

        IgnoreFile.Add(folder.Path, ["/new"]);

        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [Test]
    public void Patterns_LettersWithAMeaning_AreEscaped()
    {
        Assert.That((IgnoreFile.PatternForFile("a/[b] #1 "), IgnoreFile.PatternForFolder("x/y"), IgnoreFile.PatternForExtension(".log")), Is.EqualTo((@"/a/\[b] #1\ ", "/x/y/", "*.log")));
    }
}