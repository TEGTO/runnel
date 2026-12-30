using Runnel.Git;
using Runnel.Tests.Shared;

namespace Runnel.Tests.Git;

public sealed class GitExecutableTests
{
    private TempFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void FindIn_LauncherOfGitForWindows_TakesTheGitBehindItAndItsTools()
    {
        var cmd = Install(@"Git\cmd");
        var tools = Install(@"Git\mingw64\bin");

        var found = GitExecutable.FindIn($@"C:\nowhere;{cmd}", []);

        Assert.That(found, Is.EqualTo(new GitExecutable(Path.Combine(tools, "git.exe"), $@"{tools};{Path.Combine(_folder.Path, @"Git\usr\bin")};C:\nowhere;{cmd}")));
    }

    [Test]
    public void FindIn_OtherGit_TakesItAsItIs()
    {
        var folder = Install("other");

        Assert.That(GitExecutable.FindIn(folder, []), Is.EqualTo(new GitExecutable(Path.Combine(folder, "git.exe"), folder)));
    }

    [Test]
    public void FindIn_NotOnThePath_LooksInTheUsualFolders()
    {
        var folder = Install("usual");

        Assert.That(GitExecutable.FindIn(string.Empty, [@"C:\nowhere", folder])?.FilePath, Is.EqualTo(Path.Combine(folder, "git.exe")));
    }

    [Test]
    public void FindIn_NoGitAnywhere_IsNull() => Assert.That(GitExecutable.FindIn(_folder.Path, []), Is.Null);

    [Test]
    public void Version_FileThatDoesNotSay_IsNull() =>
        Assert.That(GitExecutable.FindIn(Install("odd"), [])!.Version, Is.Null);

    private string Install(string folder)
    {
        var path = Directory.CreateDirectory(Path.Combine(_folder.Path, folder)).FullName;
        File.WriteAllBytes(Path.Combine(path, "git.exe"), []);
        return path;
    }
}