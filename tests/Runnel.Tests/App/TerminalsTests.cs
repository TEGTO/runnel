using Runnel.App;
using Runnel.Tests.Shared;

namespace Runnel.Tests.App;

public sealed class TerminalsTests
{
    [TestCase(@"cmd\git.exe")]
    [TestCase(@"mingw64\bin\git.exe")]
    public void BashOf_InTheFolderOfGit_IsFound(string git)
    {
        using var folder = new TempFolder();
        var bash = folder.Write("git-bash.exe", []);

        Assert.That(Terminals.BashOf(Path.Combine(folder.Path, git)), Is.EqualTo(bash));
    }

    [Test]
    public void Find_NoGit_HasThoseOfWindowsButNoGitBash() =>
        Assert.That(Terminals.Find(null), Does.Contain(Terminal.PowerShell).And.Contain(Terminal.CommandPrompt).And.Not.Contain(Terminal.GitBash));
}