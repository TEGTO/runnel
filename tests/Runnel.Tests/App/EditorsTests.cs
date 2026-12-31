using Runnel.App;

namespace Runnel.Tests.App;

public sealed class EditorsTests
{
    [Test]
    public void Among_InstalledPrograms_AreInTheOrderOfPreference()
    {
        var found = Editors.Among([("Visual Studio Professional 2026", @"C:\vs"), ("Microsoft Visual Studio Code (User)", @"C:\code"), ("Cursor (User)", @"C:\gone"), ("Zed", @"C:\zed")], p => !p.Contains("gone", StringComparison.Ordinal));

        Assert.That(found, Is.EqualTo([new Editor("Zed", @"C:\zed\Zed.exe"), new Editor("Visual Studio Code", @"C:\code\Code.exe"), new Editor("Visual Studio", @"C:\vs\Common7\IDE\devenv.exe")]));
    }

    [TestCase(null, null)]
    [TestCase("Gone", null)]
    [TestCase("Zed", @"C:\zed\Zed.exe")]
    [TestCase("default program", "")]
    [TestCase(@"C:\tools\my.exe", @"C:\tools\my.exe")]
    public void Named_WhatIsInTheSettings_IsTheProgram(string? name, string? program) =>
        Assert.That(Editors.Named(name, [new Editor("Zed", @"C:\zed\Zed.exe")])?.Program, Is.EqualTo(program));

    [TestCase(@"C:\zed\", null, @"C:\zed\")]
    [TestCase("\"C:\\zed\"", null, @"C:\zed")]
    [TestCase(" ", "\"C:\\zed\\Zed.exe\",0", @"C:\zed")]
    [TestCase(null, null, null)]
    public void FolderOf_WhatTheInstallerWrote_IsWhereTheProgramIs(string? location, string? icon, string? expected)
    {
        Assert.That(Editors.FolderOf(location, icon), Is.EqualTo(expected));
    }

    [Test]
    public void Find_ThisComputer_HasOnlyProgramsThatExist()
    {
        Assert.That(Editors.Find().Select(e => e.Program), Has.All.Matches<string>(File.Exists));
    }
}